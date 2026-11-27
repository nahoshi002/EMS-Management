using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Payroll.Contracts;

namespace Ems.Modules.Payroll.Application.Periods;

// Báo cáo tải xlsx/pdf (quyết định 2026-11-23): cùng số liệu với CSV. JSON và CSV giữ nguyên.

/// <summary>Quỹ lương theo đơn vị (API-PAY-06, FR-PAY-008) dạng tài liệu bảng.</summary>
public static class PayrollReportDocument
{
    public static TabularDocument Build(PayrollReportDto d) =>
        new("Quỹ lương theo đơn vị",
            [$"Bảng lương: {d.Code}", $"Trạng thái: {StatusLabels.Of(d.Status)}"],
            [
                Section("Tổng quan", new[]
                    {
                        ("Số nhân viên", (decimal)d.Employees), ("Tổng thu nhập", d.Gross), ("Khấu trừ", d.Deductions), ("Thực lĩnh", d.Net),
                    },
                    ("Chỉ tiêu", CellKind.Text, x => x.Item1), ("Giá trị", CellKind.Number, x => x.Item2)),
                Section("Theo đơn vị", d.Departments,
                    ("Đơn vị", CellKind.Text, x => x.DepartmentCode is null ? "(không xác định)"
                        : x.DepartmentName is null ? x.DepartmentCode : $"{x.DepartmentCode} – {x.DepartmentName}"),
                    ("Số nhân viên", CellKind.Number, x => x.Employees),
                    ("Tổng thu nhập", CellKind.Number, x => x.Gross),
                    ("Khấu trừ", CellKind.Number, x => x.Deductions),
                    ("Thực lĩnh", CellKind.Number, x => x.Net)),
            ]);

    private static DocumentSection Section<T>(string title, IEnumerable<T> rows, params (string Header, CellKind Kind, Func<T, object?> Value)[] columns) =>
        new(title,
            new ExportTable(columns.Select(c => c.Header).ToList(),
                rows.Select(r => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(r), c.Kind)).ToList()).ToList()),
            columns.Select(c => c.Kind).ToList());
}
