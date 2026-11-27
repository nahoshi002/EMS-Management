using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.Modules.Projects.Contracts;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Projects.Application.Reports;

/// <summary>API-PRJ-06 dạng bảng cho tệp xlsx/pdf (quyết định 2026-11-23): tiến độ dự án và tải nguồn lực như màn hình báo cáo.</summary>
public static class ProjectReportDocument
{
    /// <param name="lookups">Bộ tra tên (cột nhân viên của tải nguồn lực hiện "Mã – Họ tên"); null = giữ mã.</param>
    public static async Task<TabularDocument> BuildAsync(ProjectProgressReportDto report, IEnumerable<IExportNameLookup>? lookups,
        CancellationToken cancellationToken = default)
    {
        CellKind[] progressKinds =
        [
            CellKind.Text, CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number,
            CellKind.Number, CellKind.Text, CellKind.DateTime,
        ];
        var progress = report.Projects.Select(p => Cells(progressKinds, p.Code, p.Name, Math.Round(p.ProgressPercent, 1), p.CompletedTasks, p.Tasks,
            p.OverdueTasks, p.AcceptedMilestones, p.Milestones, p.OpenIssues, StatusLabels.Of(p.Status), p.LastUpdatedAt)).ToList();

        CellKind[] loadKinds = [CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number];
        var load = report.ResourceLoad.Select(r => Cells(loadKinds, r.EmployeeId, r.ApprovedMinutes, r.SubmittedMinutes, r.Projects)).ToList();
        await ExportNames.ResolveAsync(load, [RefKinds.Employee, null, null, null], lookups, cancellationToken);

        return new TabularDocument("Báo cáo tiến độ dự án",
            [
                $"Kỳ: {Day(report.From)} – {Day(report.To)}",
                $"Cơ sở tính %: {report.ProgressBasis}",
                $"Lập lúc: {TimeZoneInfo.ConvertTime(report.GeneratedAt, EmsTime.Vietnam).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}",
            ],
            [
                new DocumentSection("Tiến độ dự án", new ExportTable(
                    ["Mã", "Tên", "Tiến độ (%)", "Công việc hoàn thành", "Tổng công việc", "Quá hạn", "Mốc đã nghiệm thu", "Tổng mốc", "Vướng mắc đang mở",
                        "Trạng thái", "Cập nhật lúc"], progress), progressKinds),
                new DocumentSection("Tải nguồn lực", new ExportTable(["Nhân viên", "Phút đã duyệt", "Phút đã trình", "Dự án"], load), loadKinds),
            ]);
    }

    /// <summary>CSV = phần đầu (tiến độ dự án) – báo cáo trước đây chưa có CSV.</summary>
    public static byte[] Csv(TabularDocument document)
    {
        var table = document.Sections[0].Table;
        return Ems.BuildingBlocks.Application.Imports.Csv.Write(new[] { table.Columns.Cast<string?>() }.Concat(table.Rows));
    }

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static List<string?> Cells(IReadOnlyList<CellKind> kinds, params object?[] values) =>
        values.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList();
}
