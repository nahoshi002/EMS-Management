using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Communication.Contracts;

namespace Ems.Modules.Communication.Application.Reports;

/// <summary>
/// Báo cáo email (API-EML-06) dạng bảng cho xlsx/pdf (quyết định 2026-11-23): đợt gửi theo trạng thái, thư theo trạng thái, thư chờ đối soát – cùng ba phần
/// với CSV (Section=Campaigns|Messages|Unknown).
/// </summary>
public static class EmailReportDocument
{
    private static readonly IReadOnlyList<CellKind> LabelNumber = [CellKind.Text, CellKind.Number];

    public static TabularDocument Build(EmailReportDto r) => new("Báo cáo email",
        [
            // Kỳ [From, To): đợt tạo từ From đến trước To.
            $"Kỳ (ngày tạo đợt): {r.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} – {r.To.AddDays(-1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            "Thư chờ đối soát: mọi kỳ, trong phạm vi quyền xem đợt gửi",
        ],
        [
            new DocumentSection("Đợt gửi theo trạng thái", new ExportTable(["Trạng thái", "Số đợt"],
                r.Campaigns.Select(c => (IReadOnlyList<string?>)[StatusLabels.Of(c.Status), N(c.Count)]).ToList()), LabelNumber),
            new DocumentSection("Thư theo trạng thái", new ExportTable(["Trạng thái", "Số thư"],
                r.Messages.Select(m => (IReadOnlyList<string?>)[StatusLabels.Of(m.Status), N(m.Count)]).ToList()), LabelNumber),
            new DocumentSection("Thư chờ đối soát", new ExportTable(["Người nhận", "Tiêu đề", "Lần thử cuối"],
                    r.NeedsReconciliation.Select(u => (IReadOnlyList<string?>)[u.Address, u.Subject, ListExportValues.Format(u.LastAttemptAt, CellKind.DateTime)]).ToList()),
                [CellKind.Text, CellKind.Text, CellKind.DateTime]),
        ]);

    private static string? N(object? value) => ListExportValues.Format(value, CellKind.Number);
}
