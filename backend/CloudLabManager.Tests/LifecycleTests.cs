using CloudLabManager.Application;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace CloudLabManager.Tests;

public sealed class LifecycleTests
{
    private static readonly DateTime Start = new(2026, 12, 7, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ExtensionKeepsIdAndRequiresUnexpiredReadyLab()
    {
        var lab = Lab();
        Assert.True(LifecycleRules.CanExtend(lab, Start.AddHours(2), Start));
        Assert.False(LifecycleRules.CanExtend(lab, Start.AddDays(31), Start));
        Assert.False(LifecycleRules.CanExtend(lab, Start.AddHours(2), lab.ExpiresAt));
        var old = LifecycleRules.Declare(lab, OperationKind.Provision, null);
        var newExpiry = LifecycleRules.Declare(lab, OperationKind.Extend, Start.AddHours(2));
        Assert.Equal(old.LabId, newExpiry.LabId);
        Assert.Equal(old with { ExpiresAt = newExpiry.ExpiresAt }, newExpiry);
    }

    [Fact]
    public async Task ExpirationRevokesThenPurgesAndFinalizesWithoutRecreation()
    {
        await using var db = Database();
        var clock = new TestClock(Start);
        var lab = Lab();
        db.Add(lab);
        await db.SaveChangesAsync();
        var engine = Engine(db, clock, new DemoPlatform());
        clock.Step(TimeSpan.FromHours(2));
        await engine.Schedule(default);
        Assert.Equal(LabStatus.Expired, (await db.LabEnvironments.SingleAsync()).Status);
        foreach (var kind in new[] { OperationKind.Revoke, OperationKind.Purge, OperationKind.Finalize })
        {
            var op = await db.GitOpsOperations.SingleAsync(o => o.Kind == kind);
            await Advance(engine, clock, op, 3);
            Assert.Equal(OperationStatus.Completed, op.Status);
            await engine.Schedule(default);
        }
        var final = await db.LabEnvironments.SingleAsync();
        Assert.Equal(Lifecycle.Retired, final.Lifecycle);
        Assert.NotNull(final.AccessRevokedAt);
        Assert.NotNull(final.RetiredAt);
        Assert.Equal(lab.Id, final.Id);
        Assert.Equal(3, await db.GitOpsOperations.CountAsync());
    }

    [Fact]
    public async Task RealReadinessFailureCanBeRetriedFromObservedState()
    {
        await using var db = Database();
        var clock = new TestClock(Start);
        var lab = Lab();
        lab.Status = LabStatus.Pending;
        var op = LifecycleEngine.Create(lab.ClassId, [lab.Id], OperationKind.Provision, Start);
        var platform = new RecoveringPlatform();
        db.AddRange(lab, op);
        await db.SaveChangesAsync();
        var engine = Engine(db, clock, platform);
        await Advance(engine, clock, op, 3);
        Assert.Null(lab.ProvisionedAt);
        Assert.NotNull(op.LastError);
        await Advance(engine, clock, op, 1);
        Assert.Equal(OperationStatus.Failed, op.Status);
        Assert.Equal(LabStatus.Failed, lab.Status);
        op.Status = OperationStatus.Synchronizing;
        op.Retries = 0;
        op.NextAttemptAt = clock.GetUtcNow().UtcDateTime;
        platform.Recovered = true;
        await Advance(engine, clock, op, 1);
        Assert.Equal(LabStatus.Ready, lab.Status);
        Assert.Equal(OperationStatus.Completed, op.Status);
        Assert.Equal(1, platform.Submissions);
    }

    [Fact]
    public void RetainRequiresEvidenceAndAwsRequiresCloudInventory()
    {
        var lab = Lab();
        lab.Retention = Retention.Retain;
        lab.Lifecycle = Lifecycle.Retiring;
        lab.AccessRevokedAt = Start;
        lab.Inventory = "{}";
        Assert.False(LifecycleRules.CanPurge(lab));
        lab.RetentionEvidence = "snapshot and restore evidence";
        Assert.True(LifecycleRules.CanPurge(lab));
        lab.Lifecycle = Lifecycle.Purging;
        lab.Mode = Mode.Aws;
        Assert.False(LifecycleRules.CanFinalize(lab));
        lab.CloudEvidence = "AWS and State inventory";
        Assert.True(LifecycleRules.CanFinalize(lab));
    }

    private static async Task Advance(LifecycleEngine engine, TestClock clock, GitOpsOperation op, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await engine.Process(op.Id, op.ClassId, default);
            clock.Step(TimeSpan.FromSeconds(10));
        }
    }

    private static LifecycleEngine Engine(CloudDb db, TestClock clock, IEnvironmentPlatform platform) =>
        new(db, platform, new DemoTelemetry(), Options.Create(new LabOptions { PollSeconds = 1, MaxRetries = 2 }), clock);

    private static CloudDb Database() => new(new DbContextOptionsBuilder<CloudDb>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static LabEnvironment Lab() => new() { ClassId = "test-class", Namespace = "cl-test", Status = LabStatus.Ready,
        CreatedAt = Start, ExpiresAt = Start.AddHours(1), TemplateId = "basics", ProfileId = "standard", Mode = Mode.Demo };

    private sealed class TestClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public void Step(TimeSpan span) => now = now.Add(span);
    }

    private sealed class RecoveringPlatform : IEnvironmentPlatform
    {
        public bool Recovered { get; set; }
        public int Submissions { get; private set; }
        public Task<PullRequest> Submit(GitOpsOperation operation, IReadOnlyList<Declaration> declarations, CancellationToken ct)
        {
            Submissions++;
            return Task.FromResult(new PullRequest(1, "https://github.com/test/test/pull/1"));
        }
        public Task<GitState> Inspect(GitOpsOperation operation, IReadOnlyList<Declaration> declarations, CancellationToken ct) =>
            Task.FromResult(new GitState(true, false, "revision", Start, Start, "Success", null));
        public Task<Observation> Observe(LabEnvironment environment, Lifecycle target, string sha, CancellationToken ct) =>
            Recovered ? Task.FromResult(new Observation(true, "Synced", "Healthy")) :
                Task.FromException<Observation>(new InvalidOperationException("Argo CD test transport unavailable"));
        public Task<IReadOnlyList<NodeSummary>> Nodes(CancellationToken ct) => throw new NotSupportedException();
    }
}
