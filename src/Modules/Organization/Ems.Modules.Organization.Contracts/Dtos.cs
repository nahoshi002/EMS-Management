using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Organization.Contracts;

public sealed record CompanyDto(
    Guid Id, string Code, string Name, string TimeZone, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

public sealed record BranchDto(
    Guid Id, string Code, string Name, string? Address, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

public sealed record DepartmentDto(
    Guid Id, string Code, string Name, Guid? BranchId, Guid? ParentDepartmentId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? ManagerEmployeeId, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

public sealed record DepartmentTreeNode(
    Guid Id, string Code, string Name, string Status, DateOnly EffectiveFrom, DateOnly? EffectiveTo,
    IReadOnlyList<DepartmentTreeNode> Children);

public sealed record PositionDto(
    Guid Id, Guid DepartmentId, string Code, string Name, int Headcount, string? Description, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, string RowVersion) : IVersionedDto;

// Thân yêu cầu HTTP. PATCH gửi đủ các trường sửa được (thay thế toàn bộ phần sửa được) kèm If-Match.

public sealed record UpdateCompanyRequest(string Code, string Name, string TimeZone);

public sealed record SaveBranchRequest(string Code, string Name, string? Address);

/// <summary>Gán người phụ trách chi nhánh (null = bỏ) – chốt 2026-11-28.</summary>
public sealed record SetBranchManagerRequest(Guid? EmployeeId);

public sealed record SaveDepartmentRequest(
    string Code, string Name, Guid? BranchId, Guid? ParentDepartmentId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, Guid? ManagerEmployeeId);

/// <summary>Vai trò lãnh đạo của chức danh (chốt 2026-11-28): Head = trưởng, Deputy = phó, null = không phải lãnh đạo.</summary>
public sealed record SetPositionLeadershipRequest(string? Role);

public sealed record SavePositionRequest(Guid DepartmentId, string Code, string Name, int Headcount, string? Description);
