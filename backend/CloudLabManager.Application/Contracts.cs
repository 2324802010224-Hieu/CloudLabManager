using CloudLabManager.Domain;

namespace CloudLabManager.Application;

public sealed record Declaration(string ClassId, string LabId, string StudentRef, string IdentityRef,
    string QuotaProfile, string ExpiresAt, string Lifecycle, string RetentionPolicy, string Template,
    int Cpu, int Memory, int Storage, int Pods);

public sealed record PullRequest(int Number, string Url);
public sealed record GitState(bool Merged, bool Closed, string? Sha, DateTime? ApprovedAt,
    DateTime? MergedAt, string? WorkflowStatus, string? WorkflowUrl);
public sealed record Observation(bool Verified, string Sync, string Health, string? NamespaceUid = null,
    string? Inventory = null);
public sealed record NodeSummary(string Name, string Status);
public sealed record UsageReading(string Namespace, double? CpuMilli, double? MemoryMiB, int? Pods,
    double? CpuRequestMilli = null, double? MemoryRequestMiB = null, double? CpuLimitMilli = null,
    double? MemoryLimitMiB = null, double? StorageMiB = null, string? PodStatus = null);
public sealed record CostReading(string Scope, decimal Cpu, decimal Memory, decimal Storage, decimal Total);

public interface IEnvironmentPlatform
{
    Task<PullRequest> Submit(GitOpsOperation operation, IReadOnlyList<Declaration> declarations, CancellationToken ct);
    Task<GitState> Inspect(GitOpsOperation operation, IReadOnlyList<Declaration> declarations, CancellationToken ct);
    Task<Observation> Observe(LabEnvironment environment, Lifecycle target, string sha, CancellationToken ct);
    Task<IReadOnlyList<NodeSummary>> Nodes(CancellationToken ct);
}

public interface ITelemetry
{
    Task<IReadOnlyList<UsageReading>> Usage(CancellationToken ct);
    Task<IReadOnlyList<CostReading>> Cost(DateTime from, DateTime to, CancellationToken ct);
}

public static class LifecycleRules
{
    public static Lifecycle Target(OperationKind kind) => kind switch
    {
        OperationKind.Provision or OperationKind.Extend => Lifecycle.Active,
        OperationKind.Revoke => Lifecycle.Retiring,
        OperationKind.Purge => Lifecycle.Purging,
        OperationKind.Finalize => Lifecycle.Retired,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static bool CanExtend(LabEnvironment lab, DateTime expiry, DateTime now) =>
        lab.Lifecycle == Lifecycle.Active && lab.Status == LabStatus.Ready &&
        lab.ExpiresAt > now && expiry > lab.ExpiresAt && expiry <= now.AddDays(30);

    public static bool CanPurge(LabEnvironment lab) =>
        lab.Lifecycle == Lifecycle.Retiring && lab.AccessRevokedAt.HasValue &&
        lab.Inventory is not null && (lab.Retention == Retention.Delete || lab.RetentionEvidence is not null);

    public static bool CanFinalize(LabEnvironment lab) =>
        lab.Lifecycle == Lifecycle.Purging && lab.AccessRevokedAt.HasValue &&
        lab.Inventory is not null && (lab.Mode != Mode.Aws || lab.CloudEvidence is not null);

    public static Declaration Declare(LabEnvironment lab, OperationKind kind, DateTime? newExpiry)
    {
        var expiry = (newExpiry ?? lab.ExpiresAt).ToUniversalTime();
        return new(lab.ClassId, lab.Id.ToString("N"), lab.StudentRef, lab.IdentityRef, lab.ProfileId,
            expiry.ToString("O", System.Globalization.CultureInfo.InvariantCulture), Target(kind).ToString(),
            lab.Retention.ToString(), lab.TemplateId, lab.Cpu, lab.Memory, lab.Storage, lab.Pods);
    }
}
