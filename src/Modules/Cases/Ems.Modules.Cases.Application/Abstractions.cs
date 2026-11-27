using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Cases.Application.Policies;
using Ems.Modules.Cases.Application.Processing;
using Ems.Modules.Cases.Contracts;
using Ems.Modules.Cases.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Ems.Modules.Cases.Application;

public interface ICasesDbContext : IUnitOfWork
{
    DbSet<Case> Cases { get; }
    DbSet<CaseActivity> CaseActivities { get; }
    DbSet<CaseParticipant> CaseParticipants { get; }
    DbSet<CaseLink> CaseLinks { get; }
    DbSet<CaseFeedback> CaseFeedbacks { get; }
    DbSet<SLAPolicy> SLAPolicies { get; }
    DbSet<SLAPolicyState> SLAPolicyStates { get; }
    DbSet<SLAEvent> SLAEvents { get; }
    DbSet<CaseAttachment> CaseAttachments { get; }
}

/// <summary>
/// Mã quyền CASE (ma trận sổ 06: CASE "Xem tạo sửa trình" phạm vi được giao; EMP xem, gửi yêu cầu – bản thân; MAN xem, tạo đề nghị – đơn vị; APP xem
/// phục vụ duyệt; LEAD báo cáo; AUD chỉ xem; ADMIN không). EXT: cổng đối tác (<see cref="PortalUse"/>) – chốt 2026-11-14.
/// </summary>
public static class CasePermissions
{
    [PermissionInfo("Xem hồ sơ khiếu nại", "Mở danh sách, chi tiết, tệp và lịch sử hồ sơ khiếu nại/yêu cầu trong phạm vi; cần cho mọi thao tác khác trên hồ sơ.")]
    public const string CaseRead = "CASE.Case.Read";

    /// <summary>Nhân viên tự gửi hồ sơ nội bộ, gửi bổ sung, đánh giá hài lòng hồ sơ của mình.</summary>
    [PermissionInfo("Gửi hồ sơ nội bộ", "Nhân viên tự lập hồ sơ của mình, gửi bổ sung và đánh giá hài lòng khi hồ sơ đóng.")]
    public const string CaseCreate = "CASE.Case.Create";

    /// <summary>Ghi nhận hồ sơ bên ngoài thay khách hàng (FR-CASE-001).</summary>
    [PermissionInfo("Tiếp nhận hồ sơ", "Ghi nhận hồ sơ thay khách hàng bên ngoài và tiếp nhận hồ sơ (bắt đầu tính SLA), kể cả hồ sơ gửi từ cổng khách hàng.")]
    public const string CaseReceive = "CASE.Case.Receive";

    /// <summary>Phân loại, giao chủ trì, phối hợp, trao đổi, yêu cầu bổ sung, liên kết nguồn.</summary>
    [PermissionInfo("Xử lý hồ sơ", "Phân loại, giao người chủ trì, thêm người phối hợp, trao đổi, yêu cầu bổ sung, liên kết hồ sơ nguồn.")]
    public const string CaseProcess = "CASE.Case.Process";

    /// <summary>API-CASE-05: trình kết quả xử lý qua SYS.</summary>
    [PermissionInfo("Trình kết quả xử lý", "Trình kết quả xử lý hồ sơ vào quy trình duyệt.")]
    public const string CaseSubmit = "CASE.Case.Submit";

    /// <summary>API-CASE-07/08: đóng theo kết quả đã duyệt, mở lại có lý do.</summary>
    [PermissionInfo("Đóng / mở lại hồ sơ", "Đóng hồ sơ theo kết quả đã duyệt (gửi phản hồi cho người gửi) và mở lại có lý do.")]
    public const string CaseClose = "CASE.Case.Close";

    /// <summary>FR-CASE-002: xem hồ sơ hạn chế không tham gia – quyền riêng.</summary>
    [PermissionInfo("Xem hồ sơ khiếu nại hạn chế", "Xem hồ sơ mức Hạn chế dù không tham gia xử lý.", Sensitive = true)]
    public const string CaseReadRestricted = "CASE.Case.ReadRestricted";

    /// <summary>FR-CASE-005: xem ghi chú nội bộ – quyền riêng.</summary>
    [PermissionInfo("Xem ghi chú nội bộ của hồ sơ", "Xem các trao đổi, ghi chú và tệp đánh dấu nội bộ (không bao giờ hiện cho người gửi).", Sensitive = true)]
    public const string ActivityReadInternal = "CASE.CaseActivity.ReadInternal";

    [PermissionInfo("Quản lý chính sách SLA", "Xem, tạo và sửa chính sách thời hạn phản hồi/giải quyết theo mức ưu tiên.")]
    public const string SlaPolicyManage = "CASE.SlaPolicy.Manage";
    [PermissionInfo("Trình chính sách SLA", "Trình chính sách SLA vào quy trình duyệt trước khi áp dụng.")]
    public const string SlaPolicySubmit = "CASE.SlaPolicy.Submit";

    /// <summary>API-CASE-06, FR-CASE-008.</summary>
    [PermissionInfo("Xem báo cáo khiếu nại", "Báo cáo tiếp nhận, đóng, mở lại, vi phạm SLA, nguyên nhân và mức hài lòng trong phạm vi.")]
    public const string ReportRead = "CASE.Report.Read";

    /// <summary>
    /// Vai trò EXT (chốt 2026-11-14): gửi hồ sơ, xem phần công khai, gửi bổ sung/tệp, đánh giá hài lòng hồ sơ của chính tổ chức. Phạm vi = khách hàng của
    /// người liên hệ gắn tài khoản (CRM Contact_Portal_Account), không theo phạm vi quyền.
    /// </summary>
    [PermissionInfo("Dùng cổng khách hàng – hồ sơ", "Dành cho tài khoản khách hàng/đối tác: gửi hồ sơ, xem hồ sơ của tổ chức mình, trao đổi, gửi tệp, đánh giá hài lòng.")]
    public const string PortalUse = "CASE.Portal.Use";
}

internal sealed class CasePermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(CasePermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>Danh mục cấu hình (chốt 2026-11-12): trống ở cấu hình chính thức – chủ nghiệp vụ khai báo.</summary>
public sealed class CaseOptions
{
    public const string SectionName = "Case";

    public List<string> Types { get; set; } = [];

    /// <summary>Mức ưu tiên và mã chính sách SLA tương ứng (phiên bản Active mới nhất của mã được gán khi tiếp nhận/đổi ưu tiên).</summary>
    public List<CasePriorityOption> Priorities { get; set; } = [];

    public List<string> CauseCategories { get; set; } = [];

    /// <summary>Tiền tố số hồ sơ tự sinh: {Prefix}-{yyyyMMdd}-{số thứ tự trong ngày}.</summary>
    public string NumberPrefix { get; set; } = "HS";

    /// <summary>Cổng EXT: mức ưu tiên gán cho hồ sơ khách hàng tự gửi (bên xử lý đổi khi tiếp nhận); trống = mức đầu tiên trong danh mục.</summary>
    public string? PortalDefaultPriority { get; set; }
}

public sealed class CasePriorityOption
{
    public string Code { get; set; } = "";
    public string? SlaPolicyCode { get; set; }
}

/// <summary>Người gọi đối với một hồ sơ: người gửi, chủ trì, phối hợp, người lập.</summary>
internal sealed record CaseInvolvement(bool IsRequester, bool IsOwner, bool IsCoordinator, bool IsCreator)
{
    public bool Any => IsRequester || IsOwner || IsCoordinator || IsCreator;
}

/// <summary>
/// Phạm vi hồ sơ (chốt 2026-11-12). Normal: Company; Department = đơn vị chủ trì (phân công chính của chủ trì hôm nay); Assigned_Record = Case_ID;
/// Self = mình là người gửi, người lập, chủ trì hoặc phối hợp. Restricted: chỉ người tham gia, hoặc quyền riêng CASE.Case.ReadRestricted trong phạm vi.
/// </summary>
internal sealed class CaseAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    private Guid? _employee;
    private bool _employeeLoaded;

    public Guid Me => currentUser.UserId;

    public async Task<Guid?> MyEmployeeAsync(CancellationToken cancellationToken)
    {
        if (_employeeLoaded) return _employee;
        _employee = await security.GetLinkedEmployeeIdAsync(currentUser.UserId, cancellationToken);
        _employeeLoaded = true;
        return _employee;
    }

    public async Task<CaseInvolvement> InvolvementAsync(ICasesDbContext db, Case item, CancellationToken cancellationToken)
    {
        var employee = await MyEmployeeAsync(cancellationToken);
        var me = currentUser.UserId;
        var requester = (item.EmployeeId is { } e && e == employee) || (item.CustomerId is null && item.CreatedByUserId == me);
        var coordinator = await db.CaseParticipants.AnyAsync(p => p.CaseId == item.Id && p.UserId == me && p.Status == CaseParticipantStatus.Active,
            cancellationToken);
        return new CaseInvolvement(requester, item.OwnerUserId == me, coordinator, item.CreatedByUserId == me);
    }

    /// <summary>Hồ sơ người gọi được thấy theo quyền <paramref name="permissionCode"/> (null = mọi hồ sơ Normal; Restricted xét riêng).</summary>
    public async Task<IQueryable<Case>> VisibleAsync(ICasesDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        var me = currentUser.UserId;
        var employee = await MyEmployeeAsync(cancellationToken);
        var coordinated = db.CaseParticipants.Where(p => p.UserId == me && p.Status == CaseParticipantStatus.Active).Select(p => p.CaseId);
        var involved = db.Cases.Where(c => (employee != null && c.EmployeeId == employee) || c.CreatedByUserId == me || c.OwnerUserId == me
                                           || coordinated.Contains(c.Id)).Select(c => c.Id);

        IQueryable<Case> inScope;
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) inScope = db.Cases;
        else
        {
            var assigned = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToList();
            var owners = (await DepartmentOwnersAsync(scopes, cancellationToken)).ToList();
            var self = scopes.Any(s => s.ScopeType == ScopeTypes.Self);
            inScope = db.Cases.Where(c => assigned.Contains(c.Id) || (c.OwnerUserId != null && owners.Contains(c.OwnerUserId.Value))
                                          || (self && involved.Contains(c.Id)));
        }
        if (scopes.Count == 0) inScope = db.Cases.Where(_ => false);
        var restrictedAllowed = await permissions.HasPermissionAsync(CasePermissions.CaseReadRestricted, cancellationToken);
        // FR-CASE-002: hồ sơ hạn chế không hiển thị theo phạm vi đơn vị – chỉ người tham gia hoặc quyền riêng.
        return inScope.Where(c => c.Classification == CaseClassification.Normal || involved.Contains(c.Id) || restrictedAllowed);
    }

    public async Task<Case?> FindAsync(ICasesDbContext db, string permissionCode, Guid id, bool track, CancellationToken cancellationToken)
    {
        var visible = await VisibleAsync(db, permissionCode, cancellationToken);
        return await (track ? visible : visible.AsNoTracking()).FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public Task<bool> CanReadInternalAsync(CancellationToken cancellationToken) =>
        permissions.HasPermissionAsync(CasePermissions.ActivityReadInternal, cancellationToken);

    public Task<bool> HasAsync(string permissionCode, CancellationToken cancellationToken) => permissions.HasPermissionAsync(permissionCode, cancellationToken);

    public async Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([userId], cancellationToken)).Contains(userId);

    /// <summary>Chọn người theo nhân viên (chốt 2026-11-13): tài khoản đang hoạt động của nhân viên; không có → lỗi trường.</summary>
    public async Task<Result<Guid>> ResolveEmployeeUserAsync(Guid employeeId, string field, CancellationToken cancellationToken) =>
        employeeId != Guid.Empty && await security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken) is { } userId
            ? userId
            : Error.Validation(field, "Nhân viên được chọn chưa có tài khoản đang hoạt động.");

    /// <summary>Tên "mã – tên nhân viên" của tài khoản (không cần IAM.User.Read).</summary>
    public Task<IReadOnlyDictionary<Guid, PersonName>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
        humanResource.GetUserDisplayNamesAsync(userIds.Where(id => id != Guid.Empty).Distinct().ToList(), cancellationToken);

    /// <summary>Đơn vị chủ trì = đơn vị công tác chính hôm nay của chủ trì.</summary>
    public async Task<Guid?> LeadDepartmentAsync(Guid? ownerUserId, CancellationToken cancellationToken)
    {
        if (ownerUserId is not { } owner || await security.GetLinkedEmployeeIdAsync(owner, cancellationToken) is not { } employee) return null;
        return (await humanResource.GetPrimaryPlacementAsync(employee, clock.GetLocalToday(), cancellationToken))?.DepartmentId;
    }

    public async Task<Guid?> UserOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        await security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken);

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
}

/// <summary>Ghi sự kiện SLA và tính thời hạn (NV-09, BR-CASE-01 – chốt 2026-11-12).</summary>
internal sealed class SlaService(ICasesDbContext db, IOptions<CaseOptions> options, TimeProvider clock)
{
    /// <summary>Phiên bản Active mới nhất của mã chính sách gắn với mức ưu tiên; null nếu chưa cấu hình/chưa có bản duyệt.</summary>
    public async Task<SLAPolicy?> PolicyForPriorityAsync(string priority, CancellationToken cancellationToken)
    {
        var code = options.Value.Priorities.FirstOrDefault(p => string.Equals(p.Code, priority, StringComparison.Ordinal))?.SlaPolicyCode;
        if (string.IsNullOrWhiteSpace(code)) return null;
        var active = db.SLAPolicyStates.Where(s => s.Status == SLAPolicyStateStatus.Active).Select(s => s.SLAPolicyId);
        return await db.SLAPolicies.AsNoTracking().Where(p => p.Code == code && active.Contains(p.Id)).OrderByDescending(p => p.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public void Record(Case item, SLAEventType type, string? reason, Guid? policyId = null)
    {
        if ((policyId ?? item.SLAPolicyId) is not { } policy) return; // hồ sơ không có chính sách: không tính SLA
        db.SLAEvents.Add(SLAEvent.Create(item.CompanyId, item.Id, policy, type, clock.GetUtcNow(), reason));
    }

    /// <summary>Lần trả lời công khai đầu tiên của bên xử lý = đã phản hồi.</summary>
    public async Task RecordFirstResponseAsync(Case item, CancellationToken cancellationToken)
    {
        if (item.SLAPolicyId is null) return;
        if (await db.SLAEvents.AnyAsync(e => e.CaseId == item.Id && e.Type == SLAEventType.Responded, cancellationToken)) return;
        if (db.SLAEvents.Local.Any(e => e.CaseId == item.Id && e.Type == SLAEventType.Responded)) return;
        Record(item, SLAEventType.Responded, null);
    }

    public async Task<bool> IsPausedAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var last = await db.SLAEvents.AsNoTracking().Where(e => e.CaseId == caseId
                                                                && (e.Type == SLAEventType.Paused || e.Type == SLAEventType.Resumed
                                                                    || e.Type == SLAEventType.Resolved || e.Type == SLAEventType.Reopened
                                                                    || e.Type == SLAEventType.Started))
            .OrderByDescending(e => e.OccurredAt).FirstOrDefaultAsync(cancellationToken);
        return last?.Type == SLAEventType.Paused;
    }

    public async Task<IReadOnlyDictionary<Guid, (SlaFigures Figures, IReadOnlyList<SLAEvent> Events)>> ComputeAsync(IReadOnlyCollection<Guid> caseIds,
        CancellationToken cancellationToken)
    {
        var ids = caseIds.Distinct().ToList();
        var events = await db.SLAEvents.AsNoTracking().Where(e => ids.Contains(e.CaseId)).ToListAsync(cancellationToken);
        var policyIds = events.Select(e => e.SLAPolicyId).Distinct().ToList();
        var policies = await db.SLAPolicies.AsNoTracking().Where(p => policyIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var now = clock.GetUtcNow();
        var result = new Dictionary<Guid, (SlaFigures, IReadOnlyList<SLAEvent>)>();
        foreach (var group in events.GroupBy(e => e.CaseId))
        {
            var ordered = group.OrderBy(e => e.OccurredAt).ThenBy(e => e.CreatedAt).ToList();
            if (SlaClock.Compute(ordered, policies, now) is { } figures) result[group.Key] = (figures, ordered);
        }
        return result;
    }
}

/// <summary>Hồ sơ làm nguồn liên kết đa loại (SYS Workflow_Instance, DOC Document_Link bằng chứng – FR-CASE-001).</summary>
internal sealed class CaseResourceAccess(ICasesDbContext db, IPermissionService permissions, CaseAccess access) : IResourceAccessProvider
{
    public string ResourceType => CaseWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Cases.AnyAsync(c => c.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CasePermissions.CaseRead, cancellationToken)
        && await access.FindAsync(db, CasePermissions.CaseRead, resourceId, false, cancellationToken) is not null;
}

internal sealed class SlaPolicyResourceAccess(ICasesDbContext db, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => SlaPolicyWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.SLAPolicies.AnyAsync(p => p.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CasePermissions.SlaPolicyManage, cancellationToken) && await ExistsAsync(resourceId, cancellationToken);
}

/// <summary>Cổng CASE cho RSK (SQ10: lập sự cố từ hồ sơ đang xử lý).</summary>
internal sealed class CaseModuleApi(ICasesDbContext db) : ICaseModuleApi
{
    public async Task<CaseInfo?> GetCaseAsync(Guid caseId, CancellationToken cancellationToken = default)
    {
        var item = await db.Cases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == caseId, cancellationToken);
        return item is null ? null : new CaseInfo(item.Id, item.Number, item.Status.ToString(), item.IsWorking, item.IsRestricted);
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddCasesApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, CasesDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddScoped<ICaseModuleApi, CaseModuleApi>();
        services.AddOptions<CaseOptions>();
        services.AddScoped<CaseAccess>();
        services.AddScoped<SlaService>();
        services.AddScoped<CaseWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<CaseWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<CaseWorkflow>());
        services.AddScoped<SlaPolicyWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<SlaPolicyWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<SlaPolicyWorkflow>());
        services.AddScoped<IResourceAccessProvider, CaseResourceAccess>();
        services.AddScoped<IResourceAccessProvider, SlaPolicyResourceAccess>();
        services.AddScoped<Portal.PortalNotifier>();
        services.AddScoped<IResourceAccessProvider, Portal.PortalCaseResourceAccess>();
        AddExports(services);
        return services;
    }

    /// <summary>
    /// Xuất danh sách xlsx (quyết định 2026-11-23): gọi lại chính truy vấn danh sách (cùng quyền, phạm vi, bộ lọc như màn hình). Tên bộ lọc = tham số API danh sách.
    /// </summary>
    private static void AddExports(IServiceCollection services)
    {
        services.AddListExport<CaseListItemDto>("Case", CasePermissions.CaseRead, ["Search", "Status", "Type", "Priority", "Mine", "Open_Only"],
            (f, page) =>
            {
                var status = f.Enum<CaseStatus>("Status");
                if (status.IsFailure) return status.Error;
                return ListExports.Paged(new ListCasesQuery(page, status.Value, f.Text("Type"), f.Text("Priority"), IsTrue(f.Text("Mine")), f.Text("Search"),
                    IsTrue(f.Text("Open_Only"))));
            },
            ListExports.Col<CaseListItemDto>("Số hồ sơ", r => r.Case.Number),
            ListExports.Col<CaseListItemDto>("Loại", r => r.Case.Type),
            ListExports.Col<CaseListItemDto>("Ưu tiên", r => r.Case.Priority),
            ListExports.Col<CaseListItemDto>("Khách hàng", r => r.Case.CustomerId is null ? "Nội bộ" : r.CustomerName ?? r.Case.CustomerId.ToString()),
            ListExports.Col<CaseListItemDto>("Chủ trì", r => r.OwnerName ?? r.Case.OwnerUserId?.ToString()),
            ListExports.Col<CaseListItemDto>("Bảo mật", r => r.Case.Classification switch { "Normal" => "Thường", "Restricted" => "Hạn chế", _ => r.Case.Classification }),
            ListExports.Col<CaseListItemDto>("Trạng thái", r => StatusLabels.Of(r.Case.Status)),
            ListExports.Col<CaseListItemDto>("Tạo lúc", r => r.Case.CreatedAt, CellKind.DateTime));
    }

    private static bool IsTrue(string? value) => bool.TryParse(value, out var b) && b;
}
