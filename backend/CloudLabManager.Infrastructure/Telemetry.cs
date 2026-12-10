using System.Globalization;
using System.Text.Json;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CloudLabManager.Infrastructure;

public sealed class PlatformTelemetry(HttpClient http, IOptions<LabOptions> options) : ITelemetry
{
    private readonly LabOptions settings = options.Value;
    private static readonly (string Name, string Query, double Factor)[] Queries =
    [
        ("cpu", "sum by(namespace) (rate(container_cpu_usage_seconds_total{container!=\"\",container!=\"POD\"}[5m]))", 1000),
        ("memory", "sum by(namespace) (container_memory_working_set_bytes{container!=\"\",container!=\"POD\"})", 1d / 1048576),
        ("pods", "sum by(namespace) (kube_pod_status_phase{phase=\"Running\"} == 1)", 1),
        ("cpu_request", "sum by(namespace) (kube_pod_container_resource_requests{resource=\"cpu\"})", 1000),
        ("memory_request", "sum by(namespace) (kube_pod_container_resource_requests{resource=\"memory\"})", 1d / 1048576),
        ("cpu_limit", "sum by(namespace) (kube_pod_container_resource_limits{resource=\"cpu\"})", 1000),
        ("memory_limit", "sum by(namespace) (kube_pod_container_resource_limits{resource=\"memory\"})", 1d / 1048576),
        ("storage", "sum by(namespace) (kubelet_volume_stats_used_bytes)", 1d / 1048576),
        ("pending", "sum by(namespace) (kube_pod_status_phase{phase=\"Pending\"} == 1)", 1),
        ("failed", "sum by(namespace) (kube_pod_status_phase{phase=\"Failed\"} == 1)", 1)
    ];

    public async Task<IReadOnlyList<UsageReading>> Usage(CancellationToken ct)
    {
        var url = settings.PrometheusUrl?.TrimEnd('/') ?? throw new InvalidOperationException("Prometheus is not configured.");
        var values = await Task.WhenAll(Queries.Select(async query =>
        {
            using var response = await http.GetAsync($"{url}/api/v1/query?query={Uri.EscapeDataString(query.Query)}", ct);
            response.EnsureSuccessStatusCode();
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return json.RootElement.GetProperty("data").GetProperty("result").EnumerateArray()
                .Where(row => row.GetProperty("metric").TryGetProperty("namespace", out _))
                .Select(row => (Ns: row.GetProperty("metric").GetProperty("namespace").GetString()!,
                    Metric: query.Name, Value: double.Parse(row.GetProperty("value")[1].GetString()!, CultureInfo.InvariantCulture) * query.Factor))
                .Where(row => double.IsFinite(row.Value)).ToArray();
        }));
        return values.SelectMany(x => x).GroupBy(x => x.Ns).Select(group =>
        {
            var v = group.ToDictionary(x => x.Metric, x => x.Value);
            double? M(string name) => v.TryGetValue(name, out var value) ? value : null;
            var status = M("failed") > 0 ? "Failed" : M("pending") > 0 ? "Pending" : M("pods") > 0 ? "Running" : null;
            return new UsageReading(group.Key, M("cpu"), M("memory"), (int?)M("pods"), M("cpu_request"),
                M("memory_request"), M("cpu_limit"), M("memory_limit"), M("storage"), status);
        }).ToArray();
    }

    public async Task<IReadOnlyList<CostReading>> Cost(DateTime from, DateTime to, CancellationToken ct)
    {
        var url = settings.OpenCostUrl?.TrimEnd('/') ?? throw new InvalidOperationException("OpenCost is not configured.");
        var window = Uri.EscapeDataString($"{from:O},{to:O}");
        using var response = await http.GetAsync($"{url}/allocation?window={window}&aggregate=namespace&includeIdle=true&shareIdle=false&resolution=1m", ct);
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var readings = json.RootElement.GetProperty("data").EnumerateArray().SelectMany(bucket => bucket.EnumerateObject())
            .Select(item =>
            {
                var d = item.Value;
                decimal Metric(string key) => d.TryGetProperty(key, out var value) && value.TryGetDecimal(out var number) ? number : 0;
                return new CostReading(item.Name, Metric("cpuCost"), Metric("ramCost"), Metric("pvCost"), Metric("totalCost"));
            });
        return readings.GroupBy(x => x.Scope).Select(g => new CostReading(g.Key, g.Sum(x => x.Cpu), g.Sum(x => x.Memory),
            g.Sum(x => x.Storage), g.Sum(x => x.Total))).ToArray();
    }
}

public sealed class DemoTelemetry : ITelemetry
{
    public Task<IReadOnlyList<UsageReading>> Usage(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UsageReading>>([]);
    public Task<IReadOnlyList<CostReading>> Cost(DateTime from, DateTime to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CostReading>>([]);
}

public static class TelemetryStore
{
    public static async Task Capture(CloudDb db, ITelemetry telemetry, LabOptions options, DateTime now, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, "system/telemetry", ct);
        var start = now.AddSeconds(-options.TelemetrySeconds);
        var active = await db.LabEnvironments.AsNoTracking().Where(l => l.Mode == options.Mode &&
            l.Status == LabStatus.Ready).ToDictionaryAsync(l => l.Namespace, ct);
        if (options.Mode == Mode.Demo || options.PrometheusUrl is not null)
        {
            var last = await db.ResourceUsage.Where(r => r.At >= start).AnyAsync(ct);
            if (!last)
            {
                IReadOnlyList<UsageReading> rows = options.Mode == Mode.Demo
                    ? active.Values.Select(l => new UsageReading(l.Namespace, 22 + (uint)l.Id.GetHashCode() % 80,
                        38 + (uint)l.Id.GetHashCode() % 72, 1, 50, 32, 100, 64, null, "Running")).ToArray()
                    : await telemetry.Usage(ct);
                foreach (var u in rows.Where(u => active.ContainsKey(u.Namespace)))
                    db.ResourceUsage.Add(new ResourceUsage { LabId = active[u.Namespace].Id, At = now, CpuMilli = u.CpuMilli,
                        MemoryMiB = u.MemoryMiB, Pods = u.Pods, CpuRequestMilli = u.CpuRequestMilli,
                        MemoryRequestMiB = u.MemoryRequestMiB, CpuLimitMilli = u.CpuLimitMilli, MemoryLimitMiB = u.MemoryLimitMiB,
                        StorageMiB = u.StorageMiB, PodStatus = u.PodStatus,
                        Source = options.Mode == Mode.Demo ? "SIMULATED" : "Prometheus" });
            }
        }
        if (options.Mode == Mode.Demo || options.OpenCostUrl is not null)
        {
            var end = now.Date.AddHours(now.Hour);
            if (!await db.CostRecords.AnyAsync(r => r.To == end, ct))
                await CaptureCosts(db, telemetry, options, end.AddHours(-1), end, active, ct);
        }
        if (db.Database.IsRelational())
            await ApplyUsageRetention(db, now, ct);
        await StoreGate.Save(db, tx, ct);
    }

    private static async Task ApplyUsageRetention(CloudDb db, DateTime now, CancellationToken ct)
    {
        var date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var sweep = await db.SystemSettings.FindAsync(["last-usage-retention-sweep"], ct);
        if (sweep?.Value == date)
            return;
        var policy = await db.SystemSettings.FindAsync(["data-retention-days"], ct);
        if (!int.TryParse(policy?.Value, CultureInfo.InvariantCulture, out var days) || days is < 1 or > 3650)
            return;
        await db.ResourceUsage.Where(sample => sample.At < now.AddDays(-days)).ExecuteDeleteAsync(ct);
        if (sweep is null)
            db.SystemSettings.Add(new SystemSetting { Key = "last-usage-retention-sweep", Value = date });
        else
            sweep.Value = date;
    }

    public static async Task CaptureCosts(CloudDb db, ITelemetry telemetry, LabOptions options, DateTime from, DateTime to,
        IReadOnlyDictionary<string, LabEnvironment>? active, CancellationToken ct)
    {
        if (from >= to)
            return;
        active ??= await db.LabEnvironments.AsNoTracking().Where(l => l.Mode == options.Mode && l.CreatedAt <= to &&
            (l.RetiredAt == null || l.RetiredAt >= from)).ToDictionaryAsync(l => l.Namespace, ct);
        IReadOnlyList<CostReading> rows = options.Mode == Mode.Demo
            ? active.Values.Select(l => new CostReading(l.Namespace, .009m, .005m, .001m, .015m)).ToArray()
            : await telemetry.Cost(from, to, ct);
        var source = options.Mode == Mode.Demo ? "SIMULATED" : "OPENCOST_ESTIMATE";
        var existing = await db.CostRecords.AsNoTracking().Where(c => c.From == from && c.To == to && c.Source == source)
            .Select(c => c.Scope).ToListAsync(ct);
        foreach (var r in rows.Where(r => !existing.Contains(r.Scope)))
        {
            var labId = active.GetValueOrDefault(r.Scope)?.Id;
            db.CostRecords.Add(new CostRecord { LabId = labId, Scope = r.Scope, From = from, To = to,
                CpuCost = r.Cpu, MemoryCost = r.Memory, StorageCost = r.Storage, Total = r.Total, Source = source });
            if (labId is Guid id && await db.LabEnvironments.FindAsync([id], ct) is { } lab &&
                (from <= lab.CreatedAt || lab.EstimatedCost is null))
                lab.EstimatedCost = r.Total;
        }
    }
}
