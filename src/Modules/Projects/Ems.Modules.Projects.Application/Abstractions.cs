using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Projects.Application.Plans;
using Ems.Modules.Projects.Contracts;
using Ems.Modules.Projects.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Projects.Application;

public interface IProjectsDbContext : IUnitOfWork
{
    DbSet<Project> Projects { get; }
    DbSet<ProjectBaseline> ProjectBaselines { get; }
    DbSet<ProjectTask> ProjectTasks { get; }
    DbSet<ProjectTaskDependency> ProjectTaskDependencies { get; }
    DbSet<ProjectTaskUpdate> ProjectTaskUpdates { get; }
    DbSet<ProjectMilestone> ProjectMilestones { get; }
    DbSet<Timesheet> Timesheets { get; }
    DbSet<ProjectLaborRate> ProjectLaborRates { get; }
}

/// <summary>
/// Mã quyền PRJ (ma trận sổ 06: PM "Xem tạo sửa trình" phạm vi được giao, xuất theo quyền riêng; MAN "Xem; tạo đề nghị" đơn vị được giao;
/// APP xem phục vụ duyệt; LEAD báo cáo; AUD chỉ xem; ADMIN không). Phạm vi dự án – chốt 2026-11-12: Company mọi dự án; Assigned_Record = Project_ID;
/// Self = dự án mình chủ trì hoặc phụ trách ít nhất một công việc; Department = dự án có chủ trì thuộc đơn vị (phân công chính hôm nay).
/// </summary>
public static class ProjectPermissions
{
    [PermissionInfo("Xem dự án", "Xem dự án, công việc, mốc, đường cơ sở và rủi ro liên quan trong phạm vi.")]
    public const string ProjectRead = "PRJ.Project.Read";

    /// <summary>Lập và sửa đề xuất (MAN "tạo đề nghị", PM).</summary>
    [PermissionInfo("Lập dự án", "Tạo, sửa, hủy dự án và đường cơ sở.")]
    public const string ProjectCreate = "PRJ.Project.Create";

    /// <summary>Lập kế hoạch công việc, phụ thuộc, bản thay đổi kế hoạch (PM).</summary>
    [PermissionInfo("Điều hành dự án", "Tạo/sửa/hủy công việc, phụ thuộc và đề nghị thay đổi đường cơ sở.")]
    public const string ProjectManage = "PRJ.Project.Manage";

    /// <summary>API-PRJ-05: trình kế hoạch/thay đổi, trình nghiệm thu mốc, trình đóng dự án.</summary>
    [PermissionInfo("Trình duyệt dự án", "Trình dự án, mốc nghiệm thu, đóng dự án vào quy trình duyệt.")]
    public const string ProjectSubmit = "PRJ.Project.Submit";

    /// <summary>API-PRJ-06, FR-PRJ-008.</summary>
    [PermissionInfo("Xem báo cáo dự án", "Báo cáo tiến độ dự án.")]
    public const string ProjectReport = "PRJ.Project.Report";

    /// <summary>FR-PRJ-003: người phối hợp cập nhật tiến độ, trao đổi, vướng mắc của công việc mình phụ trách.</summary>
    [PermissionInfo("Cập nhật tiến độ công việc", "Ghi tiến độ và hoàn thành công việc được giao.")]
    public const string TaskUpdate = "PRJ.ProjectTask.Update";

    [PermissionInfo("Xem chấm công dự án", "Xem giờ công dự án trong phạm vi.")]
    public const string TimesheetRead = "PRJ.Timesheet.Read";

    /// <summary>FR-PRJ-004: nhân viên ghi thời gian của chính mình.</summary>
    [PermissionInfo("Ghi giờ công dự án", "Ghi, sửa, trình, hủy giờ công dự án của mình.")]
    public const string TimesheetRecord = "PRJ.Timesheet.Record";

    /// <summary>Duyệt/trả timesheet – chỉ người phụ trách công việc hoặc chủ dự án (chốt 2026-11-12).</summary>
    [PermissionInfo("Duyệt giờ công dự án", "Duyệt hoặc trả lại giờ công dự án.")]
    public const string TimesheetApprove = "PRJ.Timesheet.Approve";

    /// <summary>FR-PRJ-006: chi phí dự án (gồm tiền nhân công) – quyền riêng.</summary>
    [PermissionInfo("Xem chi phí dự án", "Xem chi phí nhân công và chi phí khác của dự án.")]
    public const string CostRead = "PRJ.Cost.Read";

    /// <summary>Đơn giá nhân công theo chức danh – quyền riêng, không cấp ADMIN (chốt 2026-11-12).</summary>
    [PermissionInfo("Quản lý đơn giá nhân công", "Xem, tạo, kết thúc đơn giá nhân công dùng tính chi phí dự án.")]
    public const string LaborRateManage = "PRJ.LaborRate.Manage";
}

internal sealed class ProjectPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(ProjectPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>Phạm vi dự án theo quyền (chốt 2026-11-12). Null = mọi dự án (Company).</summary>
internal sealed class ProjectAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public async Task<IReadOnlySet<Guid>?> ProjectIdsAsync(IProjectsDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        var ids = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self))
        {
            var me = currentUser.UserId;
            ids.UnionWith(await db.Projects.AsNoTracking().Where(p => p.OwnerUserId == me).Select(p => p.Id).ToListAsync(cancellationToken));
            ids.UnionWith(await db.ProjectTasks.AsNoTracking().Where(t => t.OwnerUserId == me && t.ProjectId != null)
                .Select(t => t.ProjectId!.Value).ToListAsync(cancellationToken));
        }
        var owners = await DepartmentOwnersAsync(scopes, cancellationToken);
        if (owners.Count > 0)
            ids.UnionWith(await db.Projects.AsNoTracking().Where(p => owners.Contains(p.OwnerUserId)).Select(p => p.Id).ToListAsync(cancellationToken));
        return ids;
    }

    public async Task<bool> CanAccessAsync(IProjectsDbContext db, string permissionCode, Guid projectId, CancellationToken cancellationToken) =>
        await ProjectIdsAsync(db, permissionCode, cancellationToken) is not { } ids || ids.Contains(projectId);

    /// <summary>Đề xuất mới có chủ trì <paramref name="ownerUserId"/> có nằm trong phạm vi quyền (Self: chính mình; Department: chủ trì thuộc đơn vị).</summary>
    public async Task<bool> CanOwnAsync(string permissionCode, Guid ownerUserId, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return true;
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self) && ownerUserId == currentUser.UserId) return true;
        return (await DepartmentOwnersAsync(scopes, cancellationToken)).Contains(ownerUserId);
    }

    private async Task<HashSet<Guid>> DepartmentOwnersAsync(IReadOnlyList<PermissionScope> scopes, CancellationToken cancellationToken)
    {
        var users = new HashSet<Guid>();
        var today = clock.GetLocalToday();
        foreach (var department in scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).Distinct())
            foreach (var employee in await humanResource.GetPrimaryEmployeeIdsAsync(department, today, cancellationToken))
                if (await security.FindActiveUserIdByEmployeeAsync(employee, cancellationToken) is { } user)
                    users.Add(user);
        return users;
    }

    /// <summary>
    /// FR-PRJ-003 (UAT-095): người phối hợp chỉ cập nhật công việc mình phụ trách và công việc con của nó; người có quyền quản lý dự án (theo phạm vi)
    /// cập nhật mọi công việc của dự án.
    /// </summary>
    public async Task<bool> CanCollaborateAsync(IProjectsDbContext db, ProjectTask task, CancellationToken cancellationToken)
    {
        if (task.ProjectId is { } projectId && await CanAccessAsync(db, ProjectPermissions.ProjectManage, projectId, cancellationToken)) return true;
        var me = currentUser.UserId;
        var current = task;
        var visited = new HashSet<Guid>();
        while (current is not null && visited.Add(current.Id))
        {
            if (current.OwnerUserId == me) return true;
            if (current.ParentTaskId is not { } parentId) break;
            current = await db.ProjectTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == parentId, cancellationToken);
        }
        return false;
    }
}

/// <summary>Ảnh chụp kế hoạch (JSON) trong Project_Baseline_Plan_Snapshot.</summary>
internal static class PlanJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Write(PlanSnapshotDto plan) => JsonSerializer.Serialize(plan, Options);

    public static PlanSnapshotDto Read(string json) =>
        JsonSerializer.Deserialize<PlanSnapshotDto>(json, Options) ?? new PlanSnapshotDto([], []);

    public static PlanSnapshotDto FromInput(IEnumerable<PlanMilestoneInput> milestones) =>
        new(milestones.Select(m => new PlanMilestoneDto(m.MilestoneId, m.Name.Trim(), m.DueDate)).ToList(), []);

    /// <summary>
    /// Phiên bản hồ sơ trình duyệt (BR-WF-01): mã băm nội dung đề xuất + mốc. Không gồm phần công việc chụp lúc trình (công việc vẫn được lập kế hoạch
    /// trực tiếp trong khi chờ duyệt).
    /// </summary>
    public static string VersionOf(ProjectBaseline baseline)
    {
        var plan = Read(baseline.PlanSnapshot);
        var text = string.Join("|", baseline.VersionNumber, baseline.Objective, baseline.Scope, baseline.Deliverables, baseline.StartDate, baseline.EndDate,
            baseline.BudgetAmount, baseline.CurrencyCode, baseline.ChangeReason,
            string.Join(";", plan.Milestones.Select(m => $"{m.MilestoneId}:{m.Name}:{m.DueDate:yyyy-MM-dd}")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}

/// <summary>Hồ sơ PRJ làm nguồn liên kết đa loại (SYS Workflow_Instance, DOC Document_Link): tồn tại + quyền xem dự án theo phạm vi.</summary>
internal sealed class ProjectResourceAccess(string type, Func<IProjectsDbContext, Guid, Task<Guid?>> projectOf, IProjectsDbContext db,
    IPermissionService permissions, ProjectAccess access) : IResourceAccessProvider
{
    public string ResourceType => type;

    public async Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => await projectOf(db, resourceId) is not null;

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(ProjectPermissions.ProjectRead, cancellationToken)
        && await projectOf(db, resourceId) is { } projectId
        && await access.CanAccessAsync(db, ProjectPermissions.ProjectRead, projectId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddProjectsApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, ProjectsDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<ProjectAccess>();
        services.AddScoped<IProjectModuleApi, ProjectModuleApi>();

        services.AddScoped<BaselineWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<BaselineWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<BaselineWorkflow>());
        services.AddScoped<MilestoneWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<MilestoneWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<MilestoneWorkflow>());
        services.AddScoped<ClosureWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<ClosureWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<ClosureWorkflow>());

        AddResource(services, ClosureWorkflow.Type, async (db, id) => await db.Projects.AnyAsync(p => p.Id == id) ? id : null);
        AddResource(services, BaselineWorkflow.Type, async (db, id) =>
            await db.ProjectBaselines.Where(b => b.Id == id).Select(b => (Guid?)b.ProjectId).FirstOrDefaultAsync());
        AddResource(services, MilestoneWorkflow.Type, async (db, id) =>
            await db.ProjectMilestones.Where(m => m.Id == id).Select(m => (Guid?)m.ProjectId).FirstOrDefaultAsync());
        AddResource(services, "Project_Task", async (db, id) =>
            await db.ProjectTasks.Where(t => t.Id == id).Select(t => t.ProjectId).FirstOrDefaultAsync());
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        // Tên cho cột tham chiếu của mọi tệp xuất: dự án "Mã – Tên", công việc = tên công việc.
        services.AddExportNameLookup<IProjectsDbContext>(RefKinds.Project, async (db, ids, ct) =>
            await db.Projects.AsNoTracking().Where(p => ids.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => $"{p.Code} – {p.Name}", ct));
        services.AddExportNameLookup<IProjectsDbContext>(RefKinds.ProjectTask, async (db, ids, ct) =>
            await db.ProjectTasks.AsNoTracking().Where(t => ids.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.Name, ct));

        services.AddListExport<ProjectDto>("Project", ProjectPermissions.ProjectRead, ["Search", "Status"],
            (f, page) =>
            {
                var status = f.Enum<ProjectStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListProjectsQuery(page, f.Text("Search"), status.Value));
            },
            ListExports.Col<ProjectDto>("Mã", r => r.Code),
            ListExports.Col<ProjectDto>("Tên", r => r.Name),
            ListExports.Ref<ProjectDto>("Chủ trì", r => r.OwnerUserId, RefKinds.User),
            ListExports.Col<ProjectDto>("Từ ngày", r => r.StartDate, CellKind.Date),
            ListExports.Col<ProjectDto>("Đến ngày", r => r.EndDate, CellKind.Date),
            ListExports.Col<ProjectDto>("Phiên bản", r => r.BaselineVersion, CellKind.Number),
            ListExports.Col<ProjectDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddArrayExport<TimesheetDto>("Timesheet", ProjectPermissions.TimesheetRead, ["Project_ID", "Employee_ID", "From", "To", "Status"],
            f =>
            {
                var project = f.Guid("Project_ID");
                if (project.IsFailure) return project.Error;
                var employee = f.Guid("Employee_ID");
                if (employee.IsFailure) return employee.Error;
                var from = f.Date("From");
                if (from.IsFailure) return from.Error;
                var to = f.Date("To");
                if (to.IsFailure) return to.Error;
                var status = f.Enum<TimesheetStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Array(new Timesheets.ListTimesheetsQuery(project.Value, employee.Value, from.Value, to.Value, status.Value));
            },
            ListExports.Col<TimesheetDto>("Ngày làm", r => r.WorkDate, CellKind.Date),
            ListExports.Ref<TimesheetDto>("Nhân viên", r => r.EmployeeId, RefKinds.Employee),
            ListExports.Ref<TimesheetDto>("Công việc", r => r.ProjectTaskId, RefKinds.ProjectTask),
            ListExports.Col<TimesheetDto>("Số phút", r => r.Minutes, CellKind.Number),
            ListExports.Col<TimesheetDto>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }

    private static void AddResource(IServiceCollection services, string type, Func<IProjectsDbContext, Guid, Task<Guid?>> projectOf) =>
        services.AddScoped<IResourceAccessProvider>(sp => new ProjectResourceAccess(type, projectOf, sp.GetRequiredService<IProjectsDbContext>(),
            sp.GetRequiredService<IPermissionService>(), sp.GetRequiredService<ProjectAccess>()));
}
