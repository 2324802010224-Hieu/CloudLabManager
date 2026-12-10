using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using CloudLabManager.Application;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CloudLabManager.API;

public sealed record ProvisionInput(Guid AssignmentId, [MaxLength(50)] Guid[]? StudentIds, bool WholeClass,
    [StringLength(80, MinimumLength = 8)] string IdempotencyKey);
public sealed record ExtendInput(DateTimeOffset NewExpiry, [StringLength(600, MinimumLength = 4)] string Reason);
public sealed record ReviewInput(bool Approve);
public sealed record EvidenceInput([StringLength(1500, MinimumLength = 10)] string Reference);

public sealed partial class CloudController
{
    [HttpGet("environments")]
    public async Task<object> Environments(string? classId, LabStatus? status, bool expiring, CancellationToken ct)
    {
        var labs = VisibleLabs();
        if (classId is not null)
            labs = labs.Where(l => l.ClassId == classId);
        if (status.HasValue)
            labs = labs.Where(l => l.Status == status.Value);
        if (expiring)
        {
            var today = Now.AddHours(24);
            labs = labs.Where(l => l.Status == LabStatus.Ready && l.ExpiresAt <= today);
        }
        return await labs.OrderByDescending(l => l.CreatedAt).Take(2000).ToListAsync(ct);
    }

    [HttpGet("environments/{id:guid}")]
    public async Task<IActionResult> Environment(Guid id, CancellationToken ct)
    {
        var lab = await VisibleLabs().SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lab is null)
            return NotFound();
        var events = await db.LifecycleEvents.Where(e => e.LabId == id).OrderByDescending(e => e.At).Take(100).ToListAsync(ct);
        var recentUsage = await db.ResourceUsage.Where(r => r.LabId == id)
            .OrderByDescending(r => r.At).Take(100).ToListAsync(ct);
        var assignment = await db.LabAssignments.FindAsync([lab.AssignmentId], ct);
        var template = await db.LabTemplates.FindAsync([lab.TemplateId], ct);
        return Ok(new { lab, events, usage = recentUsage.OrderBy(row => row.At), assignment, template,
            accessGuide = lab.Status == LabStatus.Ready && lab.ExpiresAt > Now && lab.Mode != Mode.Demo ? Settings.AccessGuide : null });
    }

    [HttpPost("classes/{classId}/provision"), Authorize(Roles = Staff)]
    public async Task<IActionResult> Provision(string classId, ProvisionInput input, CancellationToken ct)
    {
        var ids = input.StudentIds?.Distinct().Order().ToArray() ?? [];
        if (!System.Text.RegularExpressions.Regex.IsMatch(input.IdempotencyKey, "^[a-zA-Z0-9_.-]{8,80}$") ||
            (input.WholeClass ? ids.Length != 0 : ids.Length == 0))
            return Invalid("Chọn cả lớp hoặc danh sách sinh viên.");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{classId}:{input.AssignmentId}:{input.WholeClass}:{string.Join(",", ids)}")));
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        if (!await VisibleClasses().AnyAsync(c => c.Id == classId, ct))
            return NotFound();
        var prior = await db.ProvisionRequests.SingleOrDefaultAsync(r => r.RequestedBy == Actor &&
            r.IdempotencyKey == input.IdempotencyKey, ct);
        if (prior is not null)
            return prior.Fingerprint == fingerprint ? Accepted(prior) : Clash("Mã yêu cầu đã dùng với dữ liệu khác.");
        var assignment = await db.LabAssignments.SingleOrDefaultAsync(a => a.Id == input.AssignmentId && a.ClassId == classId, ct);
        if (assignment is null || assignment.StartsAt > Now || assignment.EndsAt <= Now ||
            !await db.LabTemplates.AnyAsync(t => t.Id == assignment.TemplateId && t.Enabled, ct))
            return Invalid("Bài thực hành chưa bắt đầu, đã hết hạn hoặc không khả dụng.");
        var members = await db.ClassStudents.Where(s => s.ClassId == classId && (input.WholeClass || ids.Contains(s.StudentId)))
            .Join(db.Users, s => s.StudentId, u => u.Id, (s, u) => u).Take(51).ToListAsync(ct);
        if (members.Count is 0 or > 50 || (!input.WholeClass && members.Count != ids.Length) ||
            members.Any(u => u.Role != Role.Student || !u.Enabled))
            return Invalid("Danh sách cần từ 1 đến 50 tài khoản sinh viên đã kích hoạt trong lớp.");
        var selected = members.Select(u => u.Id).ToArray();
        var live = await db.LabEnvironments.Where(l => l.ClassId == classId && selected.Contains(l.StudentId) &&
            l.Lifecycle != Lifecycle.Retired).Select(l => l.StudentId).ToListAsync(ct);
        if (!input.WholeClass && live.Count > 0)
            return Clash("Sinh viên đã có môi trường chưa thu hồi trong lớp này.");
        var profile = await db.ResourceProfiles.SingleAsync(q => q.Id == assignment.ProfileId, ct);
        var labs = members.Where(user => !live.Contains(user.Id))
            .Select(user => DemoSeed.NewLab(assignment, user, profile, Settings.Mode, Now)).ToArray();
        if (labs.Length == 0)
            return Clash("Các sinh viên được chọn đều đã có môi trường.");
        var request = new ProvisionRequest { RequestedBy = Actor, ClassId = classId, AssignmentId = assignment.Id,
            IdempotencyKey = input.IdempotencyKey, Fingerprint = fingerprint, LabIds = labs.Select(l => l.Id).ToArray(), RequestedAt = Now };
        db.LabEnvironments.AddRange(labs);
        db.ProvisionRequests.Add(request);
        db.GitOpsOperations.Add(LifecycleEngine.Create(classId, request.LabIds, OperationKind.Provision, Now));
        foreach (var l in labs)
            db.LifecycleEvents.Add(new LifecycleEvent { LabId = l.Id, At = Now, Step = "Requested" });
        Audit("ProvisionRequested", request.Id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Accepted(request);
    }

    [HttpPost("environments/{id:guid}/extensions"), Authorize(Roles = "Student")]
    public async Task<IActionResult> RequestExtension(Guid id, ExtendInput input, CancellationToken ct)
    {
        var classId = await VisibleLabs().Where(l => l.Id == id).Select(l => l.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var lab = await VisibleLabs().SingleAsync(l => l.Id == id, ct);
        if (!LifecycleRules.CanExtend(lab, input.NewExpiry.UtcDateTime, Now) || string.IsNullOrWhiteSpace(input.Reason) ||
            await HasOperation(id, classId, ct))
            return Clash("Môi trường hiện không thể gia hạn.");
        if (await db.ExtensionRequests.AnyAsync(r => r.LabId == id && (r.Status == ExtensionStatus.Pending || r.Status == ExtensionStatus.Approved), ct))
            return Clash("Đã có yêu cầu gia hạn đang xử lý.");
        var extension = new ExtensionRequest { LabId = id, StudentId = Actor, NewExpiry = input.NewExpiry.UtcDateTime,
            RequestedAt = Now, Reason = input.Reason.Trim() };
        db.ExtensionRequests.Add(extension);
        Audit("ExtensionRequested", extension.Id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Accepted(extension);
    }

    [HttpGet("extensions")]
    public async Task<object> Extensions(CancellationToken ct) => await db.ExtensionRequests
        .Where(r => VisibleLabs().Any(l => l.Id == r.LabId)).OrderByDescending(r => r.RequestedAt).Take(500).ToListAsync(ct);

    [HttpPost("environments/{id:guid}/extend"), Authorize(Roles = Staff)]
    public async Task<IActionResult> Extend(Guid id, ExtendInput input, CancellationToken ct)
    {
        var classId = await VisibleLabs().Where(l => l.Id == id).Select(l => l.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var lab = await VisibleLabs().SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lab is null)
            return NotFound();
        if (!LifecycleRules.CanExtend(lab, input.NewExpiry.UtcDateTime, Now) || string.IsNullOrWhiteSpace(input.Reason) ||
            await HasOperation(id, classId, ct) ||
            await db.ExtensionRequests.AnyAsync(r => r.LabId == id &&
                (r.Status == ExtensionStatus.Pending || r.Status == ExtensionStatus.Approved), ct))
            return Clash("Thời hạn hoặc yêu cầu hiện tại không cho phép gia hạn trực tiếp.");
        var extension = new ExtensionRequest { LabId = id, StudentId = lab.StudentId, Status = ExtensionStatus.Approved,
            NewExpiry = input.NewExpiry.UtcDateTime, RequestedAt = Now, Reason = input.Reason.Trim() };
        var op = LifecycleEngine.Create(classId, [id], OperationKind.Extend, Now);
        op.NewExpiry = extension.NewExpiry;
        op.ExtensionId = extension.Id;
        db.ExtensionRequests.Add(extension);
        db.GitOpsOperations.Add(op);
        Audit("ExtensionApproved", extension.Id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Accepted(extension);
    }

    [HttpPost("extensions/{id:guid}/review"), Authorize(Roles = Staff)]
    public async Task<IActionResult> ReviewExtension(Guid id, ReviewInput input, CancellationToken ct)
    {
        var classId = await db.ExtensionRequests.Where(e => e.Id == id).Join(VisibleLabs(),
            e => e.LabId, l => l.Id, (e, l) => l.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var extension = await db.ExtensionRequests.SingleAsync(e => e.Id == id, ct);
        var lab = await VisibleLabs().SingleOrDefaultAsync(l => l.Id == extension.LabId, ct);
        if (lab is null)
            return NotFound();
        if (extension.Status != ExtensionStatus.Pending)
            return Clash("Yêu cầu đã được xử lý.");
        if (input.Approve)
        {
            if (!LifecycleRules.CanExtend(lab, extension.NewExpiry, Now) || await HasOperation(lab.Id, classId, ct))
                return Clash("Thời hạn hoặc trạng thái môi trường đã thay đổi.");
            extension.Status = ExtensionStatus.Approved;
            var op = LifecycleEngine.Create(classId, [lab.Id], OperationKind.Extend, Now);
            op.NewExpiry = extension.NewExpiry;
            op.ExtensionId = extension.Id;
            db.GitOpsOperations.Add(op);
        }
        else
            extension.Status = ExtensionStatus.Rejected;
        Audit(input.Approve ? "ExtensionApproved" : "ExtensionRejected", id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Ok(extension);
    }

    [HttpPost("environments/{id:guid}/retire"), Authorize(Roles = Staff)]
    public async Task<IActionResult> Retire(Guid id, CancellationToken ct)
    {
        var classId = await VisibleLabs().Where(l => l.Id == id).Select(l => l.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var lab = await VisibleLabs().SingleOrDefaultAsync(l => l.Id == id, ct);
        if (lab is null)
            return NotFound();
        if (lab.Lifecycle != Lifecycle.Active || lab.Status != LabStatus.Ready || await HasOperation(id, classId, ct))
            return Clash("Môi trường hiện không thể thu hồi.");
        var pending = await db.ExtensionRequests.Where(r => r.LabId == id && r.Status == ExtensionStatus.Pending).ToListAsync(ct);
        foreach (var access in pending)
            access.Status = ExtensionStatus.Rejected;
        lab.Status = LabStatus.Expired;
        db.GitOpsOperations.Add(LifecycleEngine.Create(classId, [id], OperationKind.Revoke, Now));
        Audit("RetirementRequested", id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Accepted();
    }

    [HttpPost("environments/{id:guid}/evidence/{kind}"), Authorize(Roles = Admin)]
    public async Task<IActionResult> Evidence(Guid id, string kind, EvidenceInput input, CancellationToken ct)
    {
        var reference = input.Reference.Trim();
        if (reference.Length < 10)
            return Invalid("Cung cấp tham chiếu biên bản đã kiểm chứng.");
        var classId = await VisibleLabs().Where(l => l.Id == id).Select(l => l.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var lab = await VisibleLabs().SingleAsync(l => l.Id == id, ct);
        if (kind == "retention" && lab.Lifecycle == Lifecycle.Retiring && lab.Retention == Retention.Retain)
            lab.RetentionEvidence = reference;
        else if (kind == "cloud" && lab.Lifecycle == Lifecycle.Purging && lab.Mode == Mode.Aws)
            lab.CloudEvidence = reference;
        else
            return Invalid("Loại bằng chứng không phù hợp với trạng thái môi trường.");
        Audit("InventoryEvidence", id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return NoContent();
    }

    [HttpGet("gitops"), Authorize(Roles = Staff)]
    public async Task<object> GitOps(CancellationToken ct) => await db.GitOpsOperations
        .Where(o => VisibleClasses().Any(c => c.Id == o.ClassId))
        .OrderByDescending(o => o.CreatedAt).Take(500).ToListAsync(ct);

    [HttpPost("gitops/{id:guid}/retry"), Authorize(Roles = Staff)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        var classId = await db.GitOpsOperations.Where(o => o.Id == id && VisibleClasses().Any(c => c.Id == o.ClassId))
            .Select(o => o.ClassId).SingleOrDefaultAsync(ct);
        if (classId is null)
            return NotFound();
        await using var tx = await StoreGate.Acquire(db, classId, ct);
        var op = await db.GitOpsOperations.SingleOrDefaultAsync(o => o.Id == id && VisibleClasses().Any(c => c.Id == o.ClassId), ct);
        if (op is null)
            return NotFound();
        if (op.Status != OperationStatus.Failed)
            return Clash("Chỉ thử lại tác vụ gặp lỗi.");
        op.Status = op.CommitSha is not null ? OperationStatus.Synchronizing :
            op.PullRequestNumber.HasValue ? OperationStatus.AwaitingApproval : OperationStatus.Queued;
        op.Retries = 0;
        op.LastError = null;
        op.NextAttemptAt = Now;
        op.DeadlineAt = Now.AddMinutes(op.Status == OperationStatus.Synchronizing
            ? Settings.SyncTimeoutMinutes : Settings.ApprovalTimeoutHours * 60);
        Audit("OperationRetried", id.ToString(), classId);
        await StoreGate.Save(db, tx, ct);
        return Accepted(op);
    }

    private Task<bool> HasOperation(Guid labId, string classId, CancellationToken ct) => db.GitOpsOperations
        .AnyAsync(o => o.ClassId == classId && o.Status != OperationStatus.Completed && o.LabIds.Contains(labId), ct);
}
