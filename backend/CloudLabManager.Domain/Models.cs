namespace CloudLabManager.Domain;

public enum Role { Administrator, Lecturer, Student }
public enum Mode { Demo, Local, Aws }
public enum Lifecycle { Active, Retiring, Purging, Retired }
public enum LabStatus { Pending, Provisioning, Ready, Failed, Expired, Retired }
public enum Retention { Delete, Retain }
public enum OperationKind { Provision, Extend, Revoke, Purge, Finalize }
public enum OperationStatus { Queued, AwaitingApproval, Synchronizing, Completed, Failed }
public enum ExtensionStatus { Pending, Approved, Applied, Rejected }

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string StudentRef { get; set; } = "";
    public string IdentityRef { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed class Class
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Semester { get; set; } = "";
    public string Description { get; set; } = "";
    public Guid LecturerId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ClassStudent
{
    public string ClassId { get; set; } = "";
    public Guid StudentId { get; set; }
}

public sealed class LabTemplate
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string Criteria { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

public sealed class ResourceProfile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Cpu { get; set; }
    public int Memory { get; set; }
    public int Storage { get; set; }
    public int Pods { get; set; }
}

public sealed class LabAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClassId { get; set; } = "";
    public string TemplateId { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public Retention Retention { get; set; }
}

public sealed class LabEnvironment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AssignmentId { get; set; }
    public string ClassId { get; set; } = "";
    public Guid StudentId { get; set; }
    public string StudentRef { get; set; } = "";
    public string IdentityRef { get; set; } = "";
    public string Namespace { get; set; } = "";
    public string TemplateId { get; set; } = "";
    public string ProfileId { get; set; } = "";
    public int Cpu { get; set; }
    public int Memory { get; set; }
    public int Storage { get; set; }
    public int Pods { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? ProvisionedAt { get; set; }
    public DateTime? RetiredAt { get; set; }
    public DateTime? DetectedAt { get; set; }
    public DateTime? AccessRevokedAt { get; set; }
    public Lifecycle Lifecycle { get; set; }
    public LabStatus Status { get; set; }
    public Retention Retention { get; set; }
    public Mode Mode { get; set; }
    public string? NamespaceUid { get; set; }
    public string? GitCommitSha { get; set; }
    public string? SyncStatus { get; set; }
    public string? HealthStatus { get; set; }
    public string? LastError { get; set; }
    public decimal? EstimatedCost { get; set; }
    public string? Inventory { get; set; }
    public string? RetentionEvidence { get; set; }
    public string? CloudEvidence { get; set; }
}

public sealed class ProvisionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestedBy { get; set; }
    public string ClassId { get; set; } = "";
    public Guid AssignmentId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public Guid[] LabIds { get; set; } = [];
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
}

public sealed class ExtensionRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LabId { get; set; }
    public Guid StudentId { get; set; }
    public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    public DateTime NewExpiry { get; set; }
    public ExtensionStatus Status { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class GitOpsOperation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClassId { get; set; } = "";
    public Guid[] LabIds { get; set; } = [];
    public OperationKind Kind { get; set; }
    public OperationStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeadlineAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? MergedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public DateTime? NewExpiry { get; set; }
    public Guid? ExtensionId { get; set; }
    public int Retries { get; set; }
    public string? CommitSha { get; set; }
    public int? PullRequestNumber { get; set; }
    public string? PullRequestUrl { get; set; }
    public string? WorkflowUrl { get; set; }
    public string? WorkflowStatus { get; set; }
    public string? LastError { get; set; }
}

public sealed class LifecycleEvent
{
    public long Id { get; set; }
    public Guid LabId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Step { get; set; } = "";
    public string? Detail { get; set; }
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public string? ClassId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
}

public sealed class ResourceUsage
{
    public long Id { get; set; }
    public Guid LabId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public double? CpuMilli { get; set; }
    public double? MemoryMiB { get; set; }
    public int? Pods { get; set; }
    public double? CpuRequestMilli { get; set; }
    public double? MemoryRequestMiB { get; set; }
    public double? CpuLimitMilli { get; set; }
    public double? MemoryLimitMiB { get; set; }
    public double? StorageMiB { get; set; }
    public string? PodStatus { get; set; }
    public string Source { get; set; } = "";
}

public sealed class CostRecord
{
    public long Id { get; set; }
    public Guid? LabId { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string Scope { get; set; } = "";
    public string Source { get; set; } = "";
    public decimal CpuCost { get; set; }
    public decimal MemoryCost { get; set; }
    public decimal StorageCost { get; set; }
    public decimal Total { get; set; }
    public decimal? ProviderCost { get; set; }
    public string? MatchKey { get; set; }
}

public sealed class ExperimentRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ClassId { get; set; } = "";
    public int BatchSize { get; set; }
    public string Method { get; set; } = "";
    public int Repetition { get; set; }
    public string Source { get; set; } = "";
    public string ConfigRef { get; set; } = "";
    public DateTime StartedAt { get; set; }
}

public sealed class ExperimentMetric
{
    public long Id { get; set; }
    public Guid RunId { get; set; }
    public Guid? LabId { get; set; }
    public string Key { get; set; } = "";
    public double Value { get; set; }
    public string Unit { get; set; } = "";
}

public sealed class SystemSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
