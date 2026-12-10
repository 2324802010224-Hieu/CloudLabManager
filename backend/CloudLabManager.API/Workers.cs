using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using CloudLabManager.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CloudLabManager.API;

public sealed class LifecycleWorker(IServiceScopeFactory services, IOptions<LabOptions> options,
    ILogger<LifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.PollSeconds));
        do
        {
            try
            {
                using var scope = services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CloudDb>();
                await scope.ServiceProvider.GetRequiredService<LifecycleEngine>().Schedule(ct);
                var now = DateTime.UtcNow;
                var next = await db.GitOpsOperations.AsNoTracking().Where(o => o.NextAttemptAt <= now &&
                    o.Status != OperationStatus.Completed && o.Status != OperationStatus.Failed)
                    .Select(o => new { o.Id, o.ClassId, o.NextAttemptAt }).OrderBy(o => o.NextAttemptAt)
                    .Take(16).ToListAsync(ct);
                await Parallel.ForEachAsync(next.GroupBy(x => x.ClassId), new ParallelOptions
                {
                    MaxDegreeOfParallelism = 3, CancellationToken = ct
                }, async (group, token) =>
                {
                    foreach (var op in group)
                    {
                        using var job = services.CreateScope();
                        await job.ServiceProvider.GetRequiredService<LifecycleEngine>().Process(op.Id, op.ClassId, token);
                    }
                });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Lifecycle worker could not complete a cycle");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}

public sealed class TelemetryWorker(IServiceScopeFactory services, IOptions<LabOptions> options,
    ILogger<TelemetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.TelemetrySeconds));
        do
        {
            try
            {
                using var scope = services.CreateScope();
                await TelemetryStore.Capture(scope.ServiceProvider.GetRequiredService<CloudDb>(),
                    scope.ServiceProvider.GetRequiredService<ITelemetry>(), options.Value, DateTime.UtcNow, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Latest telemetry sample could not be obtained");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
