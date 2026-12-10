using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CloudLabManager.API;

public sealed record RunInput(string ClassId, int BatchSize, string Method, [Range(1, 3)] int Repetition,
    [StringLength(160, MinimumLength = 3)] string ConfigRef, DateTimeOffset StartedAt);
public sealed record MetricInput(Guid? LabId, [RegularExpression("^[A-Za-z0-9_-]{2,64}$")] string Key,
    double Value, [StringLength(24, MinimumLength = 1)] string Unit);
public sealed record CurInput([MaxLength(128)] string Scope, DateTimeOffset From, DateTimeOffset To,
    [Range(typeof(decimal), "0", "10000000")] decimal Amount, [StringLength(150, MinimumLength = 3)] string MatchKey);
public sealed record SettingInput([Range(1, 3650)] int Days);

public sealed partial class CloudController
{
    [HttpGet("dashboard")]
    public async Task<object> Dashboard(CancellationToken ct)
    {
        var labs = await VisibleLabs().AsNoTracking().OrderByDescending(l => l.CreatedAt).Take(2000).ToListAsync(ct);
        var ids = labs.Select(l => l.Id).ToArray();
        var classes = await VisibleClasses().CountAsync(ct);
        var students = User.IsInRole("Student") ? 1 : await db.ClassStudents
            .Where(s => VisibleClasses().Any(c => c.Id == s.ClassId)).Select(s => s.StudentId).Distinct().CountAsync(ct);
        var now = Now;
        var today = now.Date;
        var usage = await db.ResourceUsage.AsNoTracking().Where(r => ids.Contains(r.LabId) && r.At >= now.AddHours(-24))
            .OrderByDescending(r => r.At).Take(10000).ToListAsync(ct);
        var hourly = usage.GroupBy(r => new DateTime(r.At.Year, r.At.Month, r.At.Day, r.At.Hour, 0, 0, DateTimeKind.Utc))
            .OrderBy(g => g.Key).Select(g =>
            {
                var latest = g.DistinctBy(r => r.LabId).ToArray();
                return new { at = g.Key, cpu = latest.Sum(r => r.CpuMilli), ram = latest.Sum(r => r.MemoryMiB) };
            }).ToArray();
        var latestUsage = usage.DistinctBy(r => r.LabId).Where(r => r.At >= now.AddMinutes(-10)).ToArray();
        var recentProvision = labs.Where(l => l.ProvisionedAt.HasValue).Take(12).Reverse().Select(l =>
            new { name = l.StudentRef, seconds = Math.Round((l.ProvisionedAt!.Value - l.CreatedAt).TotalSeconds, 1) });
        var costs = await VisibleCosts().Where(c => c.From >= today && c.Source != "AWS_CUR_2_0").OrderByDescending(c => c.To)
            .Take(2000).ToListAsync(ct);
        var activity = User.IsInRole("Student") ? [] : await VisibleAudit().Where(a => a.ClassId != null)
            .OrderByDescending(a => a.At).Take(6).ToListAsync(ct);
        var ready = labs.Count(l => l.Status == LabStatus.Ready);
        var finished = labs.Count(l => l.ProvisionedAt != null);
        var failed = labs.Count(l => l.Status == LabStatus.Failed && l.ProvisionedAt == null);
        return new
        {
            classes, students, ready, pending = labs.Count(l => l.Status is LabStatus.Pending or LabStatus.Provisioning),
            expiring = labs.Count(l => l.Status == LabStatus.Ready && l.ExpiresAt <= now.AddHours(24)),
            retired = labs.Count(l => l.Status == LabStatus.Retired), failed = labs.Count(l => l.Status == LabStatus.Failed),
            retiring = labs.Count(l => l.Status == LabStatus.Expired),
            cpu = latestUsage.Sum(r => r.CpuMilli), ram = latestUsage.Sum(r => r.MemoryMiB),
            cost = costs.Where(c => c.LabId != null).DistinctBy(c => c.LabId).Sum(c => c.Total),
            successRate = finished + failed == 0 ? (double?)null : 100d * finished / (finished + failed),
            hourly, recentProvision, recent = labs.Take(6), activity, updatedAt = usage.FirstOrDefault()?.At
        };
    }

    [HttpGet("resources")]
    public async Task<object> Resources(string? classId, CancellationToken ct)
    {
        var labs = VisibleLabs();
        if (!string.IsNullOrWhiteSpace(classId))
            labs = labs.Where(l => l.ClassId == classId);
        var cutoff = Now.AddHours(-24);
        var rows = await db.ResourceUsage.Where(r => r.At >= cutoff && labs.Any(l => l.Id == r.LabId))
            .OrderByDescending(r => r.At).Take(10000).ToListAsync(ct);
        var last = rows.FirstOrDefault()?.At;
        return new { rows, updatedAt = last, stale = last is null || last < Now.AddSeconds(Settings.TelemetrySeconds * 3),
            source = Settings.Mode == Mode.Demo ? "SIMULATED" : Settings.PrometheusUrl is null ? "UNCONFIGURED" : "Prometheus" };
    }

    [HttpGet("nodes"), Authorize(Roles = Admin)]
    public async Task<IActionResult> Nodes([FromServices] IEnvironmentPlatform platform, CancellationToken ct)
    {
        try
        {
            return Ok(await platform.Nodes(ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or InvalidOperationException)
        {
            return StatusCode(503, new { detail = "Không lấy được trạng thái nút Kubernetes." });
        }
    }

    private IQueryable<CostRecord> VisibleCosts() => db.CostRecords.Where(c =>
        (c.LabId != null && VisibleLabs().Any(l => l.Id == c.LabId)) ||
        (c.LabId == null && User.IsInRole(Admin) &&
            (Settings.Mode == Mode.Demo ? c.Source == "SIMULATED" : c.Source != "SIMULATED")));

    [HttpGet("costs")]
    public async Task<object> Costs(DateTimeOffset? from, DateTimeOffset? to, string? classId, CancellationToken ct) =>
        await FilteredCosts(from, to, classId).Take(1000).ToListAsync(ct);

    private IOrderedQueryable<CostRecord> FilteredCosts(DateTimeOffset? from, DateTimeOffset? to, string? classId)
    {
        var start = from?.UtcDateTime ?? Now.AddDays(-7);
        var end = to?.UtcDateTime ?? Now;
        var costs = VisibleCosts().Where(c => c.From >= start && c.To <= end);
        if (!string.IsNullOrWhiteSpace(classId))
            costs = costs.Where(c => VisibleLabs().Any(l => l.Id == c.LabId && l.ClassId == classId));
        return costs.OrderByDescending(c => c.To).ThenBy(c => c.Scope);
    }

    [HttpPost("costs/cur"), Authorize(Roles = Admin)]
    public async Task<IActionResult> ImportCur([MaxLength(500)] CurInput[] rows, CancellationToken ct)
    {
        if (Settings.Mode != Mode.Aws || rows.Length == 0)
            return Invalid("Nhập dữ liệu CUR 2.0 đã chuẩn hóa trong chế độ AWS.");
        await using var tx = await StoreGate.Acquire(db, "system/telemetry", ct);
        var count = 0;
        var seen = new HashSet<(string, DateTime, DateTime)>();
        foreach (var row in rows)
        {
            var start = row.From.UtcDateTime;
            var end = row.To.UtcDateTime;
            if (start >= end || !seen.Add((row.Scope, start, end)))
                return Invalid("Cửa sổ chi phí không hợp lệ hoặc bị trùng.");
            var labId = await db.LabEnvironments.Where(l => l.Mode == Mode.Aws && l.Namespace == row.Scope &&
                l.CreatedAt <= end && (l.RetiredAt == null || l.RetiredAt >= start)).Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct);
            if (!await db.CostRecords.AnyAsync(c => c.Source == "AWS_CUR_2_0" && c.Scope == row.Scope &&
                c.From == start && c.To == end, ct))
            {
                db.CostRecords.Add(new CostRecord { LabId = labId, Scope = row.Scope, From = start, To = end,
                    Source = "AWS_CUR_2_0", Total = row.Amount, ProviderCost = row.Amount, MatchKey = row.MatchKey });
                count++;
            }
        }
        Audit("CurImported", count.ToString(CultureInfo.InvariantCulture));
        await StoreGate.Save(db, tx, ct);
        return Ok(new { imported = count });
    }

    [HttpGet("costs/export")]
    public async Task<IActionResult> ExportCosts(string format, DateTimeOffset? from, DateTimeOffset? to, string? classId, CancellationToken ct)
    {
        var data = await FilteredCosts(from, to, classId).Take(10000).ToListAsync(ct);
        return Download("cloudlab-costs", format, ["Namespace", "FromUTC", "ToUTC", "Source", "CPU_USD",
            "RAM_USD", "Storage_USD", "Total_USD", "Provider_USD", "MatchKey"],
            data.Select(c => new object?[] { c.Scope, c.From, c.To, c.Source, c.CpuCost, c.MemoryCost, c.StorageCost,
                c.Total, c.ProviderCost, c.MatchKey }));
    }

    private IQueryable<AuditLog> VisibleAudit() => User.IsInRole(Admin) ? db.AuditLogs :
        db.AuditLogs.Where(a => a.ClassId != null && VisibleClasses().Any(c => c.Id == a.ClassId));

    [HttpGet("audit"), Authorize(Roles = Staff)]
    public async Task<object> AuditLog(CancellationToken ct) => await VisibleAudit().OrderByDescending(a => a.At).Take(1000).ToListAsync(ct);

    [HttpGet("research/runs"), Authorize(Roles = Staff)]
    public async Task<object> Runs(CancellationToken ct) =>
        await db.ExperimentRuns.Where(r => VisibleClasses().Any(c => c.Id == r.ClassId))
            .OrderByDescending(r => r.StartedAt).Take(250).ToListAsync(ct);

    [HttpPost("research/runs"), Authorize(Roles = Staff)]
    public async Task<IActionResult> CreateRun(RunInput input, CancellationToken ct)
    {
        if (input.BatchSize is not (10 or 30 or 50) || input.Method is not ("Manual" or "Automatic") || input.StartedAt > Now)
            return Invalid("Chọn quy mô 10/30/50, phương pháp và thời điểm đã bắt đầu.");
        await using var tx = await StoreGate.Acquire(db, input.ClassId, ct);
        if (!await VisibleClasses().AnyAsync(c => c.Id == input.ClassId, ct))
            return NotFound();
        var source = Settings.Mode.ToString();
        if (await db.ExperimentRuns.AnyAsync(r => r.ClassId == input.ClassId && r.BatchSize == input.BatchSize &&
            r.Method == input.Method && r.Repetition == input.Repetition && r.Source == source, ct))
            return Clash("Lượt thực nghiệm này đã tồn tại.");
        var run = new ExperimentRun { ClassId = input.ClassId, BatchSize = input.BatchSize, Method = input.Method,
            Repetition = input.Repetition, Source = source, ConfigRef = input.ConfigRef.Trim(), StartedAt = input.StartedAt.UtcDateTime };
        db.ExperimentRuns.Add(run);
        Audit("ExperimentCreated", run.Id.ToString(), run.ClassId);
        await StoreGate.Save(db, tx, ct);
        return Created($"/api/research/runs/{run.Id}/metrics", run);
    }

    [HttpGet("research/runs/{id:guid}/metrics"), Authorize(Roles = Staff)]
    public async Task<IActionResult> Metrics(Guid id, CancellationToken ct)
    {
        if (!await db.ExperimentRuns.AnyAsync(r => r.Id == id && VisibleClasses().Any(c => c.Id == r.ClassId), ct))
            return NotFound();
        return Ok(await db.ExperimentMetrics.Where(m => m.RunId == id).OrderBy(m => m.Key).Take(5000).ToListAsync(ct));
    }

    [HttpPost("research/runs/{id:guid}/metrics"), Authorize(Roles = Staff)]
    public async Task<IActionResult> AddMetric(Guid id, MetricInput input, CancellationToken ct)
    {
        if (!double.IsFinite(input.Value))
            return Invalid("Giá trị đo phải là số hữu hạn.");
        var run = await db.ExperimentRuns.SingleOrDefaultAsync(r => r.Id == id && VisibleClasses().Any(c => c.Id == r.ClassId), ct);
        if (run is null)
            return NotFound();
        if (input.LabId is Guid lab && !await VisibleLabs().AnyAsync(l => l.Id == lab && l.ClassId == run.ClassId, ct))
            return Invalid("LabId không thuộc lớp của lượt chạy.");
        var metric = new ExperimentMetric { RunId = id, LabId = input.LabId, Key = input.Key, Unit = input.Unit, Value = input.Value };
        db.ExperimentMetrics.Add(metric);
        Audit("ExperimentMetricAdded", id.ToString(), run.ClassId);
        await db.SaveChangesAsync(ct);
        return Ok(metric);
    }

    [HttpGet("research/runs/{id:guid}/export"), Authorize(Roles = Staff)]
    public async Task<IActionResult> ExportRun(Guid id, string format, CancellationToken ct)
    {
        var run = await db.ExperimentRuns.SingleOrDefaultAsync(r => r.Id == id && VisibleClasses().Any(c => c.Id == r.ClassId), ct);
        if (run is null)
            return NotFound();
        var metrics = await db.ExperimentMetrics.Where(m => m.RunId == id).ToListAsync(ct);
        return Download("cloudlab-experiment", format,
            ["RunId", "ClassId", "LabId", "BatchSize", "Method", "Repetition", "Source", "ConfigRef", "StartedAtUtc", "Metric", "Value", "Unit"],
            metrics.Select(m => new object?[] { id, run.ClassId, m.LabId, run.BatchSize, run.Method, run.Repetition,
                run.Source, run.ConfigRef, run.StartedAt, m.Key, m.Value, m.Unit }));
    }

    [HttpGet("settings"), Authorize(Roles = Admin)]
    public async Task<object> ReadSettings(CancellationToken ct) => new { mode = Settings.Mode,
        gitHub = Settings.GitHubRepository, gitBranch = Settings.GitBranch, argo = Settings.ArgoUrl,
        prometheus = Settings.PrometheusUrl, openCost = Settings.OpenCostUrl,
        expiryScanSeconds = Settings.PollSeconds, telemetrySeconds = Settings.TelemetrySeconds,
        retentionDays = (await db.SystemSettings.FindAsync(["data-retention-days"], ct))?.Value };

    [HttpPut("settings/retention"), Authorize(Roles = Admin)]
    public async Task<IActionResult> RetentionSettings(SettingInput input, CancellationToken ct)
    {
        var setting = await db.SystemSettings.SingleAsync(s => s.Key == "data-retention-days", ct);
        setting.Value = input.Days.ToString(CultureInfo.InvariantCulture);
        Audit("RetentionPolicyUpdated", setting.Key);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [AllowAnonymous, HttpPost("automation/expiration")]
    public async Task<IActionResult> Expire([FromServices] LifecycleEngine lifecycle, CancellationToken ct)
    {
        if (Settings.SchedulerKey is not { Length: >= 32 } key)
            return NotFound();
        var incoming = Request.Headers.Authorization.ToString();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes("Bearer " + key), Encoding.UTF8.GetBytes(incoming)))
            return Unauthorized();
        await lifecycle.Schedule(ct);
        return Accepted();
    }

    private IActionResult Download(string name, string format, string[] fields, IEnumerable<object?[]> rows)
    {
        static string Cell(object? value) => value switch
        {
            null => "",
            DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        static string Escape(string text)
        {
            if (text.TrimStart() is [var first, ..] && first is '=' or '+' or '-' or '@')
                text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
        if (format == "csv")
        {
            var lines = new List<string> { string.Join(',', fields.Select(Escape)) };
            lines.AddRange(rows.Select(r => string.Join(',', r.Select(c => c is string ? Escape(Cell(c)) : Cell(c)))));
            return File(Encoding.UTF8.GetBytes("\uFEFF" + string.Join("\r\n", lines)), "text/csv; charset=utf-8", $"{name}.csv");
        }
        if (format != "xlsx")
            return Invalid("Định dạng xuất hỗ trợ csv hoặc xlsx.");
        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add("CloudLab");
        for (var c = 0; c < fields.Length; c++)
            sheet.Cell(1, c + 1).Value = fields[c];
        var ri = 1;
        foreach (var row in rows)
        {
            ri++;
            for (var c = 0; c < row.Length; c++)
                sheet.Cell(ri, c + 1).Value = row[c] switch
                {
                    decimal d => (double)d,
                    double d => d,
                    int i => i,
                    _ => Cell(row[c])
                };
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{name}.xlsx");
    }
}
