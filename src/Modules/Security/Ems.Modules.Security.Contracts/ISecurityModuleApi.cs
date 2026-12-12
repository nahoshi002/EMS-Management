namespace Ems.Modules.Security.Contracts;

public enum SessionValidationResult
{
    Valid,
    UserNotFound,
    UserLocked,
    SessionRevoked,
}

/// <summary>Cổng công khai của IAM cho host và phân hệ khác.</summary>
public interface ISecurityModuleApi
{
    /// <summary>
    /// AC12 "Phiên còn hợp lệ": tài khoản tồn tại, đang hoạt động và chưa bị thu hồi phiên sau thời điểm phát hành token
    /// (FR-IAM-007, NFR-SEC-002). Kiểm tra mỗi yêu cầu nên thu hồi có hiệu lực ngay.
    /// </summary>
    Task<SessionValidationResult> ValidateSessionAsync(Guid userId, Guid companyId, DateTimeOffset issuedAt,
        CancellationToken cancellationToken = default);

    /// <summary>Hồ sơ nhân viên gắn với tài khoản (dùng cho phạm vi "Self", FR-IAM-004). Trong công ty của phiên.</summary>
    Task<Guid?> GetLinkedEmployeeIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Tìm tài khoản đang hoạt động theo tên đăng nhập (dùng khi cấp token, chưa có phiên).</summary>
    Task<Guid?> FindActiveUserIdAsync(Guid companyId, string loginName, CancellationToken cancellationToken = default);

    // ---- Dùng cho SYS xác định người duyệt (NV-02) – trong công ty của phiên ----

    /// <summary>Những tài khoản trong danh sách đang hoạt động.</summary>
    Task<IReadOnlyList<Guid>> GetActiveUserIdsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Tài khoản đang hoạt động có vai trò <paramref name="roleCode"/> (vai trò hoạt động, User_Role hiệu lực tại <paramref name="at"/>).</summary>
    Task<IReadOnlyList<Guid>> GetActiveUserIdsInRoleAsync(string roleCode, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task<bool> RoleExistsAsync(string roleCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// C2 (chốt 2026-12-12): tài khoản đang hoạt động có quyền hiệu lực <paramref name="permissionCode"/> (BR-IAM-01, cùng cách giải như kiểm tra quyền)
    /// với phạm vi phủ đơn vị <paramref name="departmentId"/>: toàn công ty hoặc đúng đơn vị đó. <paramref name="departmentId"/> null → chỉ phạm vi toàn công
    /// ty. Thứ tự ổn định theo mã tài khoản.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetActiveUserIdsWithPermissionAsync(string permissionCode, Guid? departmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tên đăng nhập và nhân viên gắn của các tài khoản (trong công ty của phiên) – để phân hệ khác hiển thị người phụ trách mà không cần
    /// IAM.User.Read (chốt 2026-11-13: ô chọn người dùng nhân viên).
    /// </summary>
    Task<IReadOnlyList<UserSummary>> GetUserSummariesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tài khoản nội bộ đang hoạt động (Employee/Service, không gồm tài khoản cổng khách hàng Partner) có tên đăng nhập chứa
    /// <paramref name="search"/> hoặc gắn một trong <paramref name="employeeIds"/> – cho ô chọn người phụ trách khi không có IAM.User.Read.
    /// </summary>
    Task<IReadOnlyList<UserSummary>> SearchActiveInternalUsersAsync(string search, IReadOnlyCollection<Guid> employeeIds, int take,
        CancellationToken cancellationToken = default);

    /// <summary>Tài khoản đang hoạt động gắn với nhân viên (FR-IAM-001: tối đa một).</summary>
    Task<Guid?> FindActiveUserIdByEmployeeAsync(Guid employeeId, CancellationToken cancellationToken = default);

    /// <summary>Như <see cref="FindActiveUserIdByEmployeeAsync"/> cho nhiều nhân viên trong một truy vấn (nhân viên không có tài khoản hoạt động thì vắng mặt).</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> GetActiveUserIdsByEmployeesAsync(IReadOnlyCollection<Guid> employeeIds, CancellationToken cancellationToken = default);

    /// <summary>Ngôn ngữ giao diện của nhiều tài khoản (2026-11-29) – tài khoản chưa chọn vắng mặt (= tiếng Việt). Dùng khi tạo thông báo/push/email.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetUserLanguagesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// SQ02, AC01 (chốt 2026-11-12): thu hồi truy cập của nhân viên nghỉ việc theo quyết định đã duyệt – khóa mọi tài khoản đang hoạt động gắn
    /// nhân viên và thu hồi phiên. Không xóa tài khoản/hồ sơ. Trả số tài khoản đã khóa (0 nếu đã khóa từ trước – idempotent).
    /// </summary>
    Task<int> LockEmployeeAccountsAsync(Guid employeeId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// FR-IAM-006: ủy quyền trực tiếp đang hiệu lực từ <paramref name="fromUserId"/> sang <paramref name="toUserId"/> cho loại hồ sơ
    /// tại thời điểm <paramref name="at"/>; null nếu không có. Không xét ủy quyền nối tiếp.
    /// </summary>
    Task<Guid?> FindEffectiveDelegationAsync(Guid fromUserId, Guid toUserId, string resourceType, DateTimeOffset at,
        CancellationToken cancellationToken = default);

    /// <summary>Các ủy quyền đang hiệu lực mà <paramref name="toUserId"/> được nhận (hàng đợi việc duyệt thay).</summary>
    Task<IReadOnlyList<DelegationGrant>> GetEffectiveDelegationsToAsync(Guid toUserId, DateTimeOffset at,
        CancellationToken cancellationToken = default);

    /// <summary>Vai trò đang hiệu lực của tài khoản (công cụ vượt quyền: chặn sửa vai trò mình đang giữ – chốt 2026-11-28).</summary>
    Task<IReadOnlySet<Guid>> GetActiveRoleIdsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Công cụ vượt quyền mức 3 (SYS kiểm quyền SYS.Override.Edit và chặn tự thao tác trên chính mình): mở khóa tài khoản như lệnh mở khóa thường
    /// (về đầu thang khóa mật khẩu, vẫn giữ FR-IAM-001 một tài khoản hoạt động mỗi nhân viên), ghi nhật ký Admin_Override.Edit kèm lý do.
    /// </summary>
    Task<Ems.SharedKernel.Results.Result> OverrideUnlockUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Công cụ vượt quyền mức 3: cấp vai trò khẩn cấp phạm vi toàn công ty từ bây giờ tới <paramref name="effectiveTo"/> (bắt buộc), kèm lý do.
    /// </summary>
    Task<Ems.SharedKernel.Results.Result<Guid>> OverrideGrantRoleAsync(Guid userId, Guid roleId, DateTimeOffset effectiveTo, string reason,
        CancellationToken cancellationToken = default);
}

public sealed record DelegationGrant(Guid DelegationId, Guid FromUserId, string ScopeType);

/// <summary>
/// Tài khoản: tên đăng nhập, nhân viên gắn (nếu có), còn hoạt động hay không; <paramref name="Type"/> = Employee, Partner (tài khoản cổng EXT) hoặc Service.
/// </summary>
public sealed record UserSummary(Guid UserId, string LoginName, Guid? EmployeeId, bool Active, string Type);
