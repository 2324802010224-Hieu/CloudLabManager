using CloudLabManager.Domain;

namespace CloudLabManager.Infrastructure;

public sealed class LabOptions
{
    public Mode Mode { get; set; } = Mode.Demo;
    public int PollSeconds { get; set; } = 5;
    public int MaxRetries { get; set; } = 5;
    public int SyncTimeoutMinutes { get; set; } = 30;
    public int ApprovalTimeoutHours { get; set; } = 48;
    public int TelemetrySeconds { get; set; } = 60;
    public string? BootstrapAdminEmail { get; set; }
    public string? BootstrapAdminPassword { get; set; }
    public string? DemoPassword { get; set; }
    public string? GitHubRepository { get; set; }
    public string? GitHubToken { get; set; }
    public string GitBranch { get; set; } = "main";
    public string? RenderPath { get; set; }
    public string Python { get; set; } = "python";
    public string? KubeUrl { get; set; }
    public string? KubeToken { get; set; }
    public string? KubeTokenFile { get; set; }
    public string? KubeCaFile { get; set; }
    public string? ArgoUrl { get; set; }
    public string? ArgoToken { get; set; }
    public string? PrometheusUrl { get; set; }
    public string? OpenCostUrl { get; set; }
    public string? SchedulerKey { get; set; }
    public string? AccessGuide { get; set; }
}
