using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CloudLabManager.API;

public sealed record ClassInput([StringLength(24, MinimumLength = 2)] string Id,
    [StringLength(120, MinimumLength = 2)] string Name, [StringLength(40, MinimumLength = 2)] string Semester,
    [MaxLength(1000)] string? Description, Guid? LecturerId);
public sealed record AssignmentInput([StringLength(120, MinimumLength = 2)] string Name,
    [MaxLength(32)] string TemplateId, [MaxLength(40)] string ProfileId,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, Retention Retention);
public sealed record TemplateInput([StringLength(120, MinimumLength = 2)] string Name,
    [MaxLength(300)] string Description, [MaxLength(3000)] string Instructions,
    [MaxLength(2000)] string Criteria, bool Enabled);
public sealed record ProfileInput([StringLength(40, MinimumLength = 2)] string Id, [StringLength(120, MinimumLength = 2)] string Name,
    [Range(100, 8000)] int Cpu, [Range(128, 16384)] int Memory, [Range(1024, 51200)] int Storage, [Range(1, 20)] int Pods);

[ApiController, Route("api"), Authorize]
public sealed partial class CloudController(CloudDb db, IOptions<LabOptions> options, TimeProvider clock) : ControllerBase
{
    private const string Staff = "Administrator,Lecturer";
    private const string Admin = "Administrator";
    private Guid Actor => Guid.Parse(User.FindFirstValue("sub")!);
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private LabOptions Settings => options.Value;

    private IQueryable<Class> VisibleClasses() => User.IsInRole(Admin) ? db.Classes :
        User.IsInRole("Lecturer") ? db.Classes.Where(c => c.LecturerId == Actor) :
        db.Classes.Where(c => db.ClassStudents.Any(s => s.ClassId == c.Id && s.StudentId == Actor));

    private IQueryable<LabEnvironment> VisibleLabs()
    {
        var labs = db.LabEnvironments.Where(l => l.Mode == Settings.Mode &&
            VisibleClasses().Any(c => c.Id == l.ClassId));
        return User.IsInRole("Student") ? labs.Where(l => l.StudentId == Actor) : labs;
    }

    private void Audit(string action, string target, string? classId = null) =>
        db.AuditLogs.Add(new AuditLog { UserId = Actor, Action = action, Target = target, ClassId = classId, At = Now });

    private IActionResult Invalid(string message) => BadRequest(new { detail = message });
    private IActionResult Clash(string message) => Conflict(new { detail = message });
    private static bool ValidSlug(string value, int max) =>
        value.Length <= max && Regex.IsMatch(value, "^[a-z0-9][a-z0-9-]*[a-z0-9]$");

    [HttpGet("classes")]
    public async Task<object> Classes(CancellationToken ct) => await VisibleClasses().OrderBy(c => c.Name)
        .Select(c => new { c.Id, c.Name, c.Semester, c.Description, c.LecturerId,
            students = db.ClassStudents.Count(s => s.ClassId == c.Id),
            assignments = db.LabAssignments.Count(a => a.ClassId == c.Id) }).ToListAsync(ct);

    [HttpGet("classes/{id}")]
    public async Task<IActionResult> Class(string id, CancellationToken ct)
    {
        var c = await VisibleClasses().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
            return NotFound();
        var students = User.IsInRole("Student") ? [] : await db.ClassStudents.Where(s => s.ClassId == id)
            .Join(db.Users, s => s.StudentId, u => u.Id, (s, u) => new { u.Id, u.Name, u.Email, u.StudentRef, u.Enabled })
            .OrderBy(u => u.StudentRef).ToListAsync(ct);
        var assignments = await db.LabAssignments.Where(a => a.ClassId == id).OrderBy(a => a.StartsAt).ToListAsync(ct);
        return Ok(new { @class = c, students, assignments });
    }

    [HttpPost("classes"), Authorize(Roles = Staff)]
    public async Task<IActionResult> CreateClass(ClassInput input, CancellationToken ct)
    {
        if (!ValidSlug(input.Id, 24) || string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Semester))
            return Invalid("Kiểm tra mã lớp, tên và học kỳ.");
        await using var tx = await StoreGate.Acquire(db, input.Id, ct);
        if (await db.Classes.AnyAsync(c => c.Id == input.Id, ct))
            return Clash("Mã lớp đã tồn tại.");
        var lecturer = User.IsInRole(Admin) ? input.LecturerId : Actor;
        if (lecturer is null || !await db.Users.AnyAsync(u => u.Id == lecturer && u.Role == Role.Lecturer && u.Enabled, ct))
            return Invalid("Chọn giảng viên đang hoạt động.");
        var c = new Class { Id = input.Id, Name = input.Name.Trim(), Semester = input.Semester.Trim(),
            Description = input.Description?.Trim() ?? "", LecturerId = lecturer.Value, CreatedAt = Now };
        db.Classes.Add(c);
        Audit("ClassCreated", c.Id, c.Id);
        await StoreGate.Save(db, tx, ct);
        return Created($"/api/classes/{c.Id}", c);
    }

    [HttpPut("classes/{id}"), Authorize(Roles = Staff)]
    public async Task<IActionResult> UpdateClass(string id, ClassInput input, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, id, ct);
        var c = await VisibleClasses().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
            return NotFound();
        if (input.Id != id || string.IsNullOrWhiteSpace(input.Name) || string.IsNullOrWhiteSpace(input.Semester))
            return Invalid("Kiểm tra mã lớp, tên và học kỳ.");
        c.Name = input.Name.Trim();
        c.Semester = input.Semester.Trim();
        c.Description = input.Description?.Trim() ?? "";
        if (User.IsInRole(Admin) && input.LecturerId is Guid lecturer)
        {
            if (!await db.Users.AnyAsync(u => u.Id == lecturer && u.Role == Role.Lecturer && u.Enabled, ct))
                return Invalid("Chọn giảng viên đang hoạt động.");
            c.LecturerId = lecturer;
        }
        Audit("ClassUpdated", c.Id, c.Id);
        await StoreGate.Save(db, tx, ct);
        return Ok(c);
    }

    [HttpGet("assignments")]
    public async Task<object> Assignments(CancellationToken ct) => await db.LabAssignments
        .Where(a => VisibleClasses().Any(c => c.Id == a.ClassId))
        .OrderByDescending(a => a.StartsAt).ToListAsync(ct);

    [HttpPost("classes/{id}/assignments"), Authorize(Roles = Staff)]
    public async Task<IActionResult> CreateAssignment(string id, AssignmentInput input, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, id, ct);
        if (!await VisibleClasses().AnyAsync(c => c.Id == id, ct))
            return NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.EndsAt <= input.StartsAt || input.EndsAt <= Now ||
            input.EndsAt > Now.AddDays(30) || !await db.LabTemplates.AnyAsync(t => t.Id == input.TemplateId && t.Enabled, ct) ||
            !await db.ResourceProfiles.AnyAsync(p => p.Id == input.ProfileId, ct))
            return Invalid("Kiểm tra mẫu bài, hồ sơ hạn mức và thời điểm kết thúc trong 30 ngày.");
        var assignment = new LabAssignment { ClassId = id, TemplateId = input.TemplateId, ProfileId = input.ProfileId,
            Name = input.Name.Trim(), StartsAt = input.StartsAt.UtcDateTime, EndsAt = input.EndsAt.UtcDateTime,
            Retention = input.Retention };
        db.LabAssignments.Add(assignment);
        Audit("AssignmentCreated", assignment.Id.ToString(), id);
        await StoreGate.Save(db, tx, ct);
        return Created($"/api/classes/{id}", assignment);
    }

    [HttpGet("templates")]
    public async Task<object> Templates(CancellationToken ct) => await db.LabTemplates
        .Where(t => t.Enabled || User.IsInRole(Admin)).OrderBy(t => t.Name).ToListAsync(ct);

    [HttpPut("templates/{id}"), Authorize(Roles = Admin)]
    public async Task<IActionResult> UpdateTemplate(string id, TemplateInput input, CancellationToken ct)
    {
        var template = await db.LabTemplates.FindAsync([id], ct);
        if (template is null)
            return NotFound();
        template.Name = input.Name.Trim();
        template.Description = input.Description.Trim();
        template.Instructions = input.Instructions.Trim();
        template.Criteria = input.Criteria.Trim();
        template.Enabled = input.Enabled;
        Audit("TemplateUpdated", id);
        await db.SaveChangesAsync(ct);
        return Ok(template);
    }

    [HttpGet("profiles")]
    public async Task<object> Profiles(CancellationToken ct) => await db.ResourceProfiles.OrderBy(x => x.Name).ToListAsync(ct);

    [HttpPost("profiles"), Authorize(Roles = Admin)]
    public async Task<IActionResult> CreateProfile(ProfileInput input, CancellationToken ct)
    {
        if (!ValidSlug(input.Id, 40) || string.IsNullOrWhiteSpace(input.Name))
            return Invalid("Kiểm tra mã hồ sơ và tên.");
        if (await db.ResourceProfiles.AnyAsync(p => p.Id == input.Id, ct))
            return Clash("Mã hồ sơ đã tồn tại.");
        var profile = new ResourceProfile { Id = input.Id, Name = input.Name.Trim(), Cpu = input.Cpu,
            Memory = input.Memory, Storage = input.Storage, Pods = input.Pods };
        db.ResourceProfiles.Add(profile);
        Audit("ProfileCreated", profile.Id);
        await db.SaveChangesAsync(ct);
        return Created("/api/profiles", profile);
    }
}
