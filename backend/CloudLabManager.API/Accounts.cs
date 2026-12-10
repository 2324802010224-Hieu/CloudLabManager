using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using CloudLabManager.Domain;
using CloudLabManager.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace CloudLabManager.API;

public sealed record AccountInput([EmailAddress, MaxLength(254)] string Email, [StringLength(120, MinimumLength = 2)] string Name,
    [MaxLength(64)] string Reference, [MaxLength(64)] string? Identity, Role Role,
    [StringLength(128, MinimumLength = 14)] string Password);
public sealed record AccountUpdate([StringLength(120, MinimumLength = 2)] string Name, bool Enabled, Role Role,
    [StringLength(128, MinimumLength = 14)] string? Password);
public sealed record MemberInput(Guid StudentId);

public sealed partial class CloudController
{
    [HttpGet("students"), Authorize(Roles = Staff)]
    public async Task<object> Students(CancellationToken ct)
    {
        var users = db.Users.Where(u => u.Role == Role.Student);
        if (!User.IsInRole(Admin))
            users = users.Where(u => db.ClassStudents.Any(s => s.StudentId == u.Id && VisibleClasses().Any(c => c.Id == s.ClassId)));
        return (await users.OrderBy(u => u.StudentRef).ToListAsync(ct)).Select(AuthController.PublicUser);
    }

    [HttpGet("accounts"), Authorize(Roles = Admin)]
    public async Task<object> Accounts(CancellationToken ct) =>
        (await db.Users.OrderBy(u => u.Role).ThenBy(u => u.Email).ToListAsync(ct)).Select(AuthController.PublicUser);

    [HttpPost("accounts"), Authorize(Roles = Admin)]
    public async Task<IActionResult> CreateAccount(AccountInput input, CancellationToken ct)
    {
        if (!ValidSlug(input.Reference, 64) || string.IsNullOrWhiteSpace(input.Name) ||
            (input.Identity is not null && !Regex.IsMatch(input.Identity, "^student-[a-z0-9-]{1,56}$")) ||
            (input.Identity is null && input.Reference.Length > 56))
            return Invalid("Kiểm tra mã định danh và tên người dùng.");
        var email = input.Email.Trim().ToLowerInvariant();
        var identity = input.Identity ?? $"student-{input.Reference}";
        await using var tx = await StoreGate.Acquire(db, "system/accounts", ct);
        if (await db.Users.AnyAsync(u => u.Email == email || u.StudentRef == input.Reference || u.IdentityRef == identity, ct))
            return Clash("Email hoặc mã định danh đã tồn tại.");
        var user = DemoSeed.Account(email, input.Name.Trim(), input.Reference, input.Role, input.Password, identity);
        db.Users.Add(user);
        Audit("AccountCreated", user.Id.ToString());
        await StoreGate.Save(db, tx, ct);
        return Created("/api/accounts", AuthController.PublicUser(user));
    }

    [HttpPut("accounts/{id:guid}"), Authorize(Roles = Admin)]
    public async Task<IActionResult> UpdateAccount(Guid id, AccountUpdate input, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, "system/accounts", ct);
        var user = await db.Users.FindAsync([id], ct);
        if (user is null)
            return NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) ||
            (user.Id == Actor && (!input.Enabled || input.Role != Role.Administrator)))
            return Invalid("Kiểm tra tên và giữ quyền cho tài khoản đang đăng nhập.");
        if (user.Role != input.Role && (await db.Classes.AnyAsync(c => c.LecturerId == id, ct) ||
            await db.ClassStudents.AnyAsync(s => s.StudentId == id, ct)))
            return Clash("Tài khoản còn liên kết với một lớp.");
        if (input.Enabled && string.IsNullOrEmpty(user.PasswordHash) && input.Password is null)
            return Invalid("Đặt mật khẩu trước khi kích hoạt tài khoản đã nhập.");
        user.Name = input.Name.Trim();
        user.Enabled = input.Enabled;
        user.Role = input.Role;
        if (input.Password is not null)
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, input.Password);
        Audit("AccountUpdated", id.ToString());
        await StoreGate.Save(db, tx, ct);
        return Ok(AuthController.PublicUser(user));
    }

    [HttpPost("classes/{id}/students"), Authorize(Roles = Staff)]
    public async Task<IActionResult> AddStudent(string id, MemberInput input, CancellationToken ct)
    {
        await using var tx = await StoreGate.Acquire(db, id, ct);
        if (!await VisibleClasses().AnyAsync(c => c.Id == id, ct))
            return NotFound();
        if (!await db.Users.AnyAsync(u => u.Id == input.StudentId && u.Role == Role.Student, ct))
            return Invalid("Tài khoản sinh viên không hợp lệ.");
        if (!await db.ClassStudents.AnyAsync(s => s.ClassId == id && s.StudentId == input.StudentId, ct))
        {
            db.ClassStudents.Add(new ClassStudent { ClassId = id, StudentId = input.StudentId });
            Audit("StudentAdded", input.StudentId.ToString(), id);
        }
        await StoreGate.Save(db, tx, ct);
        return NoContent();
    }

    [HttpPost("classes/{id}/students/import"), Authorize(Roles = Staff), RequestSizeLimit(2_100_000)]
    public async Task<IActionResult> Import(string id, IFormFile file, CancellationToken ct)
    {
        if (file.Length is 0 or > 2_000_000)
            return Invalid("Chọn tệp CSV hoặc XLSX dưới 2 MB.");
        await using var tx = await StoreGate.Acquire(db, id, ct);
        if (!await VisibleClasses().AnyAsync(c => c.Id == id, ct))
            return NotFound();
        if (tx is not null)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"system/accounts"}, 0))", ct);
        List<string[]> rows;
        try
        {
            using var stream = file.OpenReadStream();
            rows = Path.GetExtension(file.FileName).ToLowerInvariant() switch
            {
                ".csv" => CsvRows(stream),
                ".xlsx" => ExcelRows(stream),
                _ => []
            };
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or ClosedXML.Excel.Exceptions.ClosedXMLException)
        {
            return Invalid("Không đọc được tệp. Hãy dùng CSV UTF-8 hoặc XLSX hợp lệ.");
        }
        if (rows.Count is < 2 or > 501 || !rows[0].Select(x => x.Trim().ToLowerInvariant())
            .SequenceEqual(new[] { "email", "name", "studentref" }))
            return Invalid("Dùng tối đa 500 dòng và ba cột email,name,studentRef theo thứ tự.");
        var members = (await db.ClassStudents.Where(s => s.ClassId == id).Select(s => s.StudentId).ToListAsync(ct)).ToHashSet();
        var marked = new HashSet<string>();
        var references = new HashSet<string>();
        var added = 0;
        var created = 0;
        foreach (var row in rows.Skip(1))
        {
            if (row.Length != 3)
                return Invalid("Một dòng có số cột không hợp lệ.");
            var email = row[0].Trim().ToLowerInvariant();
            var name = row[1].Trim();
            var reference = row[2].Trim().ToLowerInvariant();
            if (email.Length > 254 || !new EmailAddressAttribute().IsValid(email) || name.Length is < 2 or > 120 ||
                !ValidSlug(reference, 56) || !marked.Add(email) || !references.Add(reference))
                return Invalid($"Dòng {marked.Count + 1} có dữ liệu thiếu, sai định dạng hoặc trùng.");
            var account = await db.Users.SingleOrDefaultAsync(u => u.Email == email, ct);
            if (account is null)
            {
                var identity = $"student-{reference}";
                if (await db.Users.AnyAsync(u => u.StudentRef == reference || u.IdentityRef == identity, ct))
                    return Clash($"Mã sinh viên {reference} đã tồn tại.");
                account = new User { Email = email, Name = name, StudentRef = reference,
                    IdentityRef = identity, Role = Role.Student, Enabled = false };
                db.Users.Add(account);
                created++;
            }
            if (account.Role != Role.Student || account.StudentRef != reference)
                return Clash("Email không khớp với mã sinh viên.");
            if (members.Add(account.Id))
            {
                db.ClassStudents.Add(new ClassStudent { ClassId = id, StudentId = account.Id });
                added++;
            }
        }
        Audit("StudentsImported", added.ToString(System.Globalization.CultureInfo.InvariantCulture), id);
        await StoreGate.Save(db, tx, ct);
        return Ok(new { added, created, pendingActivation = created });
    }

    private static List<string[]> CsvRows(Stream stream)
    {
        using var parser = new TextFieldParser(stream, Encoding.UTF8) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        var rows = new List<string[]>();
        while (!parser.EndOfData && rows.Count < 502)
            rows.Add(parser.ReadFields() ?? []);
        return rows;
    }

    private static List<string[]> ExcelRows(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        return workbook.Worksheet(1).RowsUsed().Take(502).Select(r =>
            Enumerable.Range(1, 3).Select(c => r.Cell(c).GetString()).ToArray()).ToList();
    }
}
