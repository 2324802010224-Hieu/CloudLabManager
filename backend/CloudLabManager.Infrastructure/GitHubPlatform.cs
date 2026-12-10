using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using Microsoft.Extensions.Options;

namespace CloudLabManager.Infrastructure;

public sealed class GitHubRepository(HttpClient http, IOptions<LabOptions> options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly LabOptions settings = options.Value;

    public static string DeclarationPath(Declaration d) => $"gitops/environments/{d.ClassId}/{d.LabId}.yaml";
    private static string Branch(GitOpsOperation op) => $"cloudlab/{op.Id:N}";

    private async Task<JsonElement?> Request(HttpMethod method, string path, CancellationToken ct,
        object? data = null, bool missing = false)
    {
        using var request = new HttpRequestMessage(method, $"https://api.github.com/repos/{settings.GitHubRepository}/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.GitHubToken);
        request.Headers.UserAgent.ParseAdd("CloudLabManager/0.1");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (data is not null)
            request.Content = JsonContent.Create(data);
        using var result = await http.SendAsync(request, ct);
        if (missing && result.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!result.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub {method} {path.Split('?')[0]}: {(int)result.StatusCode}");
        return await result.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private async Task<JsonElement> Get(string path, CancellationToken ct) =>
        (await Request(HttpMethod.Get, path, ct))!.Value;

    private async Task<JsonElement> Post(string path, object data, CancellationToken ct) =>
        (await Request(HttpMethod.Post, path, ct, data))!.Value;

    private static string GetString(JsonElement value, string key) => value.GetProperty(key).GetString()!;
    private static DateTime? ReadDate(JsonElement value, string key) =>
        value.TryGetProperty(key, out var date) && date.ValueKind == JsonValueKind.String
            ? date.GetDateTimeOffset().UtcDateTime : null;

    public async Task<Declaration?> ReadDeclaration(string path, string reference, CancellationToken ct)
    {
        var result = await Request(HttpMethod.Get, $"contents/{path}?ref={Uri.EscapeDataString(reference)}", ct, missing: true);
        if (result is null)
            return null;
        var bytes = Convert.FromBase64String(GetString(result.Value, "content"));
        return JsonSerializer.Deserialize<Declaration>(bytes, Json);
    }

    private async Task<string> Render(string action, string? input, string? classId, CancellationToken ct)
    {
        var start = new ProcessStartInfo(settings.Python)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false)
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        start.ArgumentList.Add(settings.RenderPath!);
        start.ArgumentList.Add(action);
        if (classId is not null)
        {
            start.ArgumentList.Add("--class-id");
            start.ArgumentList.Add(classId);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start GitOps renderer.");
        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        try
        {
            if (input is not null)
                await process.StandardInput.WriteAsync(input.AsMemory(), ct);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0)
                throw new InvalidOperationException("GitOps renderer: " + await stderr);
            return await stdout;
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
        }
    }

    public async Task<PullRequest> Submit(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct)
    {
        var branch = Branch(op);
        var owner = settings.GitHubRepository!.Split('/')[0];
        var prs = await Get($"pulls?state=all&head={Uri.EscapeDataString($"{owner}:{branch}")}", ct);
        if (prs.GetArrayLength() > 0)
        {
            var old = prs[0];
            if (GetString(old, "state") == "closed")
            {
                var existing = old.GetProperty("number").GetInt32();
                var details = await Get($"pulls/{existing}", ct);
                if (!details.GetProperty("merged").GetBoolean())
                    await Request(HttpMethod.Patch, $"pulls/{existing}", ct, new { state = "open" });
            }
            return ToPullRequest(old);
        }

        var existingRef = await Request(HttpMethod.Get, $"git/ref/heads/{branch}", ct, missing: true);
        if (existingRef is null)
        {
            var head = await Get($"git/ref/heads/{settings.GitBranch}", ct);
            var headSha = GetString(head.GetProperty("object"), "sha");
            var commit = await Get($"git/commits/{headSha}", ct);
            var tree = new List<object>
            {
                new { path = $"gitops/classes/{op.ClassId}/anchor.yaml", mode = "100644", type = "blob",
                    content = await Render("anchor", null, op.ClassId, ct) }
            };
            foreach (var declaration in declarations)
            {
                var path = DeclarationPath(declaration);
                var old = await ReadDeclaration(path, headSha, ct);
                EnsureTransition(op, declaration, old);
                var json = JsonSerializer.Serialize(declaration, Json);
                tree.Add(new { path, mode = "100644", type = "blob", content = json + "\n" });
                var manifest = $"gitops/classes/{op.ClassId}/{declaration.LabId}.yaml";
                var rendered = await Render("render", json, null, ct);
                if (rendered.Length > 0)
                    tree.Add(new { path = manifest, mode = "100644", type = "blob", content = rendered });
                else if (op.Kind == OperationKind.Purge)
                    tree.Add(new { path = manifest, mode = "100644", type = "blob", sha = (string?)null });
            }

            var created = await Post("git/trees", new { base_tree = GetString(commit.GetProperty("tree"), "sha"), tree }, ct);
            var change = await Post("git/commits", new { message = $"CloudLab {op.Kind}: {op.ClassId}",
                tree = GetString(created, "sha"), parents = new[] { headSha } }, ct);
            await Post("git/refs", new { @ref = $"refs/heads/{branch}", sha = GetString(change, "sha") }, ct);
        }

        var pr = await Post("pulls", new
        {
            title = $"CloudLab {op.Kind}: {op.ClassId} ({declarations.Count})",
            head = branch, @base = settings.GitBranch, body = $"Operation {op.Id:N}. Review the generated diff before merging."
        }, ct);
        return ToPullRequest(pr);
    }

    private static PullRequest ToPullRequest(JsonElement pr) =>
        new(pr.GetProperty("number").GetInt32(), GetString(pr, "html_url"));

    private static void EnsureTransition(GitOpsOperation operation, Declaration desired, Declaration? current)
    {
        var valid = operation.Kind switch
        {
            OperationKind.Provision => current is null,
            OperationKind.Extend => current?.Lifecycle == "Active" && current is not null &&
                                    DateTime.Parse(current.ExpiresAt, null, System.Globalization.DateTimeStyles.RoundtripKind) > DateTime.UtcNow,
            OperationKind.Revoke => current?.Lifecycle == "Active",
            OperationKind.Purge => current?.Lifecycle == "Retiring",
            OperationKind.Finalize => current?.Lifecycle == "Purging",
            _ => false
        };
        if (!valid || (current is not null &&
            current with { Lifecycle = desired.Lifecycle, ExpiresAt = desired.ExpiresAt } != desired) ||
            (operation.Kind != OperationKind.Extend && current is not null && current.ExpiresAt != desired.ExpiresAt))
            throw new InvalidOperationException($"Git declaration changed for {desired.LabId}. Review the protected branch.");
    }

    public async Task<GitState> Inspect(GitOpsOperation op, IReadOnlyList<Declaration> declarations, CancellationToken ct)
    {
        var number = op.PullRequestNumber ?? throw new InvalidOperationException("Missing pull request.");
        var pr = await Get($"pulls/{number}", ct);
        var sha = GetString(pr.GetProperty("head"), "sha");
        var workflow = await Get($"actions/runs?head_sha={sha}&event=pull_request&per_page=10", ct);
        var runs = workflow.GetProperty("workflow_runs");
        var run = runs.EnumerateArray().FirstOrDefault(x => GetString(x, "name") == "GitOps validation");
        var status = run.ValueKind == JsonValueKind.Object
            ? (run.GetProperty("conclusion").GetString() ?? GetString(run, "status")) : null;
        var url = run.ValueKind == JsonValueKind.Object ? GetString(run, "html_url") : null;
        var merged = pr.GetProperty("merged").GetBoolean();
        if (!merged)
            return new(false, GetString(pr, "state") == "closed", null, null, null, status, url);
        var approved = (await Get($"pulls/{number}/reviews?per_page=100", ct)).EnumerateArray()
            .Where(review => GetString(review, "state") == "APPROVED")
            .Select(review => ReadDate(review, "submitted_at")).OrderDescending().FirstOrDefault();
        var mergeSha = GetString(pr, "merge_commit_sha");
        foreach (var expected in declarations)
        {
            if (await ReadDeclaration(DeclarationPath(expected), mergeSha, ct) != expected)
                throw new InvalidOperationException($"Merged declaration differs for {expected.LabId}.");
        }
        return new(true, false, mergeSha, approved, ReadDate(pr, "merged_at"), status, url);
    }

    public async Task<bool> ContainsRevision(string expected, string observed, CancellationToken ct)
    {
        if (expected == observed)
            return true;
        if (observed.Length != 40 || !observed.All(Uri.IsHexDigit))
            return false;
        var comparison = await Get($"compare/{expected}...{observed}", ct);
        return GetString(comparison, "status") is "ahead" or "identical";
    }

    public async Task<bool> HasDesiredState(string classId, Guid labId, string original, string observed, CancellationToken ct)
    {
        if (!await ContainsRevision(original, observed, ct))
            return false;
        if (original == observed)
            return true;
        var path = $"gitops/environments/{classId}/{labId:N}.yaml";
        var expected = await ReadDeclaration(path, original, ct);
        return expected is not null && await ReadDeclaration(path, observed, ct) == expected;
    }
}
