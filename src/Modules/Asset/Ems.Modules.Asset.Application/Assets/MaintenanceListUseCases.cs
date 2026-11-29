using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Contracts;
using Ems.Modules.Asset.Domain;
using Ems.SharedKernel.Results;
using Ems.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application.Assets;

/// <summary>
/// Danh sách phiếu bảo trì / báo hỏng trên mọi thiết bị người gọi xem được (FR-AST-004/005) – màn "Phiếu bảo trì" và ô trang chủ
/// AST.Maintenance_Open. <paramref name="OpenOnly"/> = Open hoặc In_Progress trên thiết bị đang hoạt động (đúng điều kiện đếm của ô);
/// <paramref name="OverdueOnly"/> = đang mở và quá ngày đến hạn. Search: mã hoặc tên thiết bị.
/// </summary>
[RequirePermission(AssetPermissions.Equipment.Read)]
public sealed record ListAllMaintenanceRequestsQuery(PageRequest Page, string? Search = null, MaintenanceRequestStatus? Status = null,
    MaintenanceRequestType? Type = null, bool OpenOnly = false, bool OverdueOnly = false) : IQuery<PagedResult<MaintenanceRequestListItemDto>>;

internal sealed class MaintenanceListHandler(IAssetDbContext db, AssetAccess access, TimeProvider clock)
    : IQueryHandler<ListAllMaintenanceRequestsQuery, PagedResult<MaintenanceRequestListItemDto>>
{
    private static readonly SortMap<MaintenanceRequest> Sort = new SortMap<MaintenanceRequest>()
        .Add("createdAt", r => r.CreatedAt).Add("dueDate", r => r.DueDate).Default("-createdAt");

    public async Task<Result<PagedResult<MaintenanceRequestListItemDto>>> Handle(ListAllMaintenanceRequestsQuery query, CancellationToken cancellationToken)
    {
        var today = clock.GetLocalToday();
        var equipment = (await access.VisibleAsync(AssetPermissions.Equipment.Read, cancellationToken)).AsNoTracking()
            .WhereIf(query.OpenOnly || query.OverdueOnly, e => e.LifecycleStatus == EquipmentLifecycleStatus.Active);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            equipment = equipment.Where(e => e.Code.Contains(term) || e.Name.Contains(term));
        }
        var ids = equipment.Select(e => e.Id);
        var open = new[] { MaintenanceRequestStatus.Open, MaintenanceRequestStatus.In_Progress };

        var page = await db.MaintenanceRequests.AsNoTracking().Where(r => ids.Contains(r.EquipmentId))
            .WhereIf(query.Status is not null, r => r.Status == query.Status)
            .WhereIf(query.Type is not null, r => r.Type == query.Type)
            .WhereIf(query.OpenOnly || query.OverdueOnly, r => open.Contains(r.Status))
            .WhereIf(query.OverdueOnly, r => r.DueDate != null && r.DueDate < today)
            .ToPageAsync(query.Page, Sort, MaintenanceRequestMappings.Projection, cancellationToken);
        if (page.IsFailure) return Result.Failure<PagedResult<MaintenanceRequestListItemDto>>(page.Error);

        var pageIds = page.Value.Items.Select(r => r.EquipmentId).Distinct().ToList();
        var names = await db.Equipment.AsNoTracking().Where(e => pageIds.Contains(e.Id))
            .Select(e => new { e.Id, e.Code, e.Name }).ToDictionaryAsync(e => e.Id, cancellationToken);
        var items = page.Value.Items.Select(r => new MaintenanceRequestListItemDto(r,
            names.TryGetValue(r.EquipmentId, out var e) ? e.Code : string.Empty,
            names.TryGetValue(r.EquipmentId, out var n) ? n.Name : string.Empty,
            (r.Status == nameof(MaintenanceRequestStatus.Open) || r.Status == nameof(MaintenanceRequestStatus.In_Progress)) && r.DueDate is { } due && due < today))
            .ToList();
        return new PagedResult<MaintenanceRequestListItemDto>(items, page.Value.PageNumber, page.Value.PageSize, page.Value.TotalCount) { Fields = page.Value.Fields };
    }
}
