using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Inventory.Contracts;
using Ems.SharedKernel.Time;

namespace Ems.Modules.Inventory.Application.Reports;

// Báo cáo tải xlsx/pdf (quyết định 2026-11-23): cùng số liệu với CSV, mỗi phần (Section) một bảng. JSON và CSV giữ nguyên.

/// <summary>Nhập xuất tồn và tiêu hao theo đơn vị (API-INV-06) dạng tài liệu bảng.</summary>
public static class StockReportDocument
{
    /// <param name="departmentNames">Tên đơn vị (tra qua bộ tra tên của tệp xuất); thiếu → giữ mã.</param>
    /// <param name="warehouse">Kho đang lọc (tên hiển thị) hoặc null = mọi kho trong phạm vi.</param>
    public static TabularDocument Build(StockReportDto d, IReadOnlyDictionary<Guid, string>? departmentNames = null, string? warehouse = null)
    {
        var notes = new List<string>
        {
            $"Kỳ: {Day(d.From)} – {Day(d.To)}",
            $"Số liệu tại: {TimeZoneInfo.ConvertTime(d.AsOf, EmsTime.Vietnam).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}",
            $"Kho: {warehouse ?? "Tất cả kho trong phạm vi"}",
        };
        return new TabularDocument("Nhập xuất tồn", notes,
        [
            ReportSections.Of("Nhập xuất tồn", d.Rows,
                ("Kho", CellKind.Text, x => x.WarehouseCode),
                ("Vật tư", CellKind.Text, x => x.ItemCode),
                ("Đơn vị cơ sở", CellKind.Text, x => x.BaseUnit),
                ("Tồn đầu", CellKind.Number, x => x.Opening),
                ("Nhập", CellKind.Number, x => x.Inbound),
                ("Xuất", CellKind.Number, x => x.Outbound),
                ("Tồn cuối", CellKind.Number, x => x.Closing),
                ("Giá trị nhập", CellKind.Number, x => x.InboundValue),
                ("Tồn hiện tại", CellKind.Number, x => x.CurrentPhysical)),
            ReportSections.Of("Tiêu hao theo đơn vị", d.Consumption,
                ("Đơn vị", CellKind.Text, x => x.DepartmentId is not { } id ? "(không gắn đơn vị)"
                    : departmentNames is not null && departmentNames.TryGetValue(id, out var name) ? name : id.ToString()),
                ("Vật tư", CellKind.Text, x => x.ItemCode),
                ("Đơn vị cơ sở", CellKind.Text, x => x.BaseUnit),
                ("Đã xuất", CellKind.Number, x => x.Issued),
                ("Hoàn trả", CellKind.Number, x => x.Returned),
                ("Tiêu hao", CellKind.Number, x => x.Net)),
        ]);
    }

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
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
