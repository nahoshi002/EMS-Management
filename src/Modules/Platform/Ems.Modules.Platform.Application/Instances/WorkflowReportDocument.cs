using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.HumanResource.Contracts;
using Ems.Modules.Platform.Contracts;

namespace Ems.Modules.Platform.Application.Instances;

/// <summary>
/// API-SYS-06 dạng xlsx/pdf (quyết định 2026-11-23): chỉ tiêu, loại × trạng thái, thời gian xử lý, theo đơn vị người trình, hàng chờ hiện tại.
/// Người được giao trong hàng chờ tra tên qua HR (giống màn hình).
/// </summary>
public static class WorkflowReportDocument
{
    public static async Task<TabularDocument> BuildAsync(WorkflowReportDto report, string? resourceType, IHumanResourceModuleApi humanResource,
        CancellationToken cancellationToken)
    {
        var people = await humanResource.GetUserDisplayNamesAsync(report.Queue.Select(q => q.AssignedUserId).Distinct().ToList(), cancellationToken);
        var label = DependencyInjection.ResourceTypeLabel;
        var n = CellKind.Number;

        var notes = new List<string> { $"Kỳ: {report.From:dd/MM/yyyy} – {report.To:dd/MM/yyyy}" };
        if (!string.IsNullOrWhiteSpace(resourceType)) notes.Add($"Loại hồ sơ: {label(resourceType.Trim())}");

        var summary = Section("Chỉ tiêu", ["Chỉ tiêu", "Giá trị"], [CellKind.Text, n],
        [
            ["Tổng", report.Total],
            ["Quy trình đang giữ chờ do thiếu người duyệt", report.HeldForApprovers.Count],
        ]);
        var statuses = Section("Loại hồ sơ × Trạng thái", ["Loại hồ sơ", "Trạng thái", "Tổng"], [CellKind.Text, CellKind.Text, n],
            report.Statuses.Select(s => new object?[] { label(s.ResourceType), StatusLabels.Of(s.Status), s.Count }));
        var durations = Section("Thời gian xử lý", ["Loại hồ sơ", "Đã kết thúc", "TB (giờ)"], [CellKind.Text, n, n],
            report.Durations.Select(d => new object?[] { label(d.ResourceType), d.Completed, Math.Round(d.AverageHours, 1) }));
        var units = Section("Theo đơn vị người trình", ["Đơn vị", "Tổng", "Đang chạy", "Đã duyệt", "Từ chối/trả lại", "Đã hủy"], [CellKind.Text, n, n, n, n, n],
            report.Units.Select(u => new object?[]
            {
                u.DepartmentId is null ? "Không xác định" : string.Join(" – ", new[] { u.DepartmentCode, u.DepartmentName }.Where(s => !string.IsNullOrEmpty(s))),
                u.Total, u.Running, u.Approved, u.RejectedOrReturned, u.Cancelled,
            }));
        var queue = Section("Hàng chờ hiện tại", ["Loại hồ sơ", "Bước", "Người được giao", "Đang chờ", "Chờ lâu nhất (ngày)"], [CellKind.Text, CellKind.Text, CellKind.Text, n, n],
            report.Queue.Select(q => new object?[]
            {
                label(q.ResourceType), q.StepCode, people.TryGetValue(q.AssignedUserId, out var p) ? p.Name : q.AssignedUserId.ToString(), q.Pending, q.OldestPendingDays,
            }));

        return new TabularDocument("Báo cáo quy trình", notes, [summary, statuses, durations, units, queue]);
    }

    private static DocumentSection Section(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IEnumerable<object?[]> rows) =>
        new(title, new ExportTable(columns, rows.Select(r => (IReadOnlyList<string?>)r.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList()).ToList()), kinds);
}
