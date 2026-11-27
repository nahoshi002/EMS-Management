using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Customers.Contracts;

namespace Ems.Modules.Customers.Application.Reports;

/// <summary>Báo cáo khách hàng (API-CRM-06) dạng bảng cho xlsx/pdf (quyết định 2026-11-23): mỗi khối của màn hình một phần.</summary>
public static class CustomerReportDocument
{
    private static readonly IReadOnlyList<CellKind> LabelNumber = [CellKind.Text, CellKind.Number];

    public static TabularDocument Build(CustomerReportDto r)
    {
        var notes = new List<string>
        {
            $"Kỳ: {r.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} – {r.To.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            $"Cơ sở tính: {r.CustomerBasis} ({r.CustomersInBasis})",
        };
        if (!string.IsNullOrWhiteSpace(r.AmountNote)) notes.Add(r.AmountNote);
        notes.Add($"Lập lúc: {ListExportValues.Format(r.GeneratedAt, CellKind.DateTime)}");

        var sections = new List<DocumentSection>
        {
            Table("Tổng hợp", ["Chỉ tiêu", "Giá trị"], LabelNumber,
            [
                ["Khách hàng trong cơ sở tính", N(r.CustomersInBasis)],
                ["Khách hàng mới", N(r.NewCustomers)],
                ["Đang hoạt động", N(r.ActiveCustomers)],
                ["Giữ chân", N(r.RetainedCustomers)],
                ["Cơ hội mở", N(r.OpenOpportunities)],
                ["Giá trị cơ hội mở (dự kiến)", N(r.OpenExpectedAmount)],
                ["Giá trị có trọng số", N(r.WeightedExpectedAmount)],
                ["Thắng", N(r.WonOpportunities)],
                ["Giá trị thắng (dự kiến)", N(r.WonExpectedAmount)],
                ["Thua", N(r.LostOpportunities)],
                ["Tương tác", N(r.Interactions)],
                ["Lịch chăm sóc đến hạn", N(r.CareTasksDue)],
                ["Hoàn thành đúng hạn", N(r.CareTasksDoneOnTime)],
                ["Quá hạn", N(r.CareTasksOverdue)],
                ["Khảo sát đã mời", N(r.Surveys.Invited)],
                ["Khảo sát đã trả lời", N(r.Surveys.Answered)],
                ["Điểm hài lòng TB", N(r.Surveys.AverageScore)],
            ]),
            Table("Các tỉ lệ chính", ["Chỉ tiêu", "Đạt", "Tổng", "Tỉ lệ (%)"], [CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number],
            [
                Rate("Chăm sóc xong đúng hạn / đến hạn", r.CareTasksDoneOnTime, r.CareTasksDue),
                Rate("Cơ hội thắng / đã kết thúc", r.WonOpportunities, r.WonOpportunities + r.LostOpportunities),
                Rate("Khảo sát đã trả lời / đã mời", r.Surveys.Answered, r.Surveys.Invited),
            ]),
        };
        if (r.CollectedFromFinance is { } collected)
            sections.Add(Table("Đã thu (FIN)", ["Tiền tệ", "Số tiền"], LabelNumber,
                collected.Select(a => (IReadOnlyList<string?>)[a.CurrencyCode, N(a.Amount)]).ToList()));
        sections.Add(Table("Giai đoạn", ["Giai đoạn", "Số cơ hội"], LabelNumber,
            r.OpportunitiesByStage.Select(x => (IReadOnlyList<string?>)[StatusLabels.Of(x.Key), N(x.Value)]).ToList()));
        sections.Add(Table("Hình thức tương tác", ["Hình thức", "Số tương tác"], LabelNumber,
            r.InteractionsByType.Select(x => (IReadOnlyList<string?>)[InteractionType(x.Key), N(x.Value)]).ToList()));
        sections.Add(Table("Điểm khảo sát", ["Điểm", "Số phản hồi"], LabelNumber,
            r.Surveys.ByScore.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => (IReadOnlyList<string?>)[$"{x.Key} sao", N(x.Value)]).ToList()));

        return new TabularDocument("Báo cáo khách hàng", notes, sections);
    }

    private static string InteractionType(string key) => key switch
    {
        "Call" => "Gọi điện",
        "Meeting" => "Gặp mặt",
        "Email" => "Email",
        "Survey" => "Khảo sát",
        _ => key,
    };

    private static IReadOnlyList<string?> Rate(string label, int part, int total) =>
        [label, N(part), N(total), total == 0 ? null : N(Math.Round(100m * part / total, 1))];

    private static string? N(object? value) => ListExportValues.Format(value, CellKind.Number);

    private static DocumentSection Table(string title, IReadOnlyList<string> columns, IReadOnlyList<CellKind> kinds, IReadOnlyList<IReadOnlyList<string?>> rows) =>
        new(title, new ExportTable(columns, rows), kinds);
}
