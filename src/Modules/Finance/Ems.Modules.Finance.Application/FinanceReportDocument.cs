using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.BuildingBlocks.Application.Imports;
using Ems.Modules.Finance.Contracts;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Finance.Application;

// Báo cáo tải xlsx/pdf (quyết định 2026-11-23): cùng số liệu màn hình, mỗi khối một phần. JSON và CSV hiện có giữ nguyên.

/// <summary>Báo cáo FIN (ngân sách – thực chi API-FIN-06, dòng tiền và tuổi nợ FR-FIN-008) dạng tài liệu bảng.</summary>
public static class FinanceReportDocument
{
    public static TabularDocument Build(BudgetReportDto d)
    {
        var totals = d.Rows.GroupBy(x => x.CurrencyCode).OrderBy(g => g.Key).ToList();
        return new TabularDocument("Ngân sách so với thực chi",
            [$"Số liệu tại: {At(d.AsOf)}", $"Tính các chứng từ ở trạng thái: {string.Join(", ", d.CountedStatuses.Select(s => StatusLabels.Of(s)))}"],
            [
                ReportSections.Of("Tổng hợp theo tiền tệ", totals,
                    ("Tiền tệ", CellKind.Text, g => g.Key),
                    ("Tổng ngân sách", CellKind.Number, g => g.Sum(x => x.TotalAmount)),
                    ("Đã cam kết", CellKind.Number, g => g.Sum(x => x.CommittedAmount)),
                    ("Đã chi", CellKind.Number, g => g.Sum(x => x.ActualAmount)),
                    ("Còn khả dụng", CellKind.Number, g => g.Sum(x => x.AvailableAmount))),
                ReportSections.Of("Chi tiết theo khoản mục", d.Rows,
                    ("Ngân sách", CellKind.Text, x => $"{x.BudgetCode} v{x.VersionNumber}"),
                    ("Đơn vị", CellKind.Text, x => x.DepartmentName),
                    ("Khoản mục", CellKind.Text, x => x.CategoryCode),
                    ("Từ ngày", CellKind.Date, x => x.StartDate),
                    ("Đến ngày", CellKind.Date, x => x.EndDate),
                    ("Tiền tệ", CellKind.Text, x => x.CurrencyCode),
                    ("Tổng ngân sách", CellKind.Number, x => x.TotalAmount),
                    ("Đã cam kết", CellKind.Number, x => x.CommittedAmount),
                    ("Đã chi", CellKind.Number, x => x.ActualAmount),
                    ("Còn khả dụng", CellKind.Number, x => x.AvailableAmount)),
            ]);
    }

    public static TabularDocument Build(CashFlowDto d) =>
        new("Dòng tiền",
            [$"Kỳ: {Day(d.From)} – {Day(d.To)}", $"Số liệu tại: {At(d.AsOf)}",
                $"Tính các chứng từ ở trạng thái: {string.Join(", ", d.CountedStatuses.Select(s => StatusLabels.Of(s)))}"],
            [
                ReportSections.Of("Thu – chi theo tháng", d.Rows.OrderBy(x => x.CurrencyCode).ThenBy(x => x.Month),
                    ("Tháng", CellKind.Text, x => x.Month),
                    ("Tiền tệ", CellKind.Text, x => x.CurrencyCode),
                    ("Thu", CellKind.Number, x => x.Inflow),
                    ("Chi", CellKind.Number, x => x.Outflow),
                    ("Ròng", CellKind.Number, x => x.Net)),
                ReportSections.Of("Dự kiến", d.Planned,
                    ("Tiền tệ", CellKind.Text, x => x.CurrencyCode),
                    ("Thu", CellKind.Number, x => x.PlannedInflow),
                    ("Chi", CellKind.Number, x => x.PlannedOutflow)),
            ]);

    public static TabularDocument Build(DebtAgingDto d) =>
        new("Tuổi nợ",
            [$"Tại ngày: {Day(d.AsOf)}", $"Tính các công nợ ở trạng thái: {string.Join(", ", d.CountedStatuses.Select(s => StatusLabels.Of(s)))}"],
            [
                ReportSections.Of("Tuổi nợ theo loại và tiền tệ", d.Rows,
                    ("Loại công nợ", CellKind.Text, x => x.Type switch { "Receivable" => "Phải thu", "Payable" => "Phải trả", _ => x.Type }),
                    ("Tiền tệ", CellKind.Text, x => x.CurrencyCode),
                    ("Chưa đến hạn", CellKind.Number, x => x.NotDue),
                    ("1–30", CellKind.Number, x => x.Days1To30),
                    ("31–60", CellKind.Number, x => x.Days31To60),
                    ("61–90", CellKind.Number, x => x.Days61To90),
                    ("> 90", CellKind.Number, x => x.Over90),
                    ("Tổng", CellKind.Number, x => x.Total)),
            ]);

    /// <summary>CSV cho báo cáo trước đây chưa có CSV: phần đầu của tài liệu (UTF-8 có BOM như các CSV khác).</summary>
    public static byte[] FirstSectionCsv(TabularDocument document)
    {
        var table = document.Sections[0].Table;
        return Csv.Write(new[] { table.Columns.Cast<string?>() }.Concat(table.Rows));
    }

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string At(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, EmsTime.Vietnam).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Dựng phần (bảng) của tài liệu báo cáo: cột tiếng Việt, kiểu ô, giá trị định dạng như tệp xuất danh sách.</summary>
internal static class ReportSections
{
    public static DocumentSection Of<T>(string title, IEnumerable<T> rows, params (string Header, CellKind Kind, Func<T, object?> Value)[] columns) =>
        new(title,
            new ExportTable(columns.Select(c => c.Header).ToList(),
                rows.Select(r => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(r), c.Kind)).ToList()).ToList()),
            columns.Select(c => c.Kind).ToList());
}
