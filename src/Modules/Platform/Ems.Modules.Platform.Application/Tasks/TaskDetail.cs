using Ems.BuildingBlocks.Application.DataCorrection;
using Ems.BuildingBlocks.Application.Errors;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;
using Ems.Modules.Platform.Domain;
using Ems.Modules.Security.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application.Tasks;

// Chi tiết một việc duyệt (kế hoạch 2026-12-06, bước 4 – chủ dự án: "duyệt đầy đủ: xem chi tiết hồ sơ, duyệt/từ chối/trả lại" trên app; web dùng chung).
// Người xem: người được giao hoặc người được ủy quyền còn hiệu lực (FR-IAM-006) – như lệnh quyết (API-SYS-07). Khác công ty → 404 (bộ lọc công ty).
// Tóm tắt hồ sơ đọc qua nguồn dữ liệu dùng chung (IDataCorrectionSource – bảng = loại hồ sơ theo sổ 06) nên không phải viết riêng cho từng loại:
// trường hệ thống/bí mật/bảng ẩn đã bị nguồn bỏ; trường nhạy cảm theo danh mục (vd số định danh, lương) bị che khi người xem thiếu quyền riêng (AC12).

/// <param name="Masked">Người xem thiếu quyền riêng của trường – giá trị bị che.</param>
/// <param name="Reference">Bảng được tham chiếu (khóa ngoại) – <paramref name="Value"/> đã đổi thành mã · tên của bản ghi đó khi đọc được.</param>
public sealed record WorkflowTaskSummaryFieldDto(string Column, string Label, string Kind, string? Value, bool Masked, string? Reference);

public sealed record WorkflowTaskHistoryDto(string StepCode, string? StepName, int Order, string AssignedTo, string Status, string? Decision, string? Reason,
    DateTimeOffset? DecidedAt);

/// <param name="Summary">Rỗng khi loại hồ sơ không đọc được qua nguồn chung – giao diện mở màn hình của phân hệ.</param>
public sealed record WorkflowTaskDetailDto(WorkflowTaskQueueItemDto Item, string InstanceStatus, string? SubmittedBy, DateTimeOffset SubmittedAt,
    IReadOnlyList<WorkflowTaskSummaryFieldDto> Summary, IReadOnlyList<WorkflowTaskHistoryDto> History);

[RequirePermission(PlatformPermissions.Task.Decide)]
public sealed record GetWorkflowTaskDetailQuery(Guid TaskId) : IQuery<WorkflowTaskDetailDto>;

internal sealed class TaskDetailHandler(
    IPlatformDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IPermissionService permissions,
    ISecurityModuleApi security,
    IHumanResourceModuleApi humanResource,
    IEnumerable<IDataCorrectionSource> sources) : IQueryHandler<GetWorkflowTaskDetailQuery, WorkflowTaskDetailDto>
{
    internal const string Mask = "••••••";
    private static readonly string[] LabelSuffixes = ["_Code", "_Number", "_Name", "_Title", "_Login_Name"];
    /// <summary>Loại quy trình có hồ sơ nguồn là bảng khác tên (Resource_ID trỏ tới bảng đó).</summary>
    private static readonly Dictionary<string, string> TableOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Leave_Request_Cancellation"] = "Leave_Request", // hủy đơn đã duyệt – Resource_ID = đơn nghỉ
        ["Equipment_Disposal"] = "Equipment", // thanh lý – Resource_ID = thiết bị
    };
    private static readonly string[] SkippedSuffixes = ["_Created_By_User_ID", "_Updated_By_User_ID", "_Updated_At"];

    public async Task<Result<WorkflowTaskDetailDto>> Handle(GetWorkflowTaskDetailQuery query, CancellationToken cancellationToken)
    {
        var task = await db.WorkflowTasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == query.TaskId, cancellationToken);
        if (task is null) return CommonErrors.NotFound(nameof(WorkflowTask));
        var instance = await db.WorkflowInstances.AsNoTracking().FirstAsync(i => i.Id == task.WorkflowInstanceId, cancellationToken);

        Guid? via = null;
        if (task.AssignedUserId != currentUser.UserId)
        {
            via = await security.FindEffectiveDelegationAsync(task.AssignedUserId, currentUser.UserId, instance.ResourceType, clock.GetUtcNow(), cancellationToken);
            if (via is null) return PlatformErrors.TaskNotAssigned;
        }

        var tasks = await db.WorkflowTasks.AsNoTracking().Where(t => t.WorkflowInstanceId == instance.Id).OrderBy(t => t.CreatedAt).ToListAsync(cancellationToken);
        WorkflowPlan? plan = null;
        try
        {
            plan = (await db.WorkflowVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == instance.WorkflowVersionId, cancellationToken))?.GetPlan();
        }
        catch (Exception)
        {
            // Phiên bản cũ không đọc được: lịch sử vẫn hiện theo mã bước.
        }
        var userIds = tasks.Select(t => t.AssignedUserId).Append(instance.CreatedByUserId ?? Guid.Empty).Where(u => u != Guid.Empty).Distinct().ToList();
        var names = await humanResource.GetUserDisplayNamesAsync(userIds, cancellationToken);
        string NameOf(Guid id) => names.TryGetValue(id, out var n) ? n.Name : "—";

        var history = tasks.Where(t => t.Status != WorkflowTaskStatus.Waiting)
            .Select(t =>
            {
                var step = plan?.Find(t.StepCode);
                return new WorkflowTaskHistoryDto(t.StepCode, step?.Name, step?.Order ?? 0, NameOf(t.AssignedUserId), t.Status.ToString(), t.Decision?.ToString(),
                    t.Reason, t.DecidedAt);
            })
            .OrderBy(h => h.Order).ThenBy(h => h.DecidedAt ?? DateTimeOffset.MaxValue).ToList();

        var summary = await SummaryAsync(instance.ResourceType, instance.ResourceId, cancellationToken);
        return new WorkflowTaskDetailDto(new WorkflowTaskQueueItemDto(task.ToDto(), instance.ResourceType, instance.ResourceId, via), instance.Status.ToString(),
            instance.CreatedByUserId is { } by ? NameOf(by) : null, instance.CreatedAt, summary, history);
    }

    private async Task<IReadOnlyList<WorkflowTaskSummaryFieldDto>> SummaryAsync(string resourceType, Guid resourceId, CancellationToken cancellationToken)
    {
        var hit = Find(TableOf.GetValueOrDefault(resourceType, resourceType));
        if (hit is null) return [];
        var (source, table) = hit.Value;
        var record = await source.GetAsync(table.Key, resourceId, cancellationToken);
        if (record is null) return [];
        var catalog = ModelCatalog.Find(table.Schema, table.Table);
        var result = new List<WorkflowTaskSummaryFieldDto>();
        foreach (var field in table.Fields)
        {
            if (field.System && !field.Column.EndsWith("_Created_At", StringComparison.OrdinalIgnoreCase)) continue;
            if (SkippedSuffixes.Any(s => field.Column.EndsWith(s, StringComparison.OrdinalIgnoreCase))) continue;
            var info = catalog?.Fields.GetValueOrDefault(field.Column);
            var raw = record.Values.GetValueOrDefault(field.Column);
            if (raw is null) continue; // trường trống không hiện – tóm tắt gọn trên điện thoại
            var masked = info?.SensitivePermission is { } p && !await permissions.HasPermissionAsync(p, cancellationToken);
            var value = masked ? Mask
                : info?.Reference is { } reference && Guid.TryParse(raw, out var target) ? await LabelAsync(reference, target, cancellationToken) ?? raw
                : raw;
            result.Add(new WorkflowTaskSummaryFieldDto(field.Column, info?.Meaning is { } meaning ? Texts.T(meaning) : field.Column, field.Kind, value, masked,
                info?.Reference));
        }
        return result;
    }

    private (IDataCorrectionSource Source, CorrectionTable Table)? Find(string table)
    {
        foreach (var source in sources)
            foreach (var t in source.Tables)
                if (string.Equals(t.Table, table, StringComparison.OrdinalIgnoreCase)) return (source, t);
        return null;
    }

    /// <summary>"Mã · Tên" của bản ghi được tham chiếu (bỏ cột nhạy cảm mà người xem thiếu quyền); không đọc được → null (giữ mã GUID).</summary>
    private async Task<string?> LabelAsync(string reference, Guid id, CancellationToken cancellationToken)
    {
        if (Find(reference) is not { } hit) return null;
        var record = await hit.Source.GetAsync(hit.Table.Key, id, cancellationToken);
        if (record is null) return null;
        var catalog = ModelCatalog.Find(hit.Table.Schema, hit.Table.Table);
        var parts = new List<string>();
        foreach (var suffix in LabelSuffixes)
        {
            var column = hit.Table.Fields.FirstOrDefault(f => f.Kind == CorrectionKinds.Text && f.Column.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))?.Column;
            if (column is null || record.Values.GetValueOrDefault(column) is not { Length: > 0 } text) continue;
            if (catalog?.Fields.GetValueOrDefault(column)?.SensitivePermission is { } p && !await permissions.HasPermissionAsync(p, cancellationToken)) continue;
            if (!parts.Contains(text)) parts.Add(text);
            if (parts.Count == 2) break;
        }
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
