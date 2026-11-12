using Ems.SharedKernel.Contracts;

namespace Ems.Modules.Security.Contracts;

/// <summary>Bản đọc của [Security].[Delegation] (FR-IAM-006). <paramref name="IsEffective"/> tính tại thời điểm đọc.</summary>
public sealed record DelegationDto(
    Guid Id,
    Guid FromUserId,
    Guid ToUserId,
    string ScopeType,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset EffectiveTo,
    string Status,
    bool IsEffective,
    DateTimeOffset CreatedAt,
    string RowVersion) : IVersionedDto;

public sealed record CreateDelegationRequest(
    Guid FromUserId, Guid ToUserId, string ScopeType, DateTimeOffset EffectiveFrom, DateTimeOffset EffectiveTo);
