using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using CloudLabManager.API;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection("Lab").Get<LabOptions>() ?? new LabOptions();
var connection = builder.Configuration.GetConnectionString("CloudLab");
var key = builder.Configuration["Auth:Key"];
if (key is not { Length: >= 32 })
    throw new InvalidOperationException("Provide Auth__Key with at least 32 characters.");
if (options.PollSeconds is < 1 or > 300 || options.TelemetrySeconds is < 10 or > 3600 ||
    options.MaxRetries is < 1 or > 10 || options.SyncTimeoutMinutes is < 1 or > 240 ||
    options.ApprovalTimeoutHours is < 1 or > 168)
    throw new InvalidOperationException("Lab timing configuration is outside supported bounds.");
if (options.Mode != Mode.Demo && (options.GitHubRepository is null ||
    !Regex.IsMatch(options.GitHubRepository, "^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$") ||
    !Regex.IsMatch(options.GitBranch, "^[A-Za-z0-9_.-]+$") ||
    string.IsNullOrWhiteSpace(options.GitHubToken) || string.IsNullOrWhiteSpace(options.ArgoToken) ||
    string.IsNullOrWhiteSpace(options.KubeUrl) || string.IsNullOrWhiteSpace(options.ArgoUrl) ||
    string.IsNullOrWhiteSpace(options.RenderPath) ||
    (string.IsNullOrWhiteSpace(options.KubeToken) && string.IsNullOrWhiteSpace(options.KubeTokenFile))))
    throw new InvalidOperationException("Configure GitHub, the renderer, Argo CD and a Kubernetes observer identity.");
builder.Services.Configure<LabOptions>(builder.Configuration.GetSection("Lab"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(new JwtSettings(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key))));
builder.Services.AddDbContext<CloudDb>(db => {
    if (connection is not null)
        db.UseNpgsql(connection, postgres => postgres.MigrationsAssembly(typeof(CloudDb).Assembly.FullName));
});
builder.Services.AddControllers().AddJsonOptions(json =>
    json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(rate =>
{
    rate.RejectionStatusCode = 429;
    rate.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(jwt =>
{
    jwt.MapInboundClaims = false;
    jwt.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        ValidateIssuer = true, ValidIssuer = JwtSettings.Issuer, ValidateAudience = true, ValidAudience = JwtSettings.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(15), RoleClaimType = "role", NameClaimType = "name"
    };
    jwt.Events = new JwtBearerEvents { OnTokenValidated = async context =>
    {
        var principal = context.Principal!;
        var db = context.HttpContext.RequestServices.GetRequiredService<CloudDb>();
        if (!Guid.TryParse(principal.FindFirstValue("sub"), out var id) ||
            !Enum.TryParse<Role>(principal.FindFirstValue("role"), out var role) ||
            !await db.Users.AnyAsync(u => u.Id == id && u.Enabled && u.Role == role, context.HttpContext.RequestAborted))
            context.Fail("Account is unavailable.");
    }};
});
builder.Services.AddAuthorization();
builder.Services.AddHttpClient("kube", client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() =>
    {
        var handler = new HttpClientHandler();
        if (options.KubeCaFile is { Length: > 0 } path)
        {
            handler.ServerCertificateCustomValidationCallback = (_, server, _, errors) =>
            {
                if (server is null || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch |
                    SslPolicyErrors.RemoteCertificateNotAvailable)) != 0)
                    return false;
                using var chain = new X509Chain();
                using var root = X509Certificate2.CreateFromPemFile(path);
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(root);
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                return chain.Build(server);
            };
        }
        return handler;
    });
builder.Services.AddHttpClient("argocd", client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddHttpClient<GitHubRepository>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient<PlatformTelemetry>(client => client.Timeout = TimeSpan.FromSeconds(25));
builder.Services.AddScoped<IEnvironmentPlatform>(provider => options.Mode == Mode.Demo ? new DemoPlatform() :
    ActivatorUtilities.CreateInstance<ClusterPlatform>(provider));
builder.Services.AddScoped<ITelemetry>(provider => options.Mode == Mode.Demo ? new DemoTelemetry() :
    provider.GetRequiredService<PlatformTelemetry>());
builder.Services.AddScoped<LifecycleEngine>();
if (!builder.Environment.IsEnvironment("Testing") && !builder.Environment.IsEnvironment("Design"))
{
    builder.Services.AddHostedService<LifecycleWorker>();
    builder.Services.AddHostedService<TelemetryWorker>();
}

var app = builder.Build();
app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment() || options.Mode == Mode.Demo)
{
    app.MapOpenApi();
    app.UseSwaggerUI(ui => ui.SwaggerEndpoint("/openapi/v1.json", "CloudLab Manager"));
}
app.MapGet("/api/health", async (CloudDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapControllers();

if (!app.Environment.IsEnvironment("Design"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CloudDb>();
    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
    else
        await db.Database.EnsureCreatedAsync();
    var incompatible = await db.LabEnvironments.AnyAsync(lab => lab.Mode != options.Mode);
    if (incompatible || (options.Mode != Mode.Demo && await db.Users.AnyAsync(u => u.Email.EndsWith("@cloudlab.test"))))
        throw new InvalidOperationException("Use a separate PostgreSQL database for each deployment mode.");
    await DemoSeed.Initialize(db, options);
}
app.Run();

public partial class Program;
