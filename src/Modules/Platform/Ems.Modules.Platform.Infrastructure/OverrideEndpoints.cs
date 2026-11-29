using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Paging;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Platform.Application.Override;
using Ems.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Infrastructure;

public sealed record UpdateOverrideRecordRequest(Dictionary<string, string?> Changes, string Reason);
public sealed record OverrideReasonRequest(string Reason);
public sealed record ReassignWorkflowTaskRequest(Guid NewUserId, string Reason);
public sealed record OverrideGrantRoleRequest(Guid RoleId, DateTimeOffset EffectiveTo, string Reason);

/// <summary>Công cụ quản trị vượt quyền (chốt 2026-11-28, ADR-0009) – /api/v1/Admin_Override. Không có endpoint xóa.</summary>
internal static class OverrideEndpoints
{
    public static void MapOverride(IEndpointRouteBuilder api)
    {
        var g = api.MapResource("Admin_Override", "SYS");

        g.MapGet("/Tables", async (ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListOverrideTablesQuery(), ct)).ToOk(http))
            .Produces<IReadOnlyList<OverrideTableDto>>()
            .WithSummary("Mức 1 · Danh sách bảng tra cứu được");

        g.MapGet("/Records", async ([FromQuery(Name = "Table")] string table, [FromQuery(Name = "Search")] string? search, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                (await sender.Send(new SearchOverrideRecordsQuery(table, search), ct)).ToOk(http))
            .Produces<IReadOnlyList<OverrideRowDto>>()
            .WithSummary("Mức 1 · Tìm bản ghi theo mã/tên/ID (tối đa 50)");

        g.MapGet("/Records/{id:guid}", async (Guid id, [FromQuery(Name = "Table")] string table, [FromQuery(Name = "Reason")] string reason,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new GetOverrideRecordQuery(table, id, reason), ct)).ToOkWithETag(http))
            .Produces<OverrideRecordDto>()
            .WithSummary("Mức 1 · Xem bản ghi (ghi nhật ký kèm lý do tra cứu)");

        g.MapPatch("/Records/{id:guid}", (Guid id, [FromQuery(Name = "Table")] string table, UpdateOverrideRecordRequest body, ISender sender,
                    HttpContext http, CancellationToken ct) =>
                sender.SendVersionedAsync(http, v => new UpdateOverrideRecordCommand(table, id, v, body.Changes ?? [], body.Reason), ct))
            .WithSummary("Mức 3 · Sửa trường/trạng thái (If-Match, lý do bắt buộc; không chạy quy tắc nghiệp vụ)");

        g.MapGet("/Stuck_Workflows", async ([FromQuery(Name = "Overdue_Days")] int? days, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListStuckWorkflowsQuery(days), ct)).ToOk(http))
            .Produces<IReadOnlyList<StuckWorkflowDto>>()
            .WithSummary("Mức 2 · Hồ sơ trình duyệt bị kẹt (thiếu người duyệt, người được giao bị khóa, chờ quá hạn)");

        g.MapPost("/Workflow_Task/{id:guid}/Reassign", async (Guid id, ReassignWorkflowTaskRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new ReassignWorkflowTaskCommand(id, body.NewUserId, body.Reason), ct)).ToOk(http))
            .Produces<StuckTaskDto>()
            .WithSummary("Mức 2 · Giao lại bước duyệt chưa quyết");

        g.MapPost("/Workflow_Instance/{id:guid}/Cancel", async (Guid id, OverrideReasonRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
            {
                var version = ETag.ReadIfMatch(http.Request);
                if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                var result = await sender.Send(new OverrideCancelWorkflowCommand(id, version.Value, body.Reason), ct);
                return result.IsFailure ? ProblemFactory.ToResult(http, result.Error) : Results.Ok(result.Value);
            })
            .Produces<string>()
            .WithSummary("Mức 2 · Hủy quy trình đang chạy (If-Match)");

        g.MapPost("/Workflow_Instance/{id:guid}/Resolve_Approvers", async (Guid id, OverrideReasonRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new OverrideResolveApproversCommand(id, body.Reason), ct)).ToOk(http))
            .Produces<string>()
            .WithSummary("Mức 2 · Xác định lại người duyệt cho hồ sơ đang giữ chờ");

        g.MapPost("/User/{id:guid}/Unlock", async (Guid id, OverrideReasonRequest body, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new OverrideUnlockUserCommand(id, body.Reason), ct)).ToOk(http))
            .Produces<string>()
            .WithSummary("Mức 3 · Mở khóa tài khoản");

        g.MapPost("/User/{id:guid}/Emergency_Role", async (Guid id, OverrideGrantRoleRequest body, ISender sender, HttpContext http,
                    CancellationToken ct) =>
                (await sender.Send(new OverrideGrantRoleCommand(id, body.RoleId, body.EffectiveTo, body.Reason), ct)).ToOk(http))
            .Produces<Guid>()
            .WithSummary("Mức 3 · Cấp vai trò khẩn cấp có thời hạn");

        g.MapGet("/Log", async ([AsParameters] PageQueryParameters p, [FromQuery(Name = "From")] DateOnly? from, [FromQuery(Name = "To")] DateOnly? to,
                    [FromQuery(Name = "Action")] string? action, ISender sender, HttpContext http, CancellationToken ct) =>
                (await sender.Send(new ListOverrideLogQuery(p.ToPageRequest(), from, to, action, p.Search), ct)).ToOk(http))
            .Produces<PagedResult<OverrideLogEntryDto>>()
            .WithSummary("Mức 1 · Nhật ký vượt quyền");
    }
}

/// <summary>Đọc Audit_Log của công ty hiện tại, chỉ các dòng Admin_Override.*.</summary>
internal sealed class OverrideLogReader(PlatformDbContext db, ICurrentUser currentUser) : IOverrideLogReader
{
    public async Task<(IReadOnlyList<OverrideLogEntryDto> Items, int Total)> ReadAsync(DateTimeOffset? from, DateTimeOffset? to, string? action, string? search,
        int skip, int take, CancellationToken cancellationToken)
    {
        var company = currentUser.CompanyId;
        var query = db.AuditLogs.AsNoTracking()
            .Where(a => a.CompanyId == company && a.Action.StartsWith(IOverrideLogReader.ActionPrefix));
        if (from is { } f) query = query.Where(a => a.OccurredAt >= f);
        if (to is { } t) query = query.Where(a => a.OccurredAt < t);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);
        if (!string.IsNullOrEmpty(search)) query = query.Where(a => a.ResourceType.Contains(search) || (a.BeforeAfter != null && a.BeforeAfter.Contains(search)));
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(a => a.OccurredAt).Skip(skip).Take(take)
            .Select(a => new OverrideLogEntryDto(a.Id, a.OccurredAt, a.ActorUserId, null, a.ResourceType, a.ResourceId, a.Action, a.BeforeAfter))
            .ToListAsync(cancellationToken);
        return (items, total);
    }
}
