using CloudLabManager.Domain;
using Microsoft.EntityFrameworkCore;

namespace CloudLabManager.Infrastructure;

public sealed class CloudDb(DbContextOptions<CloudDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Class> Classes => Set<Class>();
    public DbSet<ClassStudent> ClassStudents => Set<ClassStudent>();
    public DbSet<LabTemplate> LabTemplates => Set<LabTemplate>();
    public DbSet<LabAssignment> LabAssignments => Set<LabAssignment>();
    public DbSet<LabEnvironment> LabEnvironments => Set<LabEnvironment>();
    public DbSet<ResourceProfile> ResourceProfiles => Set<ResourceProfile>();
    public DbSet<ProvisionRequest> ProvisionRequests => Set<ProvisionRequest>();
    public DbSet<ExtensionRequest> ExtensionRequests => Set<ExtensionRequest>();
    public DbSet<LifecycleEvent> LifecycleEvents => Set<LifecycleEvent>();
    public DbSet<ResourceUsage> ResourceUsage => Set<ResourceUsage>();
    public DbSet<CostRecord> CostRecords => Set<CostRecord>();
    public DbSet<GitOpsOperation> GitOpsOperations => Set<GitOpsOperation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ExperimentRun> ExperimentRuns => Set<ExperimentRun>();
    public DbSet<ExperimentMetric> ExperimentMetrics => Set<ExperimentMetric>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>().HasIndex(x => x.Email).IsUnique();
        model.Entity<User>().HasIndex(x => x.StudentRef).IsUnique();
        model.Entity<User>().HasIndex(x => x.IdentityRef).IsUnique();
        model.Entity<ClassStudent>().HasKey(x => new { x.ClassId, x.StudentId });
        model.Entity<SystemSetting>().HasKey(x => x.Key);
        model.Entity<Class>().HasOne<User>().WithMany().HasForeignKey(x => x.LecturerId);
        model.Entity<ClassStudent>().HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        model.Entity<ClassStudent>().HasOne<User>().WithMany().HasForeignKey(x => x.StudentId);
        model.Entity<LabAssignment>().HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        model.Entity<LabAssignment>().HasOne<LabTemplate>().WithMany().HasForeignKey(x => x.TemplateId);
        model.Entity<LabAssignment>().HasOne<ResourceProfile>().WithMany().HasForeignKey(x => x.ProfileId);
        model.Entity<LabEnvironment>().HasOne<LabAssignment>().WithMany().HasForeignKey(x => x.AssignmentId);
        model.Entity<LabEnvironment>().HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        model.Entity<LabEnvironment>().HasOne<User>().WithMany().HasForeignKey(x => x.StudentId);
        model.Entity<LabEnvironment>().HasIndex(x => x.Namespace).IsUnique();
        model.Entity<LabEnvironment>().HasIndex(x => new { x.ClassId, x.StudentId }).IsUnique()
            .HasFilter("\"Lifecycle\" <> 3");
        model.Entity<LabEnvironment>().HasIndex(x => new { x.Lifecycle, x.ExpiresAt });
        model.Entity<ProvisionRequest>().HasIndex(x => new { x.RequestedBy, x.IdempotencyKey }).IsUnique();
        model.Entity<ExtensionRequest>().HasOne<LabEnvironment>().WithMany().HasForeignKey(x => x.LabId);
        model.Entity<ExtensionRequest>().HasIndex(x => x.LabId).IsUnique().HasFilter("\"Status\" IN (0, 1)");
        model.Entity<LifecycleEvent>().HasOne<LabEnvironment>().WithMany().HasForeignKey(x => x.LabId);
        model.Entity<ResourceUsage>().HasOne<LabEnvironment>().WithMany().HasForeignKey(x => x.LabId);
        model.Entity<ResourceUsage>().HasIndex(x => new { x.LabId, x.At });
        model.Entity<CostRecord>().HasOne<LabEnvironment>().WithMany().HasForeignKey(x => x.LabId);
        model.Entity<CostRecord>().HasIndex(x => new { x.Scope, x.Source, x.From, x.To }).IsUnique();
        model.Entity<GitOpsOperation>().HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        model.Entity<GitOpsOperation>().HasIndex(x => new { x.Status, x.NextAttemptAt });
        model.Entity<ExperimentRun>().HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        model.Entity<ExperimentRun>().HasIndex(x => new { x.ClassId, x.BatchSize, x.Method, x.Repetition, x.Source }).IsUnique();
        model.Entity<ExperimentMetric>().HasOne<ExperimentRun>().WithMany().HasForeignKey(x => x.RunId);
        model.Entity<ExperimentMetric>().HasIndex(x => new { x.RunId, x.LabId, x.Key });
    }
}
