using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Purchase.Contracts;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Purchase.Application.Invoices;

// Báo cáo tải xlsx/pdf (quyết định 2026-11-23): cùng số liệu với CSV, thêm dòng hàng và đề nghị chi. JSON và CSV giữ nguyên.

/// <summary>Báo cáo mua sắm (API-PUR-06: tiến độ, cam kết, giá mua; truy từ nhu cầu tới thanh toán) dạng tài liệu bảng.</summary>
public static class PurchaseReportDocument
{
    public static TabularDocument Build(PurchaseReportDto d) =>
        new("Báo cáo mua sắm",
            [
                $"Số liệu tại: {TimeZoneInfo.ConvertTime(d.AsOf, EmsTime.Vietnam).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}",
                $"Tính các chứng từ ở trạng thái: {string.Join(", ", d.CountedStatuses.Select(s => StatusLabels.Of(s)))}",
            ],
            [
                Section("Tiến độ đơn mua", d.Rows,
                    ("Nhu cầu mua", CellKind.Text, x => x.RequestNumber),
                    ("Đơn mua", CellKind.Text, x => x.OrderNumber),
                    ("Phiên bản", CellKind.Number, x => x.VersionNumber),
                    ("Trạng thái", CellKind.Text, x => StatusLabels.Of(x.OrderStatus)),
                    ("Nhà cung cấp", CellKind.Text, x => x.SupplierName),
                    ("Tiền tệ", CellKind.Text, x => x.CurrencyCode),
                    ("Tổng dự toán", CellKind.Number, x => x.RequestEstimatedTotal),
                    ("Tổng đơn", CellKind.Number, x => x.OrderedAmount),
                    ("Đã nhận/nghiệm thu", CellKind.Number, x => x.ReceivedAmount),
                    ("Đã lập hóa đơn", CellKind.Number, x => x.InvoicedAmount),
                    ("Đề nghị chi", CellKind.Number, x => x.PayableAmount),
                    ("Đã thanh toán", CellKind.Number, x => x.PaidAmount)),
                Section("Dòng hàng", d.Rows.SelectMany(r => r.Lines.Select(l => (r.OrderNumber, r.VersionNumber, Line: l))),
                    ("Đơn mua", CellKind.Text, x => $"{x.OrderNumber} v{x.VersionNumber}"),
                    ("Mô tả", CellKind.Text, x => x.Line.Description),
                    ("Số lượng", CellKind.Number, x => x.Line.Quantity),
                    ("Đơn giá", CellKind.Number, x => x.Line.UnitPrice),
                    ("Số lượng đã nhận", CellKind.Number, x => x.Line.AcceptedQuantity),
                    ("Giá trị nghiệm thu", CellKind.Number, x => x.Line.AcceptedServiceAmount)),
                Section("Đề nghị chi", d.Rows.SelectMany(r => r.Payables.Select(p => (r.OrderNumber, r.VersionNumber, Payable: p))),
                    ("Đơn mua", CellKind.Text, x => $"{x.OrderNumber} v{x.VersionNumber}"),
                    ("Số tiền", CellKind.Number, x => x.Payable.Amount),
                    ("Trạng thái", CellKind.Text, x => StatusLabels.Of(x.Payable.Status)),
                    ("Đã thanh toán", CellKind.Number, x => x.Payable.PaidAmount)),
            ]);

    private static DocumentSection Section<T>(string title, IEnumerable<T> rows, params (string Header, CellKind Kind, Func<T, object?> Value)[] columns) =>
        new(title,
            new ExportTable(columns.Select(c => c.Header).ToList(),
                rows.Select(r => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(r), c.Kind)).ToList()).ToList()),
            columns.Select(c => c.Kind).ToList());
}
