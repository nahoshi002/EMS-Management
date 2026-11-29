using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Cases.Contracts;

namespace Ems.Modules.Cases.Application.Reports;

/// <summary>Báo cáo khiếu nại (API-CASE-06) dạng bảng cho xlsx/pdf (quyết định 2026-11-23): mỗi khối của màn hình một phần.</summary>
public static class CaseReportDocument
{
    private static readonly IReadOnlyList<CellKind> LabelNumber = [CellKind.Text, CellKind.Number];

    public static TabularDocument Build(CaseReportDto r)
    {
        var withSla = r.Received - r.WithoutSlaPolicy;
        var sections = new List<DocumentSection>
        {
            Table("Tổng hợp", ["Chỉ tiêu", "Giá trị"], LabelNumber,
            [
                ["Tiếp nhận", N(r.Received)],
                ["Đã đóng", N(r.Closed)],
                ["Mở lại", N(r.Reopened)],
                ["TB phản hồi (phút)", N(Round(r.AverageResponseMinutes, 0))],
                ["TB giải quyết (phút)", N(Round(r.AverageResolutionMinutes, 0))],
                ["Quá hạn đang mở", N(r.OpenOverdueNow)],
                ["Vi phạm hạn phản hồi", N(r.ResponseBreached)],
                ["Vi phạm hạn giải quyết", N(r.ResolutionBreachedByUnit)],
                ["Chờ người gửi (hồ sơ)", N(r.CasesWithWaiting)],
                ["Chờ người gửi (phút)", N(r.WaitingForRequesterMinutes)],
                ["Mức hài lòng TB", N(Round(r.AverageSatisfaction, 2))],
                ["Không có SLA", N(r.WithoutSlaPolicy)],
            ]),
            Table("Tỉ lệ đúng hạn SLA", ["Chỉ tiêu", "Đạt", "Tổng", "Tỉ lệ (%)"], [CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number],
            [
                ["Phản hồi đúng hạn / hồ sơ có SLA", N(withSla - r.ResponseBreached), N(withSla),
                    withSla <= 0 ? null : N(Math.Round(100m * (withSla - r.ResponseBreached) / withSla, 1))],
            ]),
            Counts("Nhóm nguyên nhân", "Nhóm nguyên nhân", r.ByCause, k => k),
            Counts("Loại", "Loại", r.ByType, k => k),
            Counts("Ưu tiên", "Ưu tiên", r.ByPriority, k => k),
            Counts("Trạng thái", "Trạng thái", r.ByStatus, k => StatusLabels.Of(k) ?? k),
            Counts("Mức hài lòng (1–5)", "Mức hài lòng", r.SatisfactionDistribution.OrderBy(x => x.Key, StringComparer.Ordinal).ToList(), k => $"{k} sao"),
        };
        return new TabularDocument("Báo cáo khiếu nại",
        [
            $"Kỳ: {r.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} – {r.To.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            $"Cơ sở tính: {r.Basis}",
            $"Lập lúc: {ListExportValues.Format(r.GeneratedAt, CellKind.DateTime)}",
        ], sections);
    }

    private static double? Round(double? value, int digits) => value is { } v ? Math.Round(v, digits) : null;

    private static DocumentSection Counts(string title, string header, IReadOnlyList<CaseCountDto> rows, Func<string, string> label) =>
        Table(title, [header, "Số hồ sơ"], LabelNumber, rows.Select(x => (IReadOnlyList<string?>)[label(x.Key), N(x.Count)]).ToList());

    private static string? N(object? value) => ListExportValues.Format(value, CellKind.Number);

    private static DocumentSection Table(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IReadOnlyList<IReadOnlyList<string?>> rows) =>
        new(title, new ExportTable(columns, rows), kinds);
}
