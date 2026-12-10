using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace CloudLabManager.Tests;

public sealed class ApiTests : IClassFixture<ApiTests.Factory>
{
    private readonly Factory factory;
    public ApiTests(Factory factory) => this.factory = factory;

    [Fact]
    public async Task CredentialsAndRoleIsolation()
    {
        using var anonymous = factory.CreateClient();
        var wrong = await anonymous.PostAsJsonAsync("/api/auth/login", new { email = "student01@cloudlab.test", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        using var student = await Auth("student01");
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/accounts")).StatusCode);
        var rows = await student.GetFromJsonAsync<JsonElement[]>("/api/environments");
        Assert.NotEmpty(rows!);
        Assert.All(rows!, item => Assert.Equal("sv-001", item.GetProperty("studentRef").GetString()));
        using var lecturer = await Auth("lecturer");
        Assert.Equal(HttpStatusCode.NotFound, (await lecturer.GetAsync("/api/classes/cloud-class-03")).StatusCode);
    }

    [Fact]
    public async Task ClassRosterAndProvisionAreIdempotentAndScoped()
    {
        using var lecturer = await Auth("lecturer");
        var id = "api-" + Guid.NewGuid().ToString("N")[..8];
        var response = await lecturer.PostAsJsonAsync("/api/classes", new { id, name = "Test API", semester = "2026–2027" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var file = new MultipartFormDataContent();
        file.Add(new StringContent("email,name,studentRef\nstudent01@cloudlab.test,Sinh vien 01,sv-001\nstudent02@cloudlab.test,Sinh vien 02,sv-002\n"), "file", "students.csv");
        response = await lecturer.PostAsync($"/api/classes/{id}/students/import", file);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, result.GetProperty("added").GetInt32());
        var assigned = await lecturer.PostAsJsonAsync($"/api/classes/{id}/assignments", new
        {
            name = "Lab one", templateId = "web", profileId = "standard",
            startsAt = DateTimeOffset.UtcNow.AddMinutes(-5), endsAt = DateTimeOffset.UtcNow.AddHours(1), retention = "Delete"
        });
        Assert.Equal(HttpStatusCode.Created, assigned.StatusCode);
        var assignment = (await assigned.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var request = new { assignmentId = assignment, wholeClass = true, idempotencyKey = Guid.NewGuid().ToString("N") };
        var a = await lecturer.PostAsJsonAsync($"/api/classes/{id}/provision", request);
        var b = await lecturer.PostAsJsonAsync($"/api/classes/{id}/provision", request);
        Assert.Equal(HttpStatusCode.Accepted, a.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, b.StatusCode);
        var first = await a.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, first.GetProperty("labIds").GetArrayLength());
        Assert.Equal(first.GetProperty("id").GetGuid(),
            (await b.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        var duplicate = await lecturer.PostAsJsonAsync($"/api/classes/{id}/provision", request with { idempotencyKey = Guid.NewGuid().ToString("N") });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task ExcelRosterImportUsesTheSameValidation()
    {
        using var lecturer = await Auth("lecturer");
        var classId = "xls-" + Guid.NewGuid().ToString("N")[..8];
        var response = await lecturer.PostAsJsonAsync("/api/classes", new { id = classId, name = "Lớp Excel", semester = "2026" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("SinhVien");
        sheet.Cell("A1").Value = "email";
        sheet.Cell("B1").Value = "name";
        sheet.Cell("C1").Value = "studentRef";
        sheet.Cell("A2").Value = "student01@cloudlab.test";
        sheet.Cell("B2").Value = "Sinh viên 01";
        sheet.Cell("C2").Value = "sv-001";
        using var data = new MemoryStream();
        workbook.SaveAs(data);
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(data.ToArray()), "file", "roster.xlsx");
        var import = await lecturer.PostAsync($"/api/classes/{classId}/students/import", form);
        Assert.Equal(HttpStatusCode.OK, import.StatusCode);
        Assert.Equal(1, (await import.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task DemoCostsHaveSourceAndReportsCanExport()
    {
        using var admin = await Auth("admin");
        var costs = await admin.GetFromJsonAsync<JsonElement[]>("/api/costs");
        Assert.NotEmpty(costs!);
        Assert.All(costs!, row => Assert.Equal("SIMULATED", row.GetProperty("source").GetString()));
        var excel = await admin.GetAsync("/api/costs/export?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.Content.Headers.ContentType?.MediaType);
        using var lecturer = await Auth("lecturer");
        var created = await lecturer.PostAsJsonAsync("/api/research/runs", new
        {
            classId = "cloud-class-01", batchSize = 10, method = "Automatic", repetition = 1,
            configRef = "API test", startedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var measured = await lecturer.PostAsJsonAsync($"/api/research/runs/{id}/metrics", new { key = "RQ1_test", value = 2, unit = "s" });
        Assert.Equal(HttpStatusCode.OK, measured.StatusCode);
        var csv = await lecturer.GetStringAsync($"/api/research/runs/{id}/export?format=csv");
        Assert.Contains("RQ1_test", csv);
        Assert.Contains("Demo", csv);
    }

    private async Task<HttpClient> Auth(string user)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = user + "@cloudlab.test", password = Factory.Password });
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.GetProperty("token").GetString());
        return client;
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        internal const string Password = "not-a-real-password-API-test";
        private readonly string database = Guid.NewGuid().ToString();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Auth:Key", "local-only-test-signing-key-with-sufficient-length");
            builder.UseSetting("Lab:DemoPassword", Password);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<CloudDb>>();
                services.AddDbContext<CloudDb>(options => options.UseInMemoryDatabase(database));
            });
        }
    }
}
