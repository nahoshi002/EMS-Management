using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Risks.Application.Actions;
using Ems.Modules.Risks.Application.Registers;
using Ems.Modules.Risks.Contracts;
using Ems.Modules.Risks.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Risks.Application;

public interface IRisksDbContext : IUnitOfWork
{
    DbSet<Risk> Risks { get; }
    DbSet<RiskAssessment> RiskAssessments { get; }
    DbSet<RiskReview> RiskReviews { get; }
    DbSet<RiskLink> RiskLinks { get; }
    DbSet<RiskIncident> RiskIncidents { get; }
    DbSet<Incident> Incidents { get; }
    DbSet<CorrectiveAction> CorrectiveActions { get; }
    DbSet<CorrectiveActionDetail> CorrectiveActionDetails { get; }
}

/// <summary>
/// Mã quyền RSK (ma trận sổ 06: RISK "Xem tạo sửa trình" phạm vi được giao, xuất theo quyền riêng; APP xem phục vụ duyệt; LEAD báo cáo; AUD chỉ xem;
/// ADMIN và các vai trò khác không – "Cần xác nhận chủ nghiệp vụ"). Quyền riêng chốt 2026-11-12: xác nhận phân tích, kiểm tra hiệu quả, xem sự cố hạn chế.
/// </summary>
public static class RiskPermissions
{
    [PermissionInfo("Xem rủi ro", "Xem sổ rủi ro trong phạm vi.")]
    public const string RiskRead = "RSK.Risk.Read";

    /// <summary>Lập, sửa, đánh giá, liên kết, kết luận theo dõi, đóng rủi ro.</summary>
    [PermissionInfo("Quản lý rủi ro", "Ghi nhận, đánh giá, theo dõi, liên kết, đóng rủi ro.")]
    public const string RiskManage = "RSK.Risk.Manage";

    /// <summary>API-RSK-05: trình quyết định chấp nhận/xử lý qua SYS.</summary>
    [PermissionInfo("Trình quyết định xử lý rủi ro", "Trình phương án xử lý/kết luận rủi ro vào quy trình duyệt.")]
    public const string RiskSubmit = "RSK.Risk.Submit";

    [PermissionInfo("Xem sự cố", "Xem sự cố trong phạm vi và bổ sung thông tin sự cố.")]
    public const string IncidentRead = "RSK.Incident.Read";

    /// <summary>FR-RSK-004: ghi nhận sự cố.</summary>
    [PermissionInfo("Báo cáo sự cố", "Ghi nhận (báo) sự cố mới.")]
    public const string IncidentReport = "RSK.Incident.Report";

    /// <summary>Điều tra, phân tích nguyên nhân, đóng, hủy sự cố.</summary>
    [PermissionInfo("Điều tra sự cố", "Điều tra, trình phân tích nguyên nhân, đóng, hủy sự cố.")]
    public const string IncidentManage = "RSK.Incident.Manage";

    /// <summary>FR-RSK-005: xác nhận phân tích nguyên nhân (khác người phân tích).</summary>
    [PermissionInfo("Xác nhận phân tích sự cố", "Xác nhận hoặc trả lại phân tích nguyên nhân sự cố.")]
    public const string IncidentConfirm = "RSK.Incident.Confirm";

    /// <summary>Xem sự cố lập từ hồ sơ khiếu nại hạn chế mà mình không xem được hồ sơ (FR-CASE-002).</summary>
    [PermissionInfo("Xem sự cố hạn chế", "Xem sự cố mức hạn chế dù không tham gia.", Sensitive = true)]
    public const string IncidentReadRestricted = "RSK.Incident.ReadRestricted";

    [PermissionInfo("Xem hành động khắc phục", "Xem hành động khắc phục và thực hiện hành động được giao.")]
    public const string ActionRead = "RSK.CorrectiveAction.Read";

    /// <summary>Lập/sửa hành động nháp, đổi hạn, hủy.</summary>
    [PermissionInfo("Quản lý hành động khắc phục", "Tạo, sửa, đổi hạn, hủy hành động khắc phục.")]
    public const string ActionManage = "RSK.CorrectiveAction.Manage";

    /// <summary>Trình SYS hành động của sự cố không gắn rủi ro.</summary>
    [PermissionInfo("Trình duyệt hành động khắc phục", "Trình hành động khắc phục vào quy trình duyệt.")]
    public const string ActionSubmit = "RSK.CorrectiveAction.Submit";

    /// <summary>FR-RSK-006: kiểm tra hiệu quả (khác chủ trì).</summary>
    [PermissionInfo("Đánh giá hiệu quả khắc phục", "Kiểm tra và kết luận hiệu quả hành động khắc phục.")]
    public const string ActionVerify = "RSK.CorrectiveAction.Verify";

    /// <summary>API-RSK-06.</summary>
    [PermissionInfo("Xem báo cáo rủi ro", "Báo cáo rủi ro, sự cố, hành động khắc phục.")]
    public const string ReportRead = "RSK.Report.Read";
}

internal sealed class RiskPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(RiskPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>
/// FR-RSK-002 (chốt 2026-11-12): bộ tiêu chí có phiên bản trong cấu hình Risk:Criteria – trống ở cấu hình chính thức, chủ nghiệp vụ khai báo.
/// Phiên bản đã dùng không sửa; đổi thang = thêm phiên bản mới và đặt <see cref="CurrentCriteriaVersion"/>. Mỗi đánh giá lưu mã phiên bản và mức.
/// </summary>
public sealed class RiskOptions
{
    public const string SectionName = "Risk";

    public string? CurrentCriteriaVersion { get; set; }

    public List<RiskCriteriaOption> Criteria { get; set; } = [];

    public RiskCriteriaOption? Find(string? version) =>
        version is null ? null : Criteria.FirstOrDefault(c => string.Equals(c.Version, version, StringComparison.Ordinal));
}

/// <summary>Thang khả năng 1..<see cref="LikelihoodMax"/>, ảnh hưởng 1..<see cref="ImpactMax"/>; điểm = K × A xếp vào mức đầu tiên có điểm tối đa ≥ điểm.</summary>
public sealed class RiskCriteriaOption
{
    public string Version { get; set; } = "";
    public int LikelihoodMax { get; set; }
    public int ImpactMax { get; set; }
    public List<RiskLevelOption> Levels { get; set; } = [];

    public RiskLevelOption? LevelOf(int score) => Levels.OrderBy(l => l.MaxScore).FirstOrDefault(l => score <= l.MaxScore);

    public RiskLevelOption? Level(string? code) => Levels.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.Ordinal));
}

/// <summary><see cref="Acceptable"/>: mức nằm trong ngưỡng chấp nhận (AC15 "Vượt ngưỡng chấp nhận").</summary>
public sealed class RiskLevelOption
{
    public string Code { get; set; } = "";
    public int MaxScore { get; set; }
    public bool Acceptable { get; set; }
}

/// <summary>
/// Phạm vi RSK (chốt 2026-11-12). Company: tất cả; Assigned_Record: theo mã hồ sơ; Department: chủ sở hữu rủi ro / người lập sự cố / chủ trì hành động
/// có phân công chính hôm nay tại đơn vị; Self: mình là chủ sở hữu/người lập hoặc chủ trì hành động liên quan. Sự cố lập từ hồ sơ khiếu nại hạn chế chỉ
/// hiện cho người xem được hồ sơ đó hoặc có RSK.Incident.ReadRestricted. ADMIN không có quyền RSK.
/// </summary>
internal sealed class RiskAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, ICaseModuleApi cases, IServiceProvider services, TimeProvider clock)
{
    private readonly Dictionary<Guid, bool> _hiddenCases = [];
    private readonly Dictionary<Guid, bool> _caseChecked = [];

    public Guid Me => currentUser.UserId;

    public Guid CompanyId => currentUser.CompanyId;

    public DateOnly Today => clock.GetLocalToday();

    public Task<bool> HasAsync(string permissionCode, CancellationToken cancellationToken) => permissions.HasPermissionAsync(permissionCode, cancellationToken);

    public async Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([userId], cancellationToken)).Contains(userId);

    public IResourceAccessProvider? Provider(string type) =>
        services.GetServices<IResourceAccessProvider>().FirstOrDefault(p => string.Equals(p.ResourceType, type, StringComparison.Ordinal));

    private sealed record Scope(bool Company, List<Guid> Assigned, HashSet<Guid> DepartmentUsers, bool Self, bool None);

    private async Task<Scope> ScopeAsync(string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        var assigned = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToList();
        var users = new HashSet<Guid>();
        foreach (var department in scopes.Where(s => s.ScopeType == ScopeTypes.Department && s.ScopeId is not null).Select(s => s.ScopeId!.Value).Distinct())
            foreach (var employee in await humanResource.GetPrimaryEmployeeIdsAsync(department, Today, cancellationToken))
                if (await security.FindActiveUserIdByEmployeeAsync(employee, cancellationToken) is { } user)
                    users.Add(user);
        return new Scope(scopes.Any(s => s.ScopeType == ScopeTypes.Company), assigned, users, scopes.Any(s => s.ScopeType == ScopeTypes.Self),
            scopes.Count == 0);
    }

    public async Task<IQueryable<Risk>> RisksAsync(IRisksDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scope = await ScopeAsync(permissionCode, cancellationToken);
        var (assigned, users, self) = (scope.Assigned, scope.DepartmentUsers.ToList(), scope.Self);
        if (scope.None) return db.Risks.Where(_ => false);
        if (scope.Company) return db.Risks;
        var me = Me;
        var mine = db.CorrectiveActions.Where(a => a.OwnerUserId == me && a.RiskId != null).Select(a => a.RiskId!.Value);
        return db.Risks.Where(r => assigned.Contains(r.Id) || users.Contains(r.OwnerUserId)
                                   || (self && (r.OwnerUserId == me || r.CreatedByUserId == me || mine.Contains(r.Id))));
    }

    public async Task<IQueryable<Incident>> IncidentsAsync(IRisksDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scope = await ScopeAsync(permissionCode, cancellationToken);
        var (assigned, users, self) = (scope.Assigned, scope.DepartmentUsers.ToList(), scope.Self);
        if (scope.None) return db.Incidents.Where(_ => false);
        IQueryable<Incident> query = db.Incidents;
        if (!scope.Company)
        {
            var me = Me;
            var mine = db.CorrectiveActions.Where(a => a.OwnerUserId == me && a.IncidentId != null).Select(a => a.IncidentId!.Value);
            query = db.Incidents.Where(i => assigned.Contains(i.Id)
                                            || (i.CreatedByUserId != null && users.Contains(i.CreatedByUserId.Value))
                                            || (self && (i.CreatedByUserId == me || mine.Contains(i.Id))));
        }
        var hidden = await HiddenCasesAsync(await query.Where(i => i.CaseId != null).Select(i => i.CaseId!.Value).Distinct().ToListAsync(cancellationToken),
            cancellationToken);
        return hidden.Count == 0 ? query : query.Where(i => i.CaseId == null || !hidden.Contains(i.CaseId.Value));
    }

    public async Task<IQueryable<CorrectiveAction>> ActionsAsync(IRisksDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scope = await ScopeAsync(permissionCode, cancellationToken);
        var (assigned, users, self) = (scope.Assigned, scope.DepartmentUsers.ToList(), scope.Self);
        if (scope.None) return db.CorrectiveActions.Where(_ => false);
        var me = Me;
        IQueryable<CorrectiveAction> query = scope.Company ? db.CorrectiveActions
            : db.CorrectiveActions.Where(a => assigned.Contains(a.Id) || users.Contains(a.OwnerUserId)
                                              || (self && (a.OwnerUserId == me || a.CreatedByUserId == me)));
        var caseIds = await (from a in query
                             join i in db.Incidents on a.IncidentId equals i.Id
                             where i.CaseId != null
                             select i.CaseId!.Value).Distinct().ToListAsync(cancellationToken);
        var hidden = await HiddenCasesAsync(caseIds, cancellationToken);
        if (hidden.Count == 0) return query;
        var hiddenIncidents = db.Incidents.Where(i => i.CaseId != null && hidden.Contains(i.CaseId.Value)).Select(i => i.Id);
        return query.Where(a => a.IncidentId == null || !hiddenIncidents.Contains(a.IncidentId.Value) || a.OwnerUserId == me);
    }

    public async Task<Risk?> FindRiskAsync(IRisksDbContext db, string permissionCode, Guid id, bool track, CancellationToken cancellationToken)
    {
        var visible = await RisksAsync(db, permissionCode, cancellationToken);
        return await (track ? visible : visible.AsNoTracking()).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<Incident?> FindIncidentAsync(IRisksDbContext db, string permissionCode, Guid id, bool track, CancellationToken cancellationToken)
    {
        var visible = await IncidentsAsync(db, permissionCode, cancellationToken);
        return await (track ? visible : visible.AsNoTracking()).FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
    }

    public async Task<CorrectiveAction?> FindActionAsync(IRisksDbContext db, string permissionCode, Guid id, bool track, CancellationToken cancellationToken)
    {
        var visible = await ActionsAsync(db, permissionCode, cancellationToken);
        return await (track ? visible : visible.AsNoTracking()).FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
    }

    /// <summary>Người gọi xem được hồ sơ khiếu nại (quyền CASE, kể cả hồ sơ hạn chế theo người tham gia).</summary>
    public async Task<bool> CanReadCaseAsync(Guid caseId, CancellationToken cancellationToken)
    {
        if (_caseChecked.TryGetValue(caseId, out var known)) return known;
        var provider = Provider("Case");
        var result = provider is not null && await provider.CanReadAsync(caseId, cancellationToken);
        _caseChecked[caseId] = result;
        return result;
    }

    /// <summary>Hồ sơ khiếu nại hạn chế mà người gọi không xem được (FR-CASE-002) – sự cố lập từ đó bị ẩn trừ quyền RSK riêng.</summary>
    private async Task<HashSet<Guid>> HiddenCasesAsync(IEnumerable<Guid> caseIds, CancellationToken cancellationToken)
    {
        if (await permissions.HasPermissionAsync(RiskPermissions.IncidentReadRestricted, cancellationToken)) return [];
        var result = new HashSet<Guid>();
        foreach (var caseId in caseIds.Distinct())
        {
            if (!_hiddenCases.TryGetValue(caseId, out var hidden))
            {
                var info = await cases.GetCaseAsync(caseId, cancellationToken);
                hidden = info is { IsRestricted: true } && !await CanReadCaseAsync(caseId, cancellationToken);
                _hiddenCases[caseId] = hidden;
            }
            if (hidden) result.Add(caseId);
        }
        return result;
    }
}

/// <summary>Hồ sơ RSK làm nguồn liên kết đa loại (DOC bằng chứng, SYS Workflow_Instance): tồn tại + quyền xem theo phạm vi.</summary>
internal sealed class RiskResourceAccess(string type, string permission, Func<IRisksDbContext, RiskAccess, Guid, CancellationToken, Task<bool>> canRead,
    Func<IRisksDbContext, Guid, CancellationToken, Task<bool>> exists, IRisksDbContext db, IPermissionService permissions, RiskAccess access)
    : IResourceAccessProvider
{
    public string ResourceType => type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) => exists(db, resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(permission, cancellationToken) && await canRead(db, access, resourceId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddRisksApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, RisksDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddOptions<RiskOptions>();
        services.AddScoped<RiskAccess>();
        services.AddScoped<RiskViews>();
        services.AddScoped<IRiskModuleApi, RiskModuleApi>();
        services.AddScoped<RiskReviewWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<RiskReviewWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<RiskReviewWorkflow>());
        services.AddScoped<CorrectiveActionWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<CorrectiveActionWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<CorrectiveActionWorkflow>());

        AddResource(services, RiskSources.Risk, RiskPermissions.RiskRead,
            async (db, access, id, ct) => await access.FindRiskAsync(db, RiskPermissions.RiskRead, id, false, ct) is not null,
            (db, id, ct) => db.Risks.AnyAsync(r => r.Id == id, ct));
        AddResource(services, RiskReviewWorkflow.Type, RiskPermissions.RiskRead,
            async (db, access, id, ct) => await db.RiskReviews.Where(r => r.Id == id).Select(r => (Guid?)r.RiskId).FirstOrDefaultAsync(ct) is { } riskId
                                          && await access.FindRiskAsync(db, RiskPermissions.RiskRead, riskId, false, ct) is not null,
            (db, id, ct) => db.RiskReviews.AnyAsync(r => r.Id == id, ct));
        AddResource(services, RiskSources.Incident, RiskPermissions.IncidentRead,
            async (db, access, id, ct) => await access.FindIncidentAsync(db, RiskPermissions.IncidentRead, id, false, ct) is not null,
            (db, id, ct) => db.Incidents.AnyAsync(i => i.Id == id, ct));
        AddResource(services, RiskSources.CorrectiveAction, RiskPermissions.ActionRead,
            async (db, access, id, ct) => await access.FindActionAsync(db, RiskPermissions.ActionRead, id, false, ct) is not null,
            (db, id, ct) => db.CorrectiveActions.AnyAsync(a => a.Id == id, ct));
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddListExport<RiskDto>("Risk", RiskPermissions.RiskRead, ["Search", "Status", "Owner_User_ID", "ReviewDue"],
            (f, page) =>
            {
                var status = f.Enum<RiskStatus>("Status");
                if (status.IsFailure) return status.Error;
                var owner = f.Guid("Owner_User_ID");
                if (owner.IsFailure) return owner.Error;
                var reviewDue = Flag(f, "ReviewDue");
                if (reviewDue.IsFailure) return reviewDue.Error;
                return ListExports.Paged(new ListRisksQuery(page, status.Value, owner.Value, reviewDue.Value, f.Text("Search")));
            },
            ListExports.Col<RiskDto>("Mã", r => r.Code),
            ListExports.Col<RiskDto>("Tên", r => r.Name),
            ListExports.Ref<RiskDto>("Chủ sở hữu", r => r.OwnerUserId, RefKinds.User),
            ListExports.Col<RiskDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<IncidentDto>("Incident", RiskPermissions.IncidentRead, ["Search", "Status", "Case_ID", "Equipment_ID", "Occurred_From"],
            (f, page) =>
            {
                var status = f.Enum<IncidentStatus>("Status");
                if (status.IsFailure) return status.Error;
                var caseId = f.Guid("Case_ID");
                if (caseId.IsFailure) return caseId.Error;
                var equipment = f.Guid("Equipment_ID");
                if (equipment.IsFailure) return equipment.Error;
                var from = f.Date("Occurred_From");
                if (from.IsFailure) return from.Error;
                return ListExports.Paged(new Incidents.ListIncidentsQuery(page, status.Value, caseId.Value, equipment.Value, f.Text("Search"), from.Value));
            },
            ListExports.Col<IncidentDto>("Xảy ra lúc", r => r.OccurredAt, CellKind.DateTime),
            ListExports.Col<IncidentDto>("Sự việc", r => r.Description),
            ListExports.Ref<IncidentDto>("Thiết bị", r => r.EquipmentId, RefKinds.Equipment),
            ListExports.Col<IncidentDto>("Trạng thái", r => StatusLabels.Of(r.Status)));

        services.AddListExport<CorrectiveActionSummary>("Corrective_Action", RiskPermissions.ActionRead,
            ["Search", "Status", "Risk_ID", "Incident_ID", "Mine", "Overdue"],
            (f, page) =>
            {
                var status = f.Enum<CorrectiveActionStatus>("Status");
                if (status.IsFailure) return status.Error;
                var risk = f.Guid("Risk_ID");
                if (risk.IsFailure) return risk.Error;
                var incident = f.Guid("Incident_ID");
                if (incident.IsFailure) return incident.Error;
                var mine = Flag(f, "Mine");
                if (mine.IsFailure) return mine.Error;
                var overdue = Flag(f, "Overdue");
                if (overdue.IsFailure) return overdue.Error;
                return ListExports.Paged(new ListCorrectiveActionsQuery(page, status.Value, risk.Value, incident.Value, mine.Value, overdue.Value, f.Text("Search")));
            },
            ListExports.Col<CorrectiveActionSummary>("Tên hành động", r => r.Title),
            ListExports.Ref<CorrectiveActionSummary>("Chủ sở hữu", r => r.OwnerUserId, RefKinds.User),
            ListExports.Col<CorrectiveActionSummary>("Hạn", r => r.DueDate, CellKind.Date),
            ListExports.Col<CorrectiveActionSummary>("Quá hạn", r => r.Overdue),
            ListExports.Col<CorrectiveActionSummary>("Trạng thái", r => StatusLabels.Of(r.Status)));
    }

    /// <summary>Cờ true/false của API danh sách (vắng = false, như endpoint <c>p.X == true</c>).</summary>
    private static Ems.SharedKernel.Results.Result<bool> Flag(ExportFilters f, string name) =>
        f.Text(name) is not { } s ? false
        : bool.TryParse(s, out var b) ? b
        : Ems.SharedKernel.Results.Error.Validation("EXPORT_FILTER_INVALID", $"Tham số {name} phải là true hoặc false.",
            new Dictionary<string, string[]> { [name] = ["true/false."] });

    private static void AddResource(IServiceCollection services, string type, string permission,
        Func<IRisksDbContext, RiskAccess, Guid, CancellationToken, Task<bool>> canRead, Func<IRisksDbContext, Guid, CancellationToken, Task<bool>> exists) =>
        services.AddScoped<IResourceAccessProvider>(sp => new RiskResourceAccess(type, permission, canRead, exists, sp.GetRequiredService<IRisksDbContext>(),
            sp.GetRequiredService<IPermissionService>(), sp.GetRequiredService<RiskAccess>()));
}
