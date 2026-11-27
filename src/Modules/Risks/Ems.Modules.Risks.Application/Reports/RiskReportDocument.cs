using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Risks.Contracts;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Risks.Application.Reports;

/// <summary>Báo cáo rủi ro (FR-RSK-007) dạng bảng cho tệp xlsx/pdf (quyết định 2026-11-23): các khối như màn hình báo cáo.</summary>
public static class RiskReportDocument
{
    private static readonly CellKind[] SummaryKinds = [CellKind.Text, CellKind.Number];
    private static readonly CellKind[] CountKinds = [CellKind.Text, CellKind.Number];
    private static readonly CellKind[] CostKinds = [CellKind.Text, CellKind.Number, CellKind.Number];
    private static readonly CellKind[] RiskKinds = [CellKind.Text, CellKind.Text, CellKind.Text, CellKind.Text];

    public static TabularDocument Build(RiskReportDto report) =>
        new("Báo cáo rủi ro",
            [
                $"Kỳ: {Day(report.From)} – {Day(report.To)}",
                $"Cơ sở tính: {report.Basis}",
                $"Lập lúc: {TimeZoneInfo.ConvertTime(report.GeneratedAt, EmsTime.Vietnam).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}",
            ],
            [
                new DocumentSection("Tổng hợp", new ExportTable(["Chỉ tiêu", "Giá trị"],
                [
                    Cells(SummaryKinds, "Sự cố trong kỳ", report.IncidentsInPeriod),
                    Cells(SummaryKinds, "Hành động đang mở", report.ActionsOpen),
                    Cells(SummaryKinds, "Hành động quá hạn", report.ActionsOverdue),
                    Cells(SummaryKinds, "Chờ xác minh", report.ActionsAwaitingVerification),
                    Cells(SummaryKinds, "Đã đóng", report.ActionsClosed),
                ]), SummaryKinds),
                new DocumentSection("Chi phí (ước tính / thực tế)", new ExportTable(["Tiền tệ", "Ước tính", "Thực tế"],
                    report.Costs.Select(c => Cells(CostKinds, c.CurrencyCode, c.Estimated, c.Actual)).ToList()), CostKinds),
                Counts("Rủi ro theo mức", "Mức", report.RisksByLevel.OrderBy(c => c.Key, StringComparer.Ordinal), status: false),
                Counts("Rủi ro theo trạng thái", "Trạng thái", report.RisksByStatus, status: true),
                Counts("Sự cố theo trạng thái", "Trạng thái", report.IncidentsByStatus, status: true),
                Risks("Vượt ngưỡng chưa có quyết định", report.AboveThresholdWithoutDecision),
                Risks("Đến hạn rà soát", report.ReviewsDue),
            ]);

    /// <summary>CSV = phần đầu (tổng hợp) – báo cáo trước đây chưa có CSV.</summary>
    public static byte[] Csv(TabularDocument document)
    {
        var table = document.Sections[0].Table;
        return Ems.BuildingBlocks.Application.Imports.Csv.Write(new[] { table.Columns.Cast<string?>() }.Concat(table.Rows));
    }

    private static DocumentSection Counts(string title, string keyHeader, IEnumerable<RiskCountDto> rows, bool status) =>
        new(title, new ExportTable([keyHeader, "Số lượng"],
            rows.Select(c => Cells(CountKinds, status ? StatusLabels.Of(c.Key) : c.Key, c.Count)).ToList()), CountKinds);

    private static DocumentSection Risks(string title, IEnumerable<RiskSummary> rows) =>
        new(title, new ExportTable(["Mã", "Tên", "Mức", "Trạng thái"],
            rows.Select(r => Cells(RiskKinds, r.Code, r.Name, r.Level, StatusLabels.Of(r.Status))).ToList()), RiskKinds);

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string?> Cells(IReadOnlyList<CellKind> kinds, params object?[] values) =>
        values.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList();
}
