namespace Ems.BuildingBlocks.Application.Security;

/// <summary>Người gọi hiện tại. Chưa xác thực thì <see cref="CompanyId"/> = Guid.Empty và mọi truy vấn theo công ty trả rỗng.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    Guid CompanyId { get; }
    string? LoginName { get; }

    /// <summary>Tác vụ nền (Worker: Outbox, việc định kỳ) chạy thay người dùng – không phải người dùng nội bộ thao tác trực tiếp (LN-C17 bỏ qua).</summary>
    bool IsBackground => false;
}

/// <summary>Phạm vi của một quyền đã cấp: User_Role_Scope_Type và User_Role_Scope_ID (FR-IAM-004).</summary>
public sealed record PermissionScope(string ScopeType, Guid? ScopeId);

/// <summary>Giá trị User_Role_Scope_Type – FR-IAM-004: công ty, đơn vị, bản thân hoặc hồ sơ được giao.</summary>
public static class ScopeTypes
{
    public const string Company = "Company";
    public const string Department = "Department";
    public const string Self = "Self";
    public const string AssignedRecord = "Assigned_Record";
}

/// <summary>
/// Kiểm tra quyền hành động (BR-IAM-01: mặc định từ chối khi chưa cấp).
/// Phân hệ IAM cung cấp bản cài đặt.
/// </summary>
public interface IPermissionService
{
    Task<bool> HasPermissionAsync(string permissionCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionScope>> GetScopesAsync(string permissionCode, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> GetGrantedCodesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Kiểm tra một loại tài nguyên cho liên kết đa loại <c>*_Source_Type/_Source_ID</c>, <c>*_Resource_Type/_Resource_ID</c>
/// (AGENTS.md quy tắc 11): tồn tại trong công ty và người gọi có được xem không. Mỗi phân hệ đăng ký bản cài đặt cho
/// loại tài nguyên của mình (vd HR → "Employee"); phân hệ dùng liên kết (DOC, SYS…) không phải tham chiếu phân hệ nguồn.
/// Loại chưa có bản cài đặt nào được coi là không hợp lệ (BR-IAM-01: mặc định từ chối).
/// </summary>
public interface IResourceAccessProvider
{
    /// <summary>Tên loại tài nguyên = tên thực thể trong sổ 06 (vd "Employee").</summary>
    string ResourceType { get; }

    Task<bool> ExistsAsync(Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Người gọi được xem tài nguyên theo quyền và phạm vi của phân hệ sở hữu.</summary>
    Task<bool> CanReadAsync(Guid resourceId, CancellationToken cancellationToken = default);
}

/// <summary>Ghi nhật ký khi từ chối truy cập (AC12 "Từ chối và ghi nhật ký").</summary>
public interface IAccessDeniedRecorder
{
    Task RecordAsync(string resource, string permissionCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// LN-C17: hồ sơ có thật nhưng ngoài phạm vi quyền (API vẫn trả 404 như không tồn tại) → ghi "Access_Denied" kèm mã hồ sơ. Mặc định ghi như
    /// <see cref="RecordAsync"/>.
    /// </summary>
    Task RecordOutOfScopeAsync(string resource, Guid resourceId, string permissionCode, CancellationToken cancellationToken = default) =>
        RecordAsync(resource, permissionCode, cancellationToken);
}

/// <summary>
/// LN-C17 (chốt 2026-12-12, AC12 "Từ chối và ghi nhật ký"): lớp kiểm phạm vi của phân hệ báo hồ sơ có thật nhưng ngoài phạm vi; bộ kiểm quyền của pipeline
/// ghi một dòng "Access_Denied" cho cả yêu cầu khi use case trả 404 (phản hồi giữ 404 – không lộ hồ sơ tồn tại). Một yêu cầu (scope) ghi tối đa một lần.
/// </summary>
public interface IScopeDenials
{
    /// <summary>Ghi nhận hồ sơ <paramref name="resourceId"/> loại <paramref name="resourceType"/> (tên thực thể sổ 06) có thật nhưng ngoài phạm vi.</summary>
    void OutOfScope(string resourceType, Guid resourceId);

    /// <summary>Lấy lượt chưa ghi nhật ký (đầu tiên) và đánh dấu đã ghi; null nếu không có hoặc yêu cầu này đã ghi.</summary>
    (string ResourceType, Guid ResourceId)? TakeUnrecorded();

    /// <summary>
    /// Đánh dấu yêu cầu này đã ghi một lượt "ngoài phạm vi" (đường kiểm chung của pipeline – không có phân hệ nào báo); false nếu đã ghi trước đó
    /// (vd yêu cầu lồng nhau hoặc phân hệ đã báo) → không ghi thêm.
    /// </summary>
    bool TryMarkRecorded();

    /// <summary>Yêu cầu này đã ghi một lượt "ngoài phạm vi" – bỏ qua kiểm chung (không truy vấn thêm).</summary>
    bool Recorded { get; }
}

public sealed class ScopeDenials : IScopeDenials
{
    private (string ResourceType, Guid ResourceId)? _first;
    private bool _recorded;

    public void OutOfScope(string resourceType, Guid resourceId) => _first ??= (resourceType, resourceId);

    public (string ResourceType, Guid ResourceId)? TakeUnrecorded()
    {
        if (_recorded || _first is null) return null;
        _recorded = true;
        return _first;
    }

    public bool Recorded => _recorded;

    public bool TryMarkRecorded()
    {
        if (_recorded) return false;
        _recorded = true;
        return true;
    }
}

/// <summary>Mã tương quan của yêu cầu, ghi vào log và Audit_Log_Correlation_ID (NFR-OPS-002).</summary>
public interface ICorrelationContext
{
    string CorrelationId { get; }
}

/// <summary>Yêu cầu cần quyền hành động. Gắn nhiều lần = cần đủ tất cả.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute(string permissionCode) : Attribute
{
    public string PermissionCode { get; } = permissionCode;
}

/// <summary>Yêu cầu chỉ cần đăng nhập (vd xem hồ sơ của chính mình). Không gắn gì thì bị từ chối.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class AllowAuthenticatedAttribute : Attribute;
