using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using Microsoft.Extensions.Options;

namespace CloudLabManager.Infrastructure;

public sealed class ClusterPlatform(GitHubRepository git, IHttpClientFactory http, IOptions<LabOptions> options)
    : IEnvironmentPlatform
{
    private readonly LabOptions settings = options.Value;
    private const string Rbac = "/apis/rbac.authorization.k8s.io/v1/namespaces";
    private const string Apps = "/apis/apps/v1/namespaces";
    private const string Network = "/apis/networking.k8s.io/v1/namespaces";

    public Task<PullRequest> Submit(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct) =>
        git.Submit(op, declarations, ct);

    public Task<GitState> Inspect(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct) =>
        git.Inspect(op, declarations, ct);

    private async Task<JsonElement?> Kubernetes(string path, CancellationToken ct, object? body = null)
    {
        var token = settings.KubeTokenFile is { Length: > 0 } file
            ? (await File.ReadAllTextAsync(file, ct)).Trim() : settings.KubeToken;
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post,
            settings.KubeUrl!.TrimEnd('/') + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        using var response = await http.CreateClient("kube").SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Kubernetes API returned {(int)response.StatusCode} on {path}.");
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private async Task<bool> Can(LabEnvironment lab, string verb, string resource, CancellationToken ct)
    {
        var review = await Kubernetes("/apis/authorization.k8s.io/v1/subjectaccessreviews", ct, new
        {
            apiVersion = "authorization.k8s.io/v1", kind = "SubjectAccessReview",
            spec = new { user = lab.IdentityRef, groups = new[] { "system:authenticated" },
                resourceAttributes = new { @namespace = lab.Namespace, verb, resource, group = "" } }
        }) ?? throw new InvalidOperationException("SubjectAccessReview unavailable.");
        var status = review.GetProperty("status");
        if (status.TryGetProperty("evaluationError", out var error) && !string.IsNullOrWhiteSpace(error.GetString()))
            throw new InvalidOperationException("Kubernetes authorization evaluation failed.");
        return status.GetProperty("allowed").GetBoolean();
    }

    public async Task<Observation> Observe(LabEnvironment lab, Lifecycle target, string sha, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{settings.ArgoUrl!.TrimEnd('/')}/api/v1/applications/cloudlab-{lab.ClassId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ArgoToken);
        using var response = await http.CreateClient("argocd").SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new(false, "WaitingForApplication", "Unknown");
        response.EnsureSuccessStatusCode();
        var app = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        var status = app.GetProperty("status");
        var sync = status.GetProperty("sync");
        var syncStatus = Text(sync, "status") ?? "Unknown";
        var health = Text(status.GetProperty("health"), "status") ?? "Unknown";
        var revision = Text(sync, "revision");
        if (syncStatus != "Synced" || revision is null || !await git.HasDesiredState(lab.ClassId, lab.Id, sha, revision, ct))
            return new(false, syncStatus, health);

        var ns = lab.Namespace;
        var nsDoc = await Kubernetes($"/api/v1/namespaces/{ns}", ct);
        var uid = nsDoc is { } nsValue ? Text(nsValue.GetProperty("metadata"), "uid") : null;
        var pvs = await Kubernetes("/api/v1/persistentvolumes", ct)
            ?? throw new InvalidOperationException("PV inventory unavailable.");
        var matchingPvs = pvs.GetProperty("items").EnumerateArray().Where(pv =>
            pv.GetProperty("spec").TryGetProperty("claimRef", out var claim) &&
            Text(claim, "namespace") == ns).Select(pv => new
            {
                Name = Text(pv.GetProperty("metadata"), "name"),
                Policy = Text(pv.GetProperty("spec"), "persistentVolumeReclaimPolicy"),
                CsiVolume = pv.GetProperty("spec").TryGetProperty("csi", out var csi) ? Text(csi, "volumeHandle") : null
            }).ToArray();

        if (target is Lifecycle.Purging or Lifecycle.Retired)
        {
            var denied = !await Can(lab, "list", "pods", ct);
            return new(nsDoc is null && matchingPvs.Length == 0 && denied, syncStatus, health, uid,
                JsonSerializer.Serialize(new { NamespacePresent = nsDoc is not null, PVs = matchingPvs, AccessDenied = denied }));
        }
        if (nsDoc is null || Text(nsDoc.Value.GetProperty("status"), "phase") != "Active")
            return new(false, syncStatus, health, uid);
        var binding = await Kubernetes($"{Rbac}/{ns}/rolebindings/cloudlab-student", ct);
        var pods = await Kubernetes($"/api/v1/namespaces/{ns}/pods", ct)
            ?? throw new InvalidOperationException("Pod inventory unavailable.");
        var claims = await Kubernetes($"/api/v1/namespaces/{ns}/persistentvolumeclaims", ct)
            ?? throw new InvalidOperationException("PVC inventory unavailable.");
        if (target == Lifecycle.Retiring)
        {
            var denied = !await Can(lab, "list", "pods", ct) && !await Can(lab, "create", "pods", ct);
            var sampleRunning = pods.GetProperty("items").EnumerateArray().Any(p =>
                p.GetProperty("metadata").TryGetProperty("labels", out var labels) && Text(labels, "app") == "cloudlab-sample");
            return new(binding is null && denied && !sampleRunning, syncStatus, health, uid,
                JsonSerializer.Serialize(new { AccessDenied = denied, Pods = Names(pods), PVCs = Names(claims), PVs = matchingPvs }));
        }

        if (health != "Healthy" || binding is null)
            return new(false, syncStatus, health, uid);
        var subjects = binding.Value.GetProperty("subjects");
        if (subjects.GetArrayLength() != 1 || Text(subjects[0], "kind") != "User" ||
            Text(subjects[0], "name") != lab.IdentityRef ||
            Text(binding.Value.GetProperty("roleRef"), "name") != "cloudlab-student")
            return new(false, syncStatus, health, uid);
        var quota = await Kubernetes($"/api/v1/namespaces/{ns}/resourcequotas/cloudlab-quota", ct);
        var deployment = await Kubernetes($"{Apps}/{ns}/deployments/cloudlab-sample", ct);
        var limit = await Kubernetes($"/api/v1/namespaces/{ns}/limitranges/cloudlab-limits", ct);
        var network = await Kubernetes($"{Network}/{ns}/networkpolicies/cloudlab-isolation", ct);
        var readyPod = pods.GetProperty("items").EnumerateArray().Any(p =>
            p.GetProperty("metadata").TryGetProperty("labels", out var labels) && Text(labels, "app") == "cloudlab-sample" &&
            p.GetProperty("status").TryGetProperty("conditions", out var conditions) &&
            conditions.EnumerateArray().Any(x => Text(x, "type") == "Ready" && Text(x, "status") == "True"));
        var ready = quota is { } currentQuota && HasQuota(currentQuota, lab) && deployment is not null &&
                    limit is not null && network is not null &&
                    readyPod && await Can(lab, "list", "pods", ct) &&
                    await Can(lab, "create", "pods", ct) &&
                    !await Can(lab, "get", "secrets", ct) && !await Can(lab, "update", "resourcequotas", ct);
        return new(ready, syncStatus, health, uid);
    }

    public async Task<IReadOnlyList<NodeSummary>> Nodes(CancellationToken ct)
    {
        var result = await Kubernetes("/api/v1/nodes", ct) ?? throw new InvalidOperationException("Node inventory unavailable.");
        return result.GetProperty("items").EnumerateArray().Select(node => new NodeSummary(
            Text(node.GetProperty("metadata"), "name")!,
            node.GetProperty("status").GetProperty("conditions").EnumerateArray()
                .Any(c => Text(c, "type") == "Ready" && Text(c, "status") == "True") ? "Ready" : "NotReady")).ToArray();
    }

    private static string? Text(JsonElement json, string key) =>
        json.TryGetProperty(key, out var entry) && entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;

    private static bool HasQuota(JsonElement quota, LabEnvironment lab)
    {
        if (!quota.TryGetProperty("status", out var status) || !status.TryGetProperty("hard", out var hard))
            return false;
        return Cpu("requests.cpu") == lab.Cpu && Cpu("limits.cpu") == lab.Cpu &&
               Bytes("requests.memory") == lab.Memory * 1_048_576m &&
               Bytes("limits.memory") == lab.Memory * 1_048_576m && Bytes("requests.storage") == lab.Storage * 1_048_576m &&
               Read("pods") == lab.Pods && Read("services.loadbalancers") == 0 && Read("services.nodeports") == 0;

        decimal? Read(string key) => Number(Text(hard, key));
        decimal? Cpu(string key)
        {
            var quantity = Text(hard, key);
            return quantity?.EndsWith('m') == true ? Number(quantity[..^1]) : Number(quantity) * 1000;
        }
        decimal? Bytes(string key)
        {
            var quantity = Text(hard, key);
            foreach (var (suffix, factor) in new[] { ("Ki", 1024m), ("Mi", 1_048_576m), ("Gi", 1_073_741_824m) })
                if (quantity?.EndsWith(suffix, StringComparison.Ordinal) == true)
                    return Number(quantity[..^2]) * factor;
            return Number(quantity);
        }
    }

    private static decimal? Number(string? amount) =>
        decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number : null;

    private static string?[] Names(JsonElement list) => list.GetProperty("items").EnumerateArray()
        .Select(item => Text(item.GetProperty("metadata"), "name")).ToArray();
}

public sealed class DemoPlatform : IEnvironmentPlatform
{
    public Task<PullRequest> Submit(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct) =>
        Task.FromResult(new PullRequest(0, ""));
    public Task<GitState> Inspect(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct) =>
        Task.FromResult(new GitState(true, false, $"demo-{op.Id:N}", DateTime.UtcNow, DateTime.UtcNow, "Simulated", null));
    public Task<Observation> Observe(LabEnvironment lab, Lifecycle target, string sha, CancellationToken ct) =>
        Task.FromResult(new Observation(true, "Simulated", "Simulated", $"demo-{lab.Id:N}",
            target == Lifecycle.Active ? null : "{\"source\":\"demo\",\"residual\":0}"));
    public Task<IReadOnlyList<NodeSummary>> Nodes(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<NodeSummary>>([new("demo-worker", "Simulated")]);
}
