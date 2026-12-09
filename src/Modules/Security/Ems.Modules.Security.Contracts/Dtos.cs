using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Security.Contracts;

public sealed record UserDto(
    Guid Id, string LoginName, string Type, string Status, Guid? EmployeeId, string? IdentitySubject,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

public sealed record RoleDto(
    Guid Id, string Code, string Name, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

public sealed record RolePermissionDto(Guid PermissionId, string PermissionCode, string ScopePolicy);

public sealed record RoleDetailDto(
    Guid Id, string Code, string Name, string Status, IReadOnlyList<RolePermissionDto> Permissions,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

/// <summary>
/// Quyền trong danh mục. <paramref name="Module"/>: mã phân hệ (HR, CRM…); <paramref name="Name"/>, <paramref name="Description"/>: tiếng Việt khai báo cạnh mã quyền
/// (chốt 2026-11-14); <paramref name="Sensitive"/>: mở dữ liệu nhạy cảm / tác động lớn; <paramref name="CompanyWideOnly"/>: chỉ có tác dụng ở phạm vi toàn công ty;
/// <paramref name="Obsolete"/>: còn trong cơ sở dữ liệu nhưng mã nguồn không còn khai báo (không nên cấp).
/// </summary>
public sealed record PermissionDto(Guid Id, string Code, string Resource, string Action, string? SensitiveField, string Module = "", string Name = "",
    string Description = "", bool Sensitive = false, bool CompanyWideOnly = false, bool Obsolete = false);

public sealed record UserRoleDto(
    Guid Id, Guid UserId, Guid RoleId, string RoleCode, string ScopeType, Guid? ScopeId,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, bool IsEffective, string RowVersion) : IVersionedDto;

/// <summary>
/// <paramref name="EmployeeId"/>: nhân viên gắn với tài khoản (null nếu không gắn) – để giao diện mặc định "người phụ trách là tôi" khi chọn theo nhân viên.
/// <paramref name="Language"/>: ngôn ngữ giao diện lưu theo tài khoản (vi | en, 2026-11-29).
/// <paramref name="Theme"/>: chế độ giao diện light | dark | system (2026-12-06; chưa chọn = system).
/// </summary>
public sealed record CurrentUserDto(Guid UserId, Guid CompanyId, string LoginName, string Type, IReadOnlyCollection<string> Permissions, Guid? EmployeeId,
    string Language, string Theme);

/// <summary>Đổi ngôn ngữ giao diện của chính mình.</summary>
public sealed record SetMyLanguageRequest(string? Language);

/// <summary>Đổi chế độ giao diện của chính mình: light | dark | system.</summary>
public sealed record SetMyThemeRequest(string? Theme);

// Thân yêu cầu HTTP.

public sealed record SaveUserRequest(string LoginName, string Type, Guid? EmployeeId, string? IdentitySubject);

public sealed record LockUserRequest(string Reason);

/// <summary>KT-01: mật khẩu tạm chỉ trả về MỘT lần cho quản trị; hệ thống chỉ lưu mã băm.</summary>
public sealed record TemporaryPasswordDto(Guid UserId, string LoginName, string Password);

/// <summary>Tạo tài khoản nhân viên kèm mật khẩu ban đầu (2026-12-10). PasswordMode = Generate (hệ thống sinh) | Manual (người tạo tự nhập Password).</summary>
public sealed record CreateUserAccountRequest(string LoginName, Guid EmployeeId, string PasswordMode, string? Password);

/// <param name="TemporaryPassword">Mật khẩu hệ thống sinh – chỉ trả về một lần; null khi người tạo tự nhập.</param>
public sealed record CreatedAccountDto(UserDto User, string? TemporaryPassword);

/// <summary>Nhân viên tìm được khi tạo tài khoản: chỉ mã + họ tên; <paramref name="HasActiveAccount"/> = đã có tài khoản đang hoạt động.</summary>
public sealed record AccountEmployeeOptionDto(Guid EmployeeId, string Code, string Name, bool HasActiveAccount);

public sealed record SaveRoleRequest(string Code, string Name);

public sealed record RolePermissionItem(Guid PermissionId, string ScopePolicy);

public sealed record SetRolePermissionsRequest(IReadOnlyList<RolePermissionItem> Permissions);

public sealed record AssignUserRoleRequest(
    Guid RoleId, string ScopeType, Guid? ScopeId, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo);
