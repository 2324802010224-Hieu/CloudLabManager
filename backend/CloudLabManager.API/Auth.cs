using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CloudLabManager.API;

public sealed record JwtSettings(SecurityKey Key)
{
    public const string Issuer = "CloudLabManager";
    public const string Audience = "CloudLabWeb";
}

public sealed record LoginInput([EmailAddress, MaxLength(254)] string Email, [StringLength(128, MinimumLength = 1)] string Password);
public sealed record PasswordInput([StringLength(128, MinimumLength = 1)] string OldPassword,
    [StringLength(128, MinimumLength = 14)] string NewPassword);

[ApiController, Route("api"), Authorize]
public sealed class AuthController(CloudDb db, JwtSettings jwt, IOptions<LabOptions> options) : ControllerBase
{
    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly User Dummy = new() { PasswordHash = Hasher.HashPassword(new(), Guid.NewGuid().ToString("N")) };

    [HttpGet("config"), AllowAnonymous]
    public object Config() => new { mode = options.Value.Mode };

    [HttpPost("auth/login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == input.Email.Trim().ToLowerInvariant() && u.Enabled, ct);
        var account = user ?? Dummy;
        var verified = Hasher.VerifyHashedPassword(account, account.PasswordHash, input.Password);
        if (user is null || verified == PasswordVerificationResult.Failed)
            return Unauthorized(new { detail = "Email hoặc mật khẩu không chính xác." });
        if (verified == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = Hasher.HashPassword(user, input.Password);
            await db.SaveChangesAsync(ct);
        }
        var expiresAt = DateTime.UtcNow.AddMinutes(50);
        var token = new JwtSecurityToken(JwtSettings.Issuer, JwtSettings.Audience,
            [new Claim("sub", user.Id.ToString()), new Claim("role", user.Role.ToString()), new Claim("name", user.Name)],
            expires: expiresAt, signingCredentials: new SigningCredentials(jwt.Key, SecurityAlgorithms.HmacSha256));
        return Ok(new { token = new JwtSecurityTokenHandler().WriteToken(token), expiresAt, user = PublicUser(user), mode = options.Value.Mode });
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        Ok(PublicUser(await db.Users.SingleAsync(u => u.Id == Guid.Parse(User.FindFirstValue("sub")!), ct)));

    [HttpPost("me/password")]
    public async Task<IActionResult> ChangePassword(PasswordInput input, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Id == Guid.Parse(User.FindFirstValue("sub")!), ct);
        if (Hasher.VerifyHashedPassword(user, user.PasswordHash, input.OldPassword) == PasswordVerificationResult.Failed)
            return BadRequest(new { detail = "Mật khẩu hiện tại không chính xác." });
        user.PasswordHash = Hasher.HashPassword(user, input.NewPassword);
        db.AuditLogs.Add(new AuditLog { UserId = user.Id, Action = "PasswordChanged", Target = user.Id.ToString() });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    internal static object PublicUser(User u) => new { u.Id, u.Name, u.Email, u.Role, u.StudentRef, u.IdentityRef, u.Enabled };
}
