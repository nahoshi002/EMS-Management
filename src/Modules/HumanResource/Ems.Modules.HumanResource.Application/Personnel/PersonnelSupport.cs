using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Documents.Contracts;
using Ems.Modules.HumanResource.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.HumanResource.Application.Personnel;

/// <summary>
/// Danh mục HR GĐ 3 (chốt 2026-11-12) – cấu hình "HumanResource"; trống ở cấu hình chính thức, chủ nghiệp vụ khai báo.
/// </summary>
public sealed class PersonnelOptions
{
    public const string SectionName = "HumanResource";

    /// <summary>FR-HR-003: loại hợp đồng.</summary>
    public List<string> ContractTypes { get; set; } = [];

    /// <summary>FR-HR-002/006, SQ02: loại quyết định; Restricted = khen thưởng/kỷ luật; Termination = nghỉ việc.</summary>
    public List<DecisionTypeOption> DecisionTypes { get; set; } = [];

    /// <summary>FR-HR-002 (chốt 2026-11-13): mẫu việc tiếp nhận/thử việc, tạo khi mở đợt thử việc.</summary>
    public List<OnboardingTaskOption> OnboardingTasks { get; set; } = [];

    /// <summary>FR-HR-007: mẫu checklist bàn giao khi quyết định nghỉ việc được duyệt.</summary>
    public List<OffboardingTaskOption> OffboardingTasks { get; set; } = [];

    /// <summary>Chu kỳ tác vụ Worker áp quyết định nghỉ việc/hết hạn hợp đồng theo ngày hiệu lực.</summary>
    public int LifecycleIntervalMinutes { get; set; } = 30;

    public DecisionTypeOption? Decision(string? code) => DecisionTypes.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.Ordinal));
}

public sealed class DecisionTypeOption
{
    public string Code { get; set; } = "";
    public bool Restricted { get; set; }
    public bool Termination { get; set; }

    /// <summary>FR-HR-002, UAT-017: quyết định chuyển chính thức – căn cứ kết luận thử việc đạt.</summary>
    public bool Confirmation { get; set; }
}

/// <summary>Việc tiếp nhận: loại, vai trò phụ trách mặc định (không có → người hướng dẫn), hạn = ngày bắt đầu thử việc + số ngày.</summary>
public sealed class OnboardingTaskOption
{
    public string Type { get; set; } = "";
    public string? OwnerRoleCode { get; set; }
    public int DueDaysAfterStart { get; set; }
}

/// <summary>FR-HR-002 (chốt 2026-11-13): nhắc người hướng dẫn + vai trò nhân sự trước ngày dự kiến kết thúc thử việc; chống gửi trùng theo mốc.</summary>
public sealed class ProbationReminderOptions
{
    public const string SectionName = "HumanResource:ProbationReminders";

    private static readonly int[] DefaultDays = [15, 7, 1];

    public bool Enabled { get; set; } = true;

    public List<int> DaysBefore { get; set; } = [];

    public string RecipientRoleCode { get; set; } = "HR";

    public int IntervalMinutes { get; set; } = 60;

    public IReadOnlyList<int> EffectiveDays => (DaysBefore.Count > 0 ? DaysBefore : [.. DefaultDays]).Where(d => d >= 0).Distinct().Order().ToList();
}

/// <summary>Việc bàn giao: loại, vai trò phụ trách mặc định (người đầu tiên đang hoạt động trong vai trò), hạn = ngày hiệu lực nghỉ + số ngày.</summary>
public sealed class OffboardingTaskOption
{
    public string Type { get; set; } = "";
    public string? OwnerRoleCode { get; set; }
    public int DueDaysAfterEffective { get; set; }
}

/// <summary>Hồ sơ HR GĐ 3/CER làm nguồn liên kết đa loại (quy tắc 11): tồn tại + quyền xem nhân viên của hồ sơ theo mã quyền của loại.</summary>
internal sealed class PersonnelResourceAccess(string type, string permission, Func<IHumanResourceDbContext, Guid, CancellationToken, Task<Guid?>> employeeOf,
    IHumanResourceDbContext db, PersonnelAccess access) : IResourceAccessProvider
{
    public string ResourceType => type;

    public async Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await employeeOf(db, resourceId, cancellationToken) is not null;

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await employeeOf(db, resourceId, cancellationToken) is { } employeeId && await access.CanSeeEmployeeAsync(permission, employeeId, cancellationToken);
}

/// <summary>Quyết định làm nguồn liên kết: theo đúng phạm vi đọc quyết định, kể cả quy tắc hồ sơ hạn chế (FR-HR-006).</summary>
internal sealed class DecisionResourceAccess(IHumanResourceDbContext db, DecisionReader reader, IPermissionService permissions) : IResourceAccessProvider
{
    public string ResourceType => DecisionWorkflow.Type;

    public Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        db.EmployeeDecisions.AnyAsync(d => d.Id == resourceId, cancellationToken);

    public async Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default) =>
        await permissions.HasPermissionAsync(HumanResourcePermissions.Decision.Read, cancellationToken)
        && await (await reader.VisibleAsync(HumanResourcePermissions.Decision.Read, cancellationToken)).AnyAsync(d => d.Id == resourceId, cancellationToken);
}

/// <summary>Phạm vi hồ sơ GĐ 3: theo nhân viên người gọi được xem với chính mã quyền của thao tác (EmployeeAccess – FR-IAM-004).</summary>
internal sealed class PersonnelAccess(EmployeeAccess employees, IPermissionService permissions, ICurrentUser currentUser, ISecurityModuleApi security,
    IDocumentsModuleApi documents, TimeProvider clock)
{
    private Guid? _myEmployee;
    private bool _loaded;

    public Guid Me => currentUser.UserId;

    public Guid CompanyId => currentUser.CompanyId;

    public DateOnly Today => clock.GetLocalToday();

    public DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Guid?> MyEmployeeAsync(CancellationToken cancellationToken)
    {
        if (_loaded) return _myEmployee;
        _myEmployee = await security.GetLinkedEmployeeIdAsync(Me, cancellationToken);
        _loaded = true;
        return _myEmployee;
    }

    public async Task<IQueryable<Guid>> EmployeeIdsAsync(string permissionCode, CancellationToken cancellationToken) =>
        (await employees.VisibleAsync(permissionCode, cancellationToken)).Select(e => e.Id);

    public async Task<bool> CanSeeEmployeeAsync(string permissionCode, Guid employeeId, CancellationToken cancellationToken) =>
        await permissions.HasPermissionAsync(permissionCode, cancellationToken)
        && await (await employees.VisibleAsync(permissionCode, cancellationToken)).AnyAsync(e => e.Id == employeeId, cancellationToken);

    public Task<bool> HasAsync(string permissionCode, CancellationToken cancellationToken) => permissions.HasPermissionAsync(permissionCode, cancellationToken);

    public async Task<bool> IsActiveUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (await security.GetActiveUserIdsAsync([userId], cancellationToken)).Contains(userId);

    public Task<Guid?> UserOfEmployeeAsync(Guid employeeId, CancellationToken cancellationToken) =>
        security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken);

    public Task<bool> DocumentExistsAsync(Guid documentId, CancellationToken cancellationToken) => documents.DocumentExistsAsync(documentId, cancellationToken);
}

/// <summary>
/// Chọn người theo NHÂN VIÊN (chốt 2026-11-13, phương án 2): người dùng nghiệp vụ HR không cần IAM.User.Read – chọn nhân viên, máy chủ lấy tài khoản
/// đang hoạt động gắn với nhân viên đó; hiển thị người phụ trách bằng "mã – tên nhân viên" (tài khoản không gắn nhân viên: tên đăng nhập).
/// </summary>
internal sealed class PeopleDirectory(IHumanResourceDbContext db, ISecurityModuleApi security)
{
    public async Task<Result<Guid>> UserOfAsync(Guid employeeId, string field, CancellationToken cancellationToken) =>
        employeeId != Guid.Empty && await security.FindActiveUserIdByEmployeeAsync(employeeId, cancellationToken) is { } userId
            ? userId
            : Error.Validation(field, "Nhân viên được chọn chưa có tài khoản đang hoạt động.");

    public async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken) =>
        (await PeopleAsync(userIds, cancellationToken)).ToDictionary(p => p.Key, p => p.Value.Name);

    /// <summary>Tài khoản nội bộ đang hoạt động khớp mã/họ tên nhân viên hoặc tên đăng nhập → tên hiển thị.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> SearchAsync(string search, int take, CancellationToken cancellationToken)
    {
        var employeeIds = await db.Employees.AsNoTracking().Where(e => e.Code.Contains(search) || e.Name.Contains(search))
            .OrderBy(e => e.Code).Select(e => e.Id).Take(take * 5).ToListAsync(cancellationToken);
        var users = await security.SearchActiveInternalUsersAsync(search, employeeIds, take, cancellationToken);
        return await NamesAsync(users.Select(u => u.UserId), cancellationToken);
    }

    /// <summary>Tên hiển thị và nhân viên gắn của từng tài khoản.</summary>
    public async Task<IReadOnlyDictionary<Guid, (string Name, Guid? EmployeeId)>> PeopleAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<Guid, (string, Guid?)>();
        var users = await security.GetUserSummariesAsync(ids, cancellationToken);
        var employeeIds = users.Where(u => u.EmployeeId != null).Select(u => u.EmployeeId!.Value).Distinct().ToList();
        var employees = await db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => $"{e.Code} – {e.Name}", cancellationToken);
        return users.ToDictionary(u => u.UserId,
            u => (u.EmployeeId is { } e && employees.TryGetValue(e, out var name) ? name : u.LoginName, u.EmployeeId));
    }
}
