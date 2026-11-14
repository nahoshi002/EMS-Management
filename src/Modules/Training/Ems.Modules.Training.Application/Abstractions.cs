using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Training.Application.Courses;
using Ems.Modules.Training.Application.Commitments;
using Ems.Modules.Training.Contracts;
using Ems.Modules.Training.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Training.Application;

public interface ITrainingDbContext : IUnitOfWork
{
    DbSet<TrainingCourse> TrainingCourses { get; }
    DbSet<TrainingCourseDetail> TrainingCourseDetails { get; }
    DbSet<TrainingEnrollment> TrainingEnrollments { get; }
    DbSet<TrainingEnrollmentState> TrainingEnrollmentStates { get; }
    DbSet<TrainingNeed> TrainingNeeds { get; }
    DbSet<TrainingCommitment> TrainingCommitments { get; }
    DbSet<TrainingRepayment> TrainingRepayments { get; }
}

/// <summary>Mã quyền TRN (vai trò "Đào tạo" theo sổ 06; ADMIN không) – chốt 2026-11-12.</summary>
public static class TrainingPermissions
{
    [PermissionInfo("Xem khóa đào tạo", "Xem danh sách và chi tiết khóa đào tạo.")]
    public const string CourseRead = "TRN.TrainingCourse.Read";

    /// <summary>Lập/sửa kế hoạch, bắt đầu, kết thúc, hủy khóa học.</summary>
    [PermissionInfo("Quản lý khóa đào tạo", "Tạo, sửa, bắt đầu, hoàn thành, hủy khóa đào tạo.")]
    public const string CourseManage = "TRN.TrainingCourse.Manage";

    /// <summary>API-TRN-05: trình khóa học + danh sách (hoặc học viên thêm sau) qua SYS.</summary>
    [PermissionInfo("Trình duyệt đào tạo", "Trình khóa đào tạo và danh sách đăng ký học vào quy trình duyệt.")]
    public const string CourseSubmit = "TRN.TrainingCourse.Submit";

    /// <summary>API-TRN-07: ghi danh, kết quả, ghi nhận chứng chỉ.</summary>
    [PermissionInfo("Quản lý học viên", "Ghi danh, rút tên, ghi kết quả và chứng chỉ của học viên.")]
    public const string EnrollmentManage = "TRN.TrainingEnrollment.Manage";

    [PermissionInfo("Xem nhu cầu đào tạo", "Xem danh sách nhu cầu đào tạo.")]
    public const string NeedRead = "TRN.TrainingNeed.Read";

    /// <summary>FR-TRN-001: gửi đề nghị.</summary>
    [PermissionInfo("Đề xuất nhu cầu đào tạo", "Lập nhu cầu đào tạo mới.")]
    public const string NeedCreate = "TRN.TrainingNeed.Create";

    /// <summary>Gắn khóa học, đóng/từ chối đề nghị.</summary>
    [PermissionInfo("Xử lý nhu cầu đào tạo", "Đưa nhu cầu vào kế hoạch hoặc đóng nhu cầu.")]
    public const string NeedManage = "TRN.TrainingNeed.Manage";

    /// <summary>API-TRN-06.</summary>
    [PermissionInfo("Xem báo cáo đào tạo", "Báo cáo khóa học, học viên, chi phí đào tạo.")]
    public const string ReportRead = "TRN.Report.Read";

    /// <summary>FR-TRN-006: xem cam kết đào tạo và khoản hoàn trả.</summary>
    [PermissionInfo("Xem cam kết đào tạo", "Xem cam kết phục vụ sau đào tạo và khoản bồi hoàn.")]
    public const string CommitmentRead = "TRN.TrainingCommitment.Read";

    /// <summary>FR-TRN-006: lập/hiệu lực/miễn cam kết; điều chỉnh, trình, hủy, ghi nhận thu khoản hoàn trả.</summary>
    [PermissionInfo("Quản lý cam kết đào tạo", "Lập, kích hoạt cam kết; điều chỉnh, thu, hủy khoản bồi hoàn.")]
    public const string CommitmentManage = "TRN.TrainingCommitment.Manage";
}

internal sealed class TrainingPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(TrainingPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>
/// FR-TRN-002 (chốt 2026-11-12): khóa học đã duyệt mà tăng dự toán quá ngưỡng thì phải duyệt lại. Ngưỡng = lớn hơn của % dự toán đã duyệt và số tuyệt đối;
/// mặc định 0 = mọi lần tăng đều duyệt lại. Giảm dự toán không cần duyệt lại.
/// </summary>
public sealed class TrainingOptions
{
    public const string SectionName = "Training";

    public decimal BudgetReapprovalPercent { get; set; }

    public decimal BudgetReapprovalAmount { get; set; }

    public bool RequiresReapproval(decimal? approved, decimal? proposed)
    {
        var increase = (proposed ?? 0) - (approved ?? 0);
        if (increase <= 0) return false;
        var threshold = Math.Max((approved ?? 0) * BudgetReapprovalPercent / 100m, BudgetReapprovalAmount);
        return increase > threshold;
    }
}

/// <summary>Khóa học/ghi danh làm nguồn liên kết đa loại (DOC học liệu, cam kết; SYS Workflow_Instance): dữ liệu TRN xem theo quyền đọc khóa học toàn công ty.</summary>
internal sealed class TrainingResourceAccess(string type, string readPermission, Func<ITrainingDbContext, Guid, CancellationToken, Task<bool>> exists, ITrainingDbContext db,
    IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(readPermission, cancellationToken) && await exists(db, resourceId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddTrainingApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, TrainingDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddOptions<TrainingOptions>();
        services.AddScoped<CourseViews>();
        services.AddScoped<ITrainingModuleApi, TrainingModuleApi>();
        services.AddScoped<CourseWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<CourseWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<CourseWorkflow>());
        services.AddScoped<EnrollmentWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<EnrollmentWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<EnrollmentWorkflow>());
        services.AddScoped<IResourceAccessProvider>(sp => new TrainingResourceAccess(CourseWorkflow.Type, TrainingPermissions.CourseRead,
            (db, id, ct) => db.TrainingCourses.AnyAsync(c => c.Id == id, ct), sp.GetRequiredService<ITrainingDbContext>(), sp.GetRequiredService<IPermissionService>()));
        services.AddScoped<IResourceAccessProvider>(sp => new TrainingResourceAccess(EnrollmentWorkflow.Type, TrainingPermissions.CourseRead,
            (db, id, ct) => db.TrainingEnrollments.AnyAsync(e => e.Id == id, ct), sp.GetRequiredService<ITrainingDbContext>(),
            sp.GetRequiredService<IPermissionService>()));
        // FR-TRN-006: cam kết/khoản hoàn trả làm nguồn liên kết DOC (văn bản ký, chứng từ thu) và nguồn duyệt SYS.
        services.AddScoped<CommitmentViews>();
        services.AddScoped<CommitmentLifecycleService>();
        services.AddScoped<RepaymentWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<RepaymentWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<RepaymentWorkflow>());
        services.AddScoped<IResourceAccessProvider>(sp => new TrainingResourceAccess(CommitmentViews.CommitmentType, TrainingPermissions.CommitmentRead,
            (db, id, ct) => db.TrainingCommitments.AnyAsync(c => c.Id == id, ct), sp.GetRequiredService<ITrainingDbContext>(),
            sp.GetRequiredService<IPermissionService>()));
        services.AddScoped<IResourceAccessProvider>(sp => new TrainingResourceAccess(RepaymentWorkflow.Type, TrainingPermissions.CommitmentRead,
            (db, id, ct) => db.TrainingRepayments.AnyAsync(r => r.Id == id, ct), sp.GetRequiredService<ITrainingDbContext>(),
            sp.GetRequiredService<IPermissionService>()));
        return services;
    }
}
