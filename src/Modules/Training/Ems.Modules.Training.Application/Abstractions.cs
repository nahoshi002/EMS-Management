using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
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

internal sealed class TrainingPermissionProvider() : ConstantsPermissionProvider(typeof(TrainingPermissions));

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

/// <summary>
/// Phạm vi dữ liệu đào tạo theo nhân viên (FR-IAM-004; C16 – chốt 2026-12-12: đào tạo lọc theo phạm vi khoa). Company – mọi người; Department – nhân viên có
/// phân công chính hôm nay tại đơn vị; Self – nhân viên gắn với tài khoản; Assigned_Record – Employee_ID được giao. Null = không giới hạn (cùng quy ước TIME).
/// </summary>
internal sealed class TrainingAccess(IPermissionService permissions, ICurrentUser currentUser, Ems.Modules.Security.Contracts.ISecurityModuleApi security,
    Ems.Modules.HumanResource.Contracts.IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    private readonly Dictionary<string, IReadOnlyCollection<Guid>?> _employees = new(StringComparer.Ordinal);

    public Guid Me => currentUser.UserId;

    /// <summary>Nhân viên trong phạm vi quyền (null = toàn công ty); nhớ theo mã quyền trong một request.</summary>
    public async Task<IReadOnlyCollection<Guid>?> EmployeesAsync(string permissionCode, CancellationToken cancellationToken)
    {
        if (_employees.TryGetValue(permissionCode, out var cached)) return cached;
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.HasCompany()) return _employees[permissionCode] = null;
        var ids = scopes.AssignedIds().ToHashSet();
        if (scopes.HasSelf() && await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken) is { } self) ids.Add(self);
        var departments = scopes.DepartmentIds().Distinct().ToList();
        if (departments.Count > 0)
            ids.UnionWith(await humanResource.GetPrimaryEmployeeIdsAsync(departments, Ems.SharedKernel.Time.EmsTime.GetLocalToday(clock), cancellationToken));
        return _employees[permissionCode] = ids;
    }

    public async Task<bool> CanAccessAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await EmployeesAsync(permissionCode, cancellationToken) is not { } ids || ids.Contains(employeeId);

    /// <summary>
    /// Khóa học xem được: toàn công ty → mọi khóa; giới hạn → khóa còn nhận ghi danh (để cử người trong phạm vi đi học), khóa có học viên trong phạm vi,
    /// hoặc khóa do chính mình lập.
    /// </summary>
    public async Task<IQueryable<TrainingCourse>> CoursesAsync(ITrainingDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scope = await EmployeesAsync(permissionCode, cancellationToken);
        if (scope is null) return db.TrainingCourses;
        var ids = scope.ToList();
        var me = currentUser.UserId;
        var withMine = db.TrainingEnrollments.Where(e => ids.Contains(e.EmployeeId)).Select(e => e.TrainingCourseId);
        return db.TrainingCourses.Where(c => (c.Status != TrainingCourseStatus.Completed && c.Status != TrainingCourseStatus.Cancelled)
                                             || withMine.Contains(c.Id) || c.CreatedByUserId == me);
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
        services.AddExportNameLookup<ITrainingDbContext>(RefKinds.TrainingCourse, async (db, ids, ct) =>
            await db.TrainingCourses.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => $"{c.Code} – {c.Name}", ct));

        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, TrainingDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddOptions<TrainingOptions>();
        services.AddScoped<CourseViews>();
        services.AddScoped<TrainingAccess>();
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
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// Đối tượng/khóa học của đề nghị đào tạo đổi sang tên qua bộ tra tên (Training_Course đăng ký dưới đây).
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddExportNameLookup<ITrainingDbContext>(RefKinds.TrainingCourse, async (db, ids, ct) =>
            await db.TrainingCourses.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => $"{c.Code} – {c.Name}", ct));

        services.AddArrayExport<TrainingCourseDto>("Training_Course", TrainingPermissions.CourseRead, ["Status", "Starting_Within_Days"],
            f =>
            {
                var status = f.Enum<TrainingCourseStatus>("Status");
                if (status.IsFailure) return status.Error;
                var days = f.Text("Starting_Within_Days");
                int? within = null;
                if (days is not null)
                {
                    if (!int.TryParse(days, out var n) || n < 0)
                        return Ems.SharedKernel.Results.Error.Validation("EXPORT_FILTER_INVALID", "Tham số Starting_Within_Days phải là số nguyên không âm.",
                            new Dictionary<string, string[]> { ["Starting_Within_Days"] = ["Starting_Within_Days phải là số nguyên không âm."] });
                    within = n;
                }
                return ListExports.Array(new ListTrainingCoursesQuery(status.Value, within));
            },
            ListExports.Col<TrainingCourseDto>("Mã", r => r.Code),
            ListExports.Col<TrainingCourseDto>("Tên", r => r.Name),
            ListExports.Col<TrainingCourseDto>("Bắt đầu", r => r.StartAt, CellKind.DateTime),
            ListExports.Col<TrainingCourseDto>("Kết thúc", r => r.EndAt, CellKind.DateTime),
            ListExports.Col<TrainingCourseDto>("Dự toán", r => r.BudgetAmount, CellKind.Number),
            ListExports.Col<TrainingCourseDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddArrayExport<TrainingNeedDto>("Training_Need", TrainingPermissions.NeedRead, ["Status"],
            f =>
            {
                var status = f.Enum<TrainingNeedStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new ListTrainingNeedsQuery(status.Value));
            },
            ListExports.Col<TrainingNeedDto>("Mục tiêu", r => r.Objective),
            ListExports.Ref<TrainingNeedDto>("Đối tượng – nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Ref<TrainingNeedDto>("Đối tượng – chức danh", r => r.PositionId, RefKinds.Position),
            ListExports.Ref<TrainingNeedDto>("Đối tượng – loại bằng cấp", r => r.CredentialTypeId, RefKinds.CredentialType),
            ListExports.Col<TrainingNeedDto>("Lý do", r => r.Reason),
            ListExports.Ref<TrainingNeedDto>("Khóa học", r => r.TrainingCourseId, RefKinds.TrainingCourse),
            ListExports.Col<TrainingNeedDto>("Trạng thái", r => StatusLabels.Of(r.Status)),
            ListExports.Col<TrainingNeedDto>("Tạo lúc", r => r.CreatedAt, CellKind.DateTime));

        services.AddArrayExport<TrainingCommitmentViewDto>("Training_Commitment", TrainingPermissions.CommitmentRead,
            ["Status", "Training_Course_ID", "Employee_ID"],
            f =>
            {
                var status = f.Enum<TrainingCommitmentStatus>("Status");
                if (status.IsFailure) return status.Error;
                var course = f.Guid("Training_Course_ID");
                if (course.IsFailure) return course.Error;
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                return ListExports.Array(new ListTrainingCommitmentsQuery(status.Value, course.Value, employee.Value));
            },
            ListExports.Col<TrainingCommitmentViewDto>("Nhân viên", r => $"{r.EmployeeCode} – {r.EmployeeName}"),
            ListExports.Col<TrainingCommitmentViewDto>("Khóa học", r => $"{r.CourseCode} · {r.CourseName}"),
            ListExports.Col<TrainingCommitmentViewDto>("Số tháng phục vụ", r => r.Commitment.ServiceMonths, CellKind.Number),
            ListExports.Col<TrainingCommitmentViewDto>("Số tiền cam kết", r => r.Commitment.Amount, CellKind.Number),
            ListExports.Col<TrainingCommitmentViewDto>("Tiền tệ", r => r.Commitment.CurrencyCode),
            ListExports.Col<TrainingCommitmentViewDto>("Nghĩa vụ từ", r => r.Commitment.StartDate, CellKind.Date),
            ListExports.Col<TrainingCommitmentViewDto>("Nghĩa vụ đến", r => r.Commitment.EndDate, CellKind.Date),
            ListExports.Col<TrainingCommitmentViewDto>("Trạng thái", r => StatusLabels.Of(r.Commitment.Status)));
    }
}
