using CloudLabManager.Application;
using CloudLabManager.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CloudLabManager.Infrastructure;

public sealed class LifecycleEngine(CloudDb db, IEnvironmentPlatform platform, ITelemetry telemetry,
    IOptions<LabOptions> options, TimeProvider clock)
{
    private readonly LabOptions settings = options.Value;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public static GitOpsOperation Create(string classId, Guid[] ids, OperationKind kind, DateTime now) =>
        new() { ClassId = classId, LabIds = ids, Kind = kind, CreatedAt = now, NextAttemptAt = now };

    public async Task Schedule(CancellationToken ct)
    {
        var now = Now;
        var classes = await db.LabEnvironments.AsNoTracking().Where(l => l.Mode == settings.Mode && (
                (l.Lifecycle == Lifecycle.Active && l.Status == LabStatus.Ready && l.ExpiresAt <= now) ||
                l.Lifecycle == Lifecycle.Retiring || l.Lifecycle == Lifecycle.Purging))
            .Select(l => l.ClassId).Distinct().Order().Take(50).ToListAsync(ct);
        foreach (var classId in classes)
        {
            await using var tx = await StoreGate.Acquire(db, classId, ct);
            var operations = await db.GitOpsOperations.Where(op => op.ClassId == classId &&
                op.Status != OperationStatus.Completed).ToListAsync(ct);
            var busy = operations.SelectMany(op => op.LabIds).ToHashSet();
            var labs = await db.LabEnvironments.Where(l => l.ClassId == classId && l.Mode == settings.Mode &&
                l.Lifecycle != Lifecycle.Retired).OrderBy(l => l.ExpiresAt).ToListAsync(ct);
            var revoke = new List<Guid>();
            var purge = new List<Guid>();
            var finalize = new List<Guid>();
            foreach (var lab in labs.Where(l => !busy.Contains(l.Id)))
            {
                if (lab.Lifecycle == Lifecycle.Active && lab.Status == LabStatus.Ready && lab.ExpiresAt <= now)
                {
                    if (revoke.Count == 50)
                        continue;
                    lab.DetectedAt = now;
                    lab.Status = LabStatus.Expired;
                    var pending = await db.ExtensionRequests.Where(r => r.LabId == lab.Id && r.Status == ExtensionStatus.Pending)
                        .ToListAsync(ct);
                    foreach (var r in pending)
                        r.Status = ExtensionStatus.Rejected;
                    AddEvent(lab, "ExpiredDetected");
                    revoke.Add(lab.Id);
                }
                else if (LifecycleRules.CanPurge(lab) && purge.Count < 50)
                    purge.Add(lab.Id);
                else if (LifecycleRules.CanFinalize(lab) && finalize.Count < 50)
                    finalize.Add(lab.Id);
            }
            foreach (var (ids, kind) in new[] { (revoke, OperationKind.Revoke), (purge, OperationKind.Purge), (finalize, OperationKind.Finalize) })
                if (ids.Count > 0)
                    db.GitOpsOperations.Add(Create(classId, ids.ToArray(), kind, now));
            await StoreGate.Save(db, tx, ct);
            db.ChangeTracker.Clear();
        }
    }

    public async Task Process(Guid id, string classId, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var op = await db.GitOpsOperations.SingleAsync(x => x.Id == id, ct);
        if (op.Status is OperationStatus.Completed or OperationStatus.Failed || op.NextAttemptAt > Now)
            return;
        var labs = await db.LabEnvironments.Where(l => op.LabIds.Contains(l.Id) && l.Mode == settings.Mode).ToListAsync(ct);
        if (labs.Count != op.LabIds.Length)
            throw new InvalidOperationException("Operation contains labs from a different deployment mode.");
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(3));
            await Advance(op, labs, deadline.Token);
            op.LastError = null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            op.Retries++;
            op.LastError = ex.Message.Length > 600 ? ex.Message[..600] : ex.Message;
            op.NextAttemptAt = Now.AddSeconds(Math.Min(300, settings.PollSeconds * (1 << Math.Min(op.Retries, 8))));
            if (op.Retries >= settings.MaxRetries || ex is TimeoutException)
            {
                op.Status = OperationStatus.Failed;
                foreach (var lab in labs)
                {
                    if (op.Kind == OperationKind.Provision && lab.ProvisionedAt is not null)
                        continue;
                    lab.Status = LabStatus.Failed;
                    lab.LastError = op.LastError;
                    AddEvent(lab, "OperationFailed", op.LastError);
                }
            }
        }
        await StoreGate.Save(db, tx, ct);
    }

    private async Task Advance(GitOpsOperation op, List<LabEnvironment> labs, CancellationToken ct)
    {
        var declarations = labs.Select(l => LifecycleRules.Declare(l, op.Kind, op.NewExpiry)).ToArray();
        var target = LifecycleRules.Target(op.Kind);
        switch (op.Status)
        {
            case OperationStatus.Queued:
                if (op.Kind is OperationKind.Provision or OperationKind.Extend && declarations.Any(d =>
                    DateTime.Parse(d.ExpiresAt, null, System.Globalization.DateTimeStyles.RoundtripKind) <= Now))
                    throw new TimeoutException("The lab or requested extension has expired.");
                var pr = await platform.Submit(op, declarations, ct);
                op.PullRequestUrl = string.IsNullOrEmpty(pr.Url) ? null : pr.Url;
                op.PullRequestNumber = pr.Number;
                op.Status = OperationStatus.AwaitingApproval;
                op.DeadlineAt = Now.AddHours(settings.ApprovalTimeoutHours);
                foreach (var lab in labs.Where(_ => op.Kind == OperationKind.Provision))
                    lab.Status = LabStatus.Provisioning;
                break;
            case OperationStatus.AwaitingApproval:
                var git = await platform.Inspect(op, declarations, ct);
                op.WorkflowUrl = git.WorkflowUrl;
                op.WorkflowStatus = git.WorkflowStatus;
                if (git.Closed)
                {
                    op.PullRequestNumber = null;
                    throw new TimeoutException("Pull request is closed. Review and retry the operation.");
                }
                if (!git.Merged)
                {
                    if (Now > op.DeadlineAt)
                        throw new TimeoutException("Pull request approval timed out.");
                    break;
                }
                op.Status = OperationStatus.Synchronizing;
                op.CommitSha = git.Sha;
                op.ApprovedAt = git.ApprovedAt;
                op.MergedAt = git.MergedAt;
                op.DeadlineAt = Now.AddMinutes(settings.SyncTimeoutMinutes);
                break;
            case OperationStatus.Synchronizing:
                var observations = new List<(LabEnvironment Lab, Observation State)>();
                foreach (var lab in labs)
                {
                    if (op.Kind == OperationKind.Provision && lab.ProvisionedAt is not null)
                        continue;
                    var state = await platform.Observe(lab, target, op.CommitSha!, ct);
                    lab.SyncStatus = state.Sync;
                    lab.HealthStatus = state.Health;
                    lab.NamespaceUid = state.NamespaceUid ?? lab.NamespaceUid;
                    if (target is Lifecycle.Purging or Lifecycle.Retired && state.Inventory is not null)
                        AddInventoryIfChanged(lab, target, state.Inventory);
                    if (op.Kind == OperationKind.Provision && state.Verified)
                    {
                        lab.GitCommitSha = op.CommitSha;
                        lab.ProvisionedAt = Now;
                        lab.Status = LabStatus.Ready;
                        lab.LastError = null;
                        AddEvent(lab, "Provision");
                    }
                    observations.Add((lab, state));
                }
                if (observations.Any(row => !row.State.Verified))
                {
                    if (Now > op.DeadlineAt)
                        throw new TimeoutException("Timed out waiting for Kubernetes/Argo CD or residual resources.");
                    break;
                }
                if (op.Kind == OperationKind.Revoke && (settings.Mode == Mode.Demo || settings.OpenCostUrl is not null))
                    await TelemetryStore.CaptureCosts(db, telemetry, settings, labs[0].CreatedAt, Now, null, ct);
                foreach (var (lab, observed) in observations)
                {
                    if (op.Kind == OperationKind.Provision)
                        continue;
                    lab.GitCommitSha = op.CommitSha;
                    lab.Lifecycle = target;
                    lab.LastError = null;
                    if (observed.Inventory is not null)
                        lab.Inventory = observed.Inventory;
                    switch (op.Kind)
                    {
                        case OperationKind.Extend:
                            lab.ExpiresAt = op.NewExpiry!.Value;
                            lab.Status = LabStatus.Ready;
                            break;
                        case OperationKind.Revoke:
                            lab.AccessRevokedAt = Now;
                            lab.Status = LabStatus.Expired;
                            break;
                        case OperationKind.Finalize:
                            lab.RetiredAt = Now;
                            lab.Status = LabStatus.Retired;
                            break;
                    }
                    AddEvent(lab, op.Kind.ToString(), observed.Inventory);
                }
                if (op.ExtensionId is Guid extensionId)
                {
                    var extension = await db.ExtensionRequests.SingleAsync(row => row.Id == extensionId, ct);
                    extension.Status = ExtensionStatus.Applied;
                }
                op.Status = OperationStatus.Completed;
                op.FinishedAt = Now;
                break;
        }
        op.NextAttemptAt = Now.AddSeconds(settings.PollSeconds);
    }

    private void AddInventoryIfChanged(LabEnvironment lab, Lifecycle state, string inventory)
    {
        if (lab.Inventory != inventory)
        {
            lab.Inventory = inventory;
            AddEvent(lab, "Inventory" + state, inventory);
        }
    }

    private void AddEvent(LabEnvironment lab, string step, string? detail = null) =>
        db.LifecycleEvents.Add(new LifecycleEvent { LabId = lab.Id, At = Now, Step = step, Detail = detail });
}
