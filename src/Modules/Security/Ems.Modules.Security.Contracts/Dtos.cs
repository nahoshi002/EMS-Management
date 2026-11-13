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

public sealed record PermissionDto(Guid Id, string Code, string Resource, string Action, string? SensitiveField);

public sealed record UserRoleDto(
    Guid Id, Guid UserId, Guid RoleId, string RoleCode, string ScopeType, Guid? ScopeId,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, bool IsEffective, string RowVersion) : IVersionedDto;

/// <summary><paramref name="EmployeeId"/>: nhân viên gắn với tài khoản (null nếu không gắn) – để giao diện mặc định "người phụ trách là tôi" khi chọn theo nhân viên.</summary>
public sealed record CurrentUserDto(Guid UserId, Guid CompanyId, string LoginName, string Type, IReadOnlyCollection<string> Permissions, Guid? EmployeeId);

// Thân yêu cầu HTTP.

public sealed record SaveUserRequest(string LoginName, string Type, Guid? EmployeeId, string? IdentitySubject);

public sealed record LockUserRequest(string Reason);

public sealed record SaveRoleRequest(string Code, string Name);

public sealed record RolePermissionItem(Guid PermissionId, string ScopePolicy);

public sealed record SetRolePermissionsRequest(IReadOnlyList<RolePermissionItem> Permissions);

public sealed record AssignUserRoleRequest(
    Guid RoleId, string ScopeType, Guid? ScopeId, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo);
