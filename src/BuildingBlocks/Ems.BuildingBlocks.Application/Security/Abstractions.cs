namespace Ems.BuildingBlocks.Application.Security;

/// <summary>Người gọi hiện tại. Chưa xác thực thì <see cref="CompanyId"/> = Guid.Empty và mọi truy vấn theo công ty trả rỗng.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    Guid CompanyId { get; }
    string? LoginName { get; }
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
