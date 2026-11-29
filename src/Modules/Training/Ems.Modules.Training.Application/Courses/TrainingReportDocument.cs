using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Training.Contracts;

namespace Ems.Modules.Training.Application.Courses;

/// <summary>API-TRN-06 dạng xlsx/pdf/csv (quyết định 2026-11-23): chỉ tiêu đào tạo, khóa học theo trạng thái, chi phí theo tiền tệ.</summary>
public static class TrainingReportDocument
{
    public static TabularDocument Build(TrainingReportDto report)
    {
        var n = CellKind.Number;
        var summary = Section("Chỉ tiêu đào tạo", ["Chỉ tiêu", "Giá trị"], [CellKind.Text, n],
        [
            ["Ghi danh", report.Enrolled],
            ["Tham gia", report.Attended],
            ["Hoàn thành", report.Completed],
            ["Đạt", report.Passed],
            ["Chứng chỉ ghi nhận", report.CredentialsRecorded],
            ["Nhu cầu đang mở", report.OpenNeeds],
        ]);
        var courses = Section("Khóa học theo trạng thái", ["Trạng thái", "Số khóa học"], [CellKind.Text, n],
            report.CoursesByStatus.Select(c => new object?[] { StatusLabels.Of(c.Key), c.Count }));
        var costs = Section("Chi phí theo tiền tệ", ["Tiền tệ", "Dự toán", "Chi phí thực tế"], [CellKind.Text, n, n],
            report.Costs.Select(c => new object?[] { c.CurrencyCode, c.Budget, c.Actual }));

        return new TabularDocument("Báo cáo đào tạo",
        [
            $"Kỳ: {report.From:dd/MM/yyyy} – {report.To:dd/MM/yyyy}",
            $"Căn cứ: {report.Basis} · {ListExportValues.Format(report.GeneratedAt, CellKind.DateTime)}",
        ], [summary, courses, costs]);
    }

    /// <summary>CSV (trước đây chưa có): bảng chỉ tiêu – phần đầu của tài liệu.</summary>
    public static byte[] Csv(TabularDocument document) =>
        BuildingBlocks.Application.Imports.Csv.Write(new[] { document.Sections[0].Table.Columns.Cast<string?>() }.Concat(document.Sections[0].Table.Rows));

    private static DocumentSection Section(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IEnumerable<object?[]> rows) =>
        new(title, new ExportTable(columns, rows.Select(r => (IReadOnlyList<string?>)r.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList()).ToList()), kinds);
}
