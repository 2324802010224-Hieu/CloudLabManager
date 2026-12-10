using CloudLabManager.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CloudLabManager.Infrastructure;

public static class DemoSeed
{
    public static async Task Initialize(CloudDb db, LabOptions options)
    {
        if (!await db.LabTemplates.AnyAsync())
        {
            db.LabTemplates.AddRange(
                Template("basics", "Kubernetes cơ bản", "Deployment, Pod và Service",
                    "Kiểm tra Pod Ready, xem log và dùng kubectl port-forward service/cloudlab-sample 8080:8080.",
                    "Giải thích quan hệ Deployment, Pod và ClusterIP Service."),
                Template("web", "Triển khai Web Application", "Ứng dụng web và ConfigMap",
                    "Đọc ConfigMap cloudlab-web và xác minh nội dung mẫu trên cổng 8080. Tạo ConfigMap cho workload của bạn.",
                    "Service trả nội dung được cấu hình theo bài."),
                Template("resources", "Kubernetes Resource Management", "Hạn mức CPU, RAM và số đối tượng",
                    "Đọc ResourceQuota và LimitRange. Gửi workload hợp lệ rồi thử workload vượt giới hạn chỉ trong Namespace đã cấp.",
                    "Ghi lại hạn mức đã dùng và phản hồi API theo kỳ vọng."),
                Template("security", "Kubernetes Security", "RBAC và cách ly mạng",
                    "Kiểm tra quyền đọc Pod được cấp và kết quả từ chối quyền trên Namespace kiểm thử do giảng viên chỉ định.",
                    "Nộp ma trận quyền và bằng chứng cách ly trên cụm có CNI thực thi NetworkPolicy."),
                Template("storage", "Kubernetes Storage", "PVC và workload có volume",
                    "Quan sát cloudlab-storage và Pod mẫu. Kiểm kê PVC/PV trước và sau thu hồi theo hướng dẫn giảng viên.",
                    "Ghi trạng thái PVC và giải thích chính sách lưu giữ."));
            db.ResourceProfiles.AddRange(
                new ResourceProfile { Id = "standard", Name = "Tiêu chuẩn", Cpu = 500, Memory = 512, Storage = 1024, Pods = 4 },
                new ResourceProfile { Id = "extended", Name = "Mở rộng", Cpu = 1000, Memory = 1024, Storage = 2048, Pods = 8 });
            db.SystemSettings.Add(new SystemSetting { Key = "data-retention-days", Value = "90" });
            await db.SaveChangesAsync();
        }

        if (await db.Users.AnyAsync())
            return;
        if (options.Mode != Mode.Demo)
        {
            if (!string.IsNullOrWhiteSpace(options.BootstrapAdminEmail) && options.BootstrapAdminPassword is { Length: >= 14 })
            {
                db.Users.Add(Account(options.BootstrapAdminEmail, "Quản trị viên", "bootstrap-admin",
                    Role.Administrator, options.BootstrapAdminPassword));
                await db.SaveChangesAsync();
            }
            return;
        }
        if (options.DemoPassword is not { Length: >= 12 } password)
            throw new InvalidOperationException("Set Lab__DemoPassword to at least 12 characters for the demo.");
        var admin = Account("admin@cloudlab.test", "Quản trị viên Demo", "demo-admin", Role.Administrator, password);
        var first = Account("lecturer@cloudlab.test", "Giảng viên Demo", "demo-lecturer", Role.Lecturer, password);
        var second = Account("lecturer2@cloudlab.test", "Giảng viên 02", "demo-lecturer-02", Role.Lecturer, password);
        var students = Enumerable.Range(1, 50).Select(i =>
            Account($"student{i:D2}@cloudlab.test", $"Sinh viên {i:D2}", $"sv-{i:D3}", Role.Student, password)).ToArray();
        db.Users.AddRange([admin, first, second, .. students]);
        var classes = new[]
        {
            new Class { Id = "cloud-class-01", Name = "Điện toán đám mây", Semester = "2026–2027",
                LecturerId = first.Id, Description = "Thực hành Kubernetes cơ bản và quản lý tài nguyên." },
            new Class { Id = "cloud-class-02", Name = "Hạ tầng và DevOps", Semester = "2026–2027",
                LecturerId = first.Id, Description = "Triển khai ứng dụng và GitOps." },
            new Class { Id = "cloud-class-03", Name = "Nền tảng Kubernetes", Semester = "2026–2027",
                LecturerId = second.Id, Description = "Phân quyền, mạng và lưu trữ." }
        };
        db.Classes.AddRange(classes);
        foreach (var c in classes)
            db.ClassStudents.AddRange((c == classes[0] ? students : students.Take(c == classes[1] ? 30 : 10))
                .Select(s => new ClassStudent { ClassId = c.Id, StudentId = s.Id }));
        var now = DateTime.UtcNow;
        var assignment = new LabAssignment { ClassId = classes[0].Id, TemplateId = "basics", ProfileId = "standard",
            Name = "Triển khai ứng dụng Nginx", StartsAt = now.AddDays(-2), EndsAt = now.AddDays(2) };
        db.LabAssignments.Add(assignment);
        var profile = await db.ResourceProfiles.FindAsync("standard") ?? throw new InvalidOperationException("Missing profile.");
        var states = new[] { LabStatus.Ready, LabStatus.Ready, LabStatus.Provisioning, LabStatus.Pending,
            LabStatus.Ready, LabStatus.Ready, LabStatus.Retired, LabStatus.Failed, LabStatus.Ready, LabStatus.Retired,
            LabStatus.Ready, LabStatus.Ready };
        for (var i = 0; i < states.Length; i++)
        {
            var status = states[i];
            var lab = NewLab(assignment, students[i], profile, Mode.Demo, now);
            lab.CreatedAt = now.AddDays(-1).AddMinutes(i);
            lab.ExpiresAt = i == 4 ? now.AddMinutes(54) : assignment.EndsAt;
            lab.Status = status;
            lab.SyncStatus = "Simulated";
            lab.HealthStatus = "Simulated";
            lab.Lifecycle = status == LabStatus.Retired ? Lifecycle.Retired : Lifecycle.Active;
            lab.ProvisionedAt = status is LabStatus.Ready or LabStatus.Retired
                ? lab.CreatedAt.AddSeconds(55 + i * 9) : null;
            lab.RetiredAt = status == LabStatus.Retired ? now.AddHours(-3) : null;
            lab.LastError = status == LabStatus.Failed ? "Lỗi đồng bộ mẫu trong Demo" : null;
            lab.EstimatedCost = 0.12m * (i + 1);
            db.LabEnvironments.Add(lab);
            db.LifecycleEvents.Add(new LifecycleEvent { LabId = lab.Id, At = lab.CreatedAt, Step = "Requested" });
            db.AuditLogs.Add(new AuditLog { At = now.AddMinutes(-8 * (i + 1)), ClassId = lab.ClassId,
                UserId = first.Id, Action = status == LabStatus.Retired ? "Retired" : "ProvisionRequested", Target = lab.Namespace });
            if (status == LabStatus.Ready)
            {
                for (var j = 0; j < 12; j++)
                    db.ResourceUsage.Add(new ResourceUsage { LabId = lab.Id, At = now.AddHours(j - 11),
                        CpuMilli = 26 + i * 6 + (j * 11 % 39), MemoryMiB = 39 + i * 3 + j * 2,
                        Pods = 1, Source = "SIMULATED" });
            }
            db.CostRecords.Add(new CostRecord { LabId = lab.Id, Scope = lab.Namespace, From = now.Date,
                To = now, CpuCost = lab.EstimatedCost.Value * 0.55m, MemoryCost = lab.EstimatedCost.Value * 0.45m,
                Source = "SIMULATED", Total = lab.EstimatedCost.Value });
        }
        await db.SaveChangesAsync();
    }

    public static User Account(string email, string name, string reference, Role role, string password, string? identity = null)
    {
        var user = new User { Email = email.Trim().ToLowerInvariant(), Name = name, StudentRef = reference,
            IdentityRef = identity ?? $"student-{reference}", Role = role };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        return user;
    }

    public static LabEnvironment NewLab(LabAssignment assignment, User student, ResourceProfile profile, Mode mode, DateTime now)
    {
        var lab = new LabEnvironment { AssignmentId = assignment.Id, ClassId = assignment.ClassId,
            StudentId = student.Id, StudentRef = student.StudentRef, IdentityRef = student.IdentityRef,
            TemplateId = assignment.TemplateId, ProfileId = profile.Id, Cpu = profile.Cpu, Memory = profile.Memory,
            Storage = profile.Storage, Pods = profile.Pods, CreatedAt = now, ExpiresAt = assignment.EndsAt,
            Retention = assignment.Retention, Mode = mode };
        lab.Namespace = $"cl-{lab.Id:N}";
        return lab;
    }

    private static LabTemplate Template(string id, string name, string description, string instructions, string criteria) =>
        new() { Id = id, Name = name, Description = description, Instructions = instructions, Criteria = criteria };
}
