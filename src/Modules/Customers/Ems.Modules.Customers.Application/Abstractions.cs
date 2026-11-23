using Ems.BuildingBlocks.Application;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Application.Workflow;
using Ems.Modules.Communication.Contracts;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Customers.Application;

/// <summary>Dòng Audit_Log đọc lại (vd lý do kết thúc cơ hội – FR-CRM-004, chốt 2026-11-12).</summary>
public sealed record AuditTrailEntry(Guid ResourceId, string Action, string? Details, DateTimeOffset OccurredAt);

public interface ICustomersDbContext : IUnitOfWork
{
    DbSet<Customer> Customers { get; }
    DbSet<Contact> Contacts { get; }
    DbSet<Opportunity> Opportunities { get; }
    DbSet<Interaction> Interactions { get; }
    DbSet<CustomerCareTask> CustomerCareTasks { get; }
    DbSet<ContactPortalAccount> ContactPortalAccounts { get; }
    DbSet<ContactConsent> ContactConsents { get; }
    DbSet<ContactDetail> ContactDetails { get; }
    DbSet<CustomerSegmentRule> CustomerSegmentRules { get; }
    DbSet<CareProgram> CarePrograms { get; }
    DbSet<CareProgramRun> CareProgramRuns { get; }
    DbSet<SurveyInvitation> SurveyInvitations { get; }

    /// <summary>Đọc Audit_Log của công ty hiện hành theo loại tài nguyên, thao tác, danh sách mã.</summary>
    Task<IReadOnlyList<AuditTrailEntry>> ReadAuditAsync(string resourceType, string action, IReadOnlyCollection<Guid> resourceIds,
        CancellationToken cancellationToken);
}

/// <summary>
/// Mã quyền CRM (ma trận sổ 06: CRM "Xem tạo sửa trình" phạm vi được giao, xuất theo quyền riêng; APP xem phục vụ duyệt; LEAD báo cáo; AUD chỉ xem;
/// ADMIN và các vai trò khác không). EXT: cổng đối tác qua Contact_Portal_Account – chốt 2026-11-14.
/// </summary>
public static class CustomerPermissions
{
    [PermissionInfo("Xem khách hàng", "Mở danh sách, chi tiết khách hàng, người liên hệ, cơ hội, tương tác, lịch chăm sóc, tin nhắn và chương trình chăm sóc trong phạm vi.")]
    public const string CustomerRead = "CRM.Customer.Read";
    [PermissionInfo("Tạo khách hàng", "Tạo hồ sơ khách hàng nháp trên đối tác có sẵn hoặc đối tác mới (có kiểm tra trùng).")]
    public const string CustomerCreate = "CRM.Customer.Create";
    [PermissionInfo("Sửa khách hàng", "Đổi người phụ trách, nhóm khách hàng, ngừng/kích hoạt lại hồ sơ khách hàng.")]
    public const string CustomerUpdate = "CRM.Customer.Update";

    /// <summary>API-CRM-05: trình hồ sơ khách hàng qua SYS.</summary>
    [PermissionInfo("Trình duyệt khách hàng", "Trình hồ sơ khách hàng nháp vào quy trình duyệt.")]
    public const string CustomerSubmit = "CRM.Customer.Submit";

    /// <summary>FR-CRM-001: hợp nhất hồ sơ trùng – quyền riêng.</summary>
    [PermissionInfo("Hợp nhất khách hàng trùng", "Gộp hai hồ sơ khách hàng trùng: chuyển cơ hội, tương tác, lịch chăm sóc, người liên hệ sang hồ sơ giữ lại.")]
    public const string CustomerMerge = "CRM.Customer.Merge";

    [PermissionInfo("Quản lý người liên hệ", "Thêm, sửa, ngừng người liên hệ; ghi ngày sinh, Zalo và việc đồng ý nhận tin theo kênh.")]
    public const string ContactManage = "CRM.Contact.Manage";
    [PermissionInfo("Quản lý cơ hội", "Tạo, sửa, đổi giai đoạn và kết thúc cơ hội bán hàng.")]
    public const string OpportunityManage = "CRM.Opportunity.Manage";
    [PermissionInfo("Ghi tương tác", "Ghi cuộc gọi, gặp mặt, email, khảo sát với khách hàng và hoàn thành việc chăm sóc.")]
    public const string InteractionRecord = "CRM.Interaction.Record";
    [PermissionInfo("Quản lý lịch chăm sóc", "Tạo, sửa, đổi hạn, hủy việc chăm sóc khách hàng.")]
    public const string CareTaskManage = "CRM.CareTask.Manage";

    /// <summary>API-CRM-06, FR-CRM-008.</summary>
    [PermissionInfo("Xem báo cáo khách hàng", "Báo cáo khách hàng mới, duy trì, cơ hội, chất lượng chăm sóc và kết quả khảo sát hài lòng.")]
    public const string ReportRead = "CRM.Report.Read";

    /// <summary>Cổng EXT: cấp/thu hồi tài khoản cổng cho người liên hệ của khách hàng trong phạm vi (chốt 2026-11-14).</summary>
    [PermissionInfo("Cấp tài khoản cổng khách hàng", "Gắn hoặc thu hồi tài khoản cổng cho người liên hệ của khách hàng.")]
    public const string PortalAccountManage = "CRM.PortalAccount.Manage";

    /// <summary>Vai trò EXT: xem thông tin tổ chức của chính mình trên cổng (phạm vi = liên kết người liên hệ, không theo phạm vi quyền).</summary>
    [PermissionInfo("Dùng cổng khách hàng – thông tin tổ chức", "Dành cho tài khoản khách hàng/đối tác: xem thông tin tổ chức và người liên hệ của mình.")]
    public const string PortalRead = "CRM.Portal.Read";

    /// <summary>Gửi tin chăm sóc SMS / Zalo OA tới người liên hệ đã đồng ý (chốt 2026-11-14).</summary>
    [PermissionInfo("Gửi tin chăm sóc SMS/Zalo", "Gửi tin cho người liên hệ của khách hàng (chỉ người đã đồng ý kênh).")]
    public const string MessageSend = "CRM.Message.Send";

    /// <summary>Nhóm khách hàng động, chương trình chăm sóc tự động (soạn, tạm dừng).</summary>
    [PermissionInfo("Quản lý chương trình chăm sóc", "Tạo, sửa nhóm khách hàng động và chương trình chăm sóc tự động; tạm dừng/chạy lại.")]
    public const string CareProgramManage = "CRM.CareProgram.Manage";

    /// <summary>Trình duyệt nội dung chương trình chăm sóc qua SYS.</summary>
    [PermissionInfo("Trình duyệt chương trình chăm sóc", "Trình nội dung chương trình chăm sóc vào quy trình duyệt trước khi chạy.")]
    public const string CareProgramSubmit = "CRM.CareProgram.Submit";
}

internal sealed class CustomerPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        typeof(CustomerPermissions).GetFields().Select(f => PermissionDefinition.FromCode((string)f.GetValue(null)!));
}

/// <summary>FR-CRM-004 (chốt 2026-11-12): danh mục giai đoạn cơ hội theo cấu hình; không gán xác suất mặc định.</summary>
public sealed class CrmOptions
{
    public const string SectionName = "Crm";

    public List<string> OpportunityStages { get; set; } = [];
}

/// <summary>
/// Phạm vi khách hàng theo quyền (chốt 2026-11-12). Null = mọi khách hàng (Company); Assigned_Record = Customer_ID; Self = mình phụ trách hoặc có việc
/// chăm sóc giao cho mình; Department = người phụ trách có phân công chính hôm nay tại đơn vị.
/// </summary>
internal sealed class CustomerAccess(IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource, TimeProvider clock)
{
    public async Task<IReadOnlySet<Guid>?> CustomerIdsAsync(ICustomersDbContext db, string permissionCode, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return null;
        var ids = scopes.Where(s => s.ScopeType == ScopeTypes.AssignedRecord && s.ScopeId is not null).Select(s => s.ScopeId!.Value).ToHashSet();
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self))
        {
            var me = currentUser.UserId;
            ids.UnionWith(await db.Customers.AsNoTracking().Where(c => c.OwnerUserId == me).Select(c => c.Id).ToListAsync(cancellationToken));
            ids.UnionWith(await db.CustomerCareTasks.AsNoTracking().Where(t => t.OwnerUserId == me).Select(t => t.CustomerId).ToListAsync(cancellationToken));
        }
        var owners = await DepartmentOwnersAsync(scopes, cancellationToken);
        if (owners.Count > 0)
            ids.UnionWith(await db.Customers.AsNoTracking().Where(c => owners.Contains(c.OwnerUserId)).Select(c => c.Id).ToListAsync(cancellationToken));
        return ids;
    }

    public async Task<bool> CanAccessAsync(ICustomersDbContext db, string permissionCode, Guid customerId, CancellationToken cancellationToken) =>
        await CustomerIdsAsync(db, permissionCode, cancellationToken) is not { } ids || ids.Contains(customerId);

    /// <summary>Hồ sơ mới/đổi người phụ trách có nằm trong phạm vi quyền (Self: chính mình; Department: người phụ trách thuộc đơn vị).</summary>
    public async Task<bool> CanOwnAsync(string permissionCode, Guid ownerUserId, CancellationToken cancellationToken)
    {
        var scopes = await permissions.GetScopesAsync(permissionCode, cancellationToken);
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Company)) return true;
        if (scopes.Any(s => s.ScopeType == ScopeTypes.Self) && ownerUserId == currentUser.UserId) return true;
        return (await DepartmentOwnersAsync(scopes, cancellationToken)).Contains(ownerUserId);
    }

    /// <summary>FR-CRM-005: người xem có quyền xem công nợ FIN (phạm vi toàn công ty, như báo cáo công nợ FIN).</summary>
    public async Task<bool> CanSeeFinanceAsync(CancellationToken cancellationToken) =>
        (await permissions.GetScopesAsync(Ems.Modules.Finance.Contracts.FinancePermissionCodes.DebtRead, cancellationToken))
        .Any(s => s.ScopeType == ScopeTypes.Company);

    public async Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([userId], cancellationToken)).Contains(userId);

    /// <summary>Người phụ trách chọn theo nhân viên (chốt 2026-11-13): tài khoản đang hoạt động của nhân viên; không có → lỗi trường.</summary>
    public async Task<Result<Guid>> OwnerOfEmployeeAsync(Guid employeeId, string field, CancellationToken cancellationToken) =>
        employeeId != Guid.Empty && await security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken) is { } userId
            ? userId
            : Error.Validation(field, "Nhân viên được chọn chưa có tài khoản đang hoạt động.");

    /// <summary>Tên "mã – tên nhân viên" của tài khoản (không cần IAM.User.Read).</summary>
    public Task<IReadOnlyDictionary<Guid, PersonName>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
        humanResource.GetUserDisplayNamesAsync(userIds.Where(id => id != Guid.Empty).Distinct().ToList(), cancellationToken);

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

/// <summary>Hồ sơ khách hàng làm nguồn liên kết đa loại (SYS Workflow_Instance, DOC Document_Link hợp đồng – FR-CRM-005).</summary>
internal sealed class CustomerResourceAccess(ICustomersDbContext db, IPermissionService permissions, CustomerAccess access) : IResourceAccessProvider
{
    public string ResourceType => CustomerWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.Customers.AnyAsync(c => c.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(CustomerPermissions.CustomerRead, cancellationToken)
        && await ExistsAsync(resourceId, cancellationToken)
        && await access.CanAccessAsync(db, CustomerPermissions.CustomerRead, resourceId, cancellationToken);
}

public static class DependencyInjection
{
    public static IServiceCollection AddCustomersApplication(this IServiceCollection services)
    {
        services.AddScoped<Ems.BuildingBlocks.Application.Dashboard.IDashboardContributor, CustomersDashboard>();
        services.AddModuleApplication(typeof(DependencyInjection).Assembly);
        services.AddOptions<CrmOptions>();
        services.AddScoped<CustomerAccess>();
        services.AddScoped<Care.CareMessaging>();
        services.AddScoped<Care.SegmentEvaluator>();
        services.AddScoped<Care.CareProgramEngine>();
        services.AddScoped<Care.SurveyLinks>();
        services.AddScoped<Care.SurveyResponder>();
        services.AddScoped<Care.CareProgramWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<Care.CareProgramWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<Care.CareProgramWorkflow>());
        services.AddScoped<IResourceAccessProvider, Care.CareProgramResourceAccess>();
        services.AddScoped<ICustomerModuleApi, CustomerModuleApi>();
        services.AddScoped<IContactEmailListener, ContactEmailListener>();
        services.AddScoped<IZaloUserInfoListener, Care.ZaloUserInfoListener>();
        services.AddScoped<CustomerWorkflow>();
        services.AddScoped<IWorkflowResourceProvider>(sp => sp.GetRequiredService<CustomerWorkflow>());
        services.AddScoped<IWorkflowOutcomeHandler>(sp => sp.GetRequiredService<CustomerWorkflow>());
        services.AddScoped<IResourceAccessProvider, CustomerResourceAccess>();
        return services;
    }
}
