using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Documents.Contracts;

namespace Ems.Modules.Documents.Application.Documents;

/// <summary>Báo cáo văn bản (API-DOC-06) dạng bảng cho xlsx/pdf (quyết định 2026-11-23): mỗi khối của màn hình một phần.</summary>
public static class DocumentReportDocument
{
    private static readonly IReadOnlyList<CellKind> LabelNumber = [CellKind.Text, CellKind.Number];

    public static TabularDocument Build(DocumentReportDto r)
    {
        var sections = new List<DocumentSection>
        {
            Table("Tổng hợp", ["Chỉ tiêu", "Giá trị"], LabelNumber,
            [
                ["Tổng văn bản", N(r.Total)],
                ["Chưa phân loại", N(r.Unclassified)],
                ["Đến hạn lưu trữ", N(r.RetentionDue)],
                ["Giao xử lý", N(r.Assignments)],
                ["Giao xử lý đã hoàn thành", N(r.AssignmentsDone)],
                ["Hoàn thành đúng hạn", N(r.AssignmentsDoneOnTime)],
                ["Giao xử lý quá hạn", N(r.AssignmentsOverdue)],
                ["Yêu cầu đọc", N(r.ReadRequirements)],
                ["Người phải đọc", N(r.ReadersRequired)],
                ["Người đã xác nhận đọc", N(r.ReadersConfirmed)],
            ]),
            Table("Tỉ lệ hoàn thành", ["Chỉ tiêu", "Đạt", "Tổng", "Tỉ lệ (%)"], [CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number],
            [
                Rate("Giao xử lý đã hoàn thành", r.AssignmentsDone, r.Assignments),
                Rate("Hoàn thành đúng hạn", r.AssignmentsDoneOnTime, r.AssignmentsDone),
                Rate("Đã xác nhận đọc", r.ReadersConfirmed, r.ReadersRequired),
            ]),
            Counts("Đơn vị quản lý", r.ByDepartment, n => n),
            Counts("Loại văn bản", r.ByType, n => n),
            Counts("Hướng", r.ByDirection, n => n switch
            {
                "Incoming" => "Văn bản đến",
                "Outgoing" => "Văn bản đi",
                "Internal" => "Nội bộ",
                _ => n,
            }),
            Counts("Trạng thái", r.ByStatus, n => StatusLabels.Of(n) ?? n),
            Counts("Độ khẩn", r.ByUrgency, n => n switch
            {
                "Normal" => "Thường",
                "Urgent" => "Khẩn",
                "Flash" => "Hỏa tốc",
                _ => n,
            }),
        };
        return new TabularDocument("Báo cáo văn bản",
        [
            $"Kỳ (ngày văn bản): {r.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} – {r.To.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            $"Cơ sở tính: {r.Basis}",
            $"Lập lúc: {ListExportValues.Format(r.GeneratedAt, CellKind.DateTime)}",
        ], sections);
    }

    private static IReadOnlyList<string?> Rate(string label, int part, int total) =>
        [label, N(part), N(total), total == 0 ? null : N(Math.Round(100m * part / total, 1))];

    private static DocumentSection Counts(string title, IReadOnlyList<DocumentReportCountDto> rows, Func<string, string> label) =>
        Table(title, [title, "Số văn bản"], LabelNumber, rows.Select(x => (IReadOnlyList<string?>)[label(x.Name), N(x.Count)]).ToList());

    private static string? N(object? value) => ListExportValues.Format(value, CellKind.Number);

    private static DocumentSection Table(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IReadOnlyList<IReadOnlyList<string?>> rows) =>
        new(title, new ExportTable(columns, rows), kinds);
}
