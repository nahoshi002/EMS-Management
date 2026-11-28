using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Platform.Application.Override;

/// <summary>Một dòng nhật ký vượt quyền (Audit_Log có Action "Admin_Override.*").</summary>
public sealed record OverrideLogEntryDto(Guid Id, DateTimeOffset OccurredAt, Guid? ActorUserId, string? Actor, string ResourceType, Guid? ResourceId,
    string Action, string? Details);

/// <summary>Nhật ký vượt quyền (mức 1 trở lên): mọi lần mở/sửa/gỡ kẹt bằng công cụ, mới nhất trước.</summary>
[AllowAuthenticated]
public sealed record ListOverrideLogQuery(PageRequest Page, DateOnly? From, DateOnly? To, string? Action, string? Search = null)
    : IQuery<PagedResult<OverrideLogEntryDto>>;

/// <summary>Đọc Audit_Log (bảng dùng chung – cài ở Infrastructure).</summary>
public interface IOverrideLogReader
{
    public const string ActionPrefix = "Admin_Override.";

    /// <param name="search">Chứa trong loại hồ sơ hoặc chi tiết (lý do, trước/sau).</param>
    Task<(IReadOnlyList<OverrideLogEntryDto> Items, int Total)> ReadAsync(DateTimeOffset? from, DateTimeOffset? to, string? action, string? search, int skip, int take,
        CancellationToken cancellationToken);
}

internal sealed class OverrideLogHandler(OverrideAccess access, IOverrideLogReader reader, IHumanResourceModuleApi humanResource)
    : IQueryHandler<ListOverrideLogQuery, PagedResult<OverrideLogEntryDto>>
{
    public async Task<Result<PagedResult<OverrideLogEntryDto>>> Handle(ListOverrideLogQuery query, CancellationToken cancellationToken)
    {
        if ((await access.RequireAsync(OverrideLevel.Read, cancellationToken)) is { IsFailure: true } denied) return denied.Error;
        var size = Math.Clamp(query.Page.PageSize, 1, 200);
        var number = Math.Max(query.Page.PageNumber, 1);
        var (items, total) = await reader.ReadAsync(
            query.From is { } f ? EmsTime.StartOfLocalDayUtc(f) : null,
            query.To is { } t ? EmsTime.StartOfLocalDayUtc(t.AddDays(1)) : null,
            query.Action, query.Search?.Trim(), (number - 1) * size, size, cancellationToken);
        var names = await humanResource.GetUserDisplayNamesAsync(items.Select(i => i.ActorUserId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        return new PagedResult<OverrideLogEntryDto>(
            items.Select(i => i with { Actor = i.ActorUserId is { } a && names.TryGetValue(a, out var n) ? n.Name : null }).ToList(),
            number, size, total);
    }
}
