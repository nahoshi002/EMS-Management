using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.Asset.Contracts;

namespace Ems.Modules.Asset.Application.Reports;

// Báo cáo tải xlsx/pdf (quyết định 2026-11-23): cùng số liệu màn hình, mỗi khối một phần. JSON và CSV giữ nguyên.

/// <summary>Báo cáo thiết bị (API-AST-06) và giấy kiểm định (API-EQC-06) dạng tài liệu bảng.</summary>
public static class AssetReportDocument
{
    public static TabularDocument Build(EquipmentReportDto d, bool departmentFiltered = false)
    {
        var notes = new List<string> { $"Kỳ: {Day(d.From)} – {Day(d.To)}", $"Bảo trì đến hạn trước: {Day(d.DueBefore)}" };
        if (departmentFiltered) notes.Add("Chỉ thiết bị đơn vị được chọn đang giữ");
        return new TabularDocument("Báo cáo thiết bị", notes,
        [
            ReportSections.Summary("Tổng quan",
                ("Tổng thiết bị", d.TotalEquipment), ("Bảo trì đến hạn", d.MaintenanceDue.Count),
                ("Chi phí bảo trì trong kỳ", d.Costs.Sum(x => x.TotalCost))),
            ReportSections.Of("Thiết bị theo đơn vị và trạng thái", d.Statuses,
                ("Đơn vị", CellKind.Text, x => x.DepartmentId is null ? "(chưa bàn giao)" : Join(x.DepartmentCode, x.DepartmentName)),
                ("Vòng đời", CellKind.Text, x => StatusLabels.Of(x.LifecycleStatus)),
                ("Tình trạng kỹ thuật", CellKind.Text, x => StatusLabels.Of(x.TechnicalStatus)),
                ("Số thiết bị", CellKind.Number, x => x.Count)),
            ReportSections.Of("Chi phí bảo trì trong kỳ", d.Costs.OrderByDescending(x => x.TotalCost),
                ("Mã", CellKind.Text, x => x.EquipmentCode),
                ("Tên", CellKind.Text, x => x.EquipmentName),
                ("Số yêu cầu", CellKind.Number, x => x.Requests),
                ("Bảo trì định kỳ", CellKind.Number, x => x.PreventiveCost),
                ("Sửa chữa hỏng hóc", CellKind.Number, x => x.BreakdownCost),
                ("Tổng chi phí", CellKind.Number, x => x.TotalCost)),
            ReportSections.Of($"Bảo trì đến hạn trước {Day(d.DueBefore)}", d.MaintenanceDue,
                ("Mã", CellKind.Text, x => x.EquipmentCode),
                ("Tên", CellKind.Text, x => x.EquipmentName),
                ("Hạn", CellKind.Date, x => x.DueDate),
                ("Trạng thái", CellKind.Text, x => StatusLabels.Of(x.Status)),
                ("Quá hạn", CellKind.Text, x => x.Overdue)),
        ]);
    }

    public static TabularDocument Build(CertificateReportDto d, string? kind = null)
    {
        var notes = new List<string> { $"Kỳ hết hạn: {Day(d.From)} – {Day(d.To)}" };
        if (kind is not null) notes.Add($"Loại giấy: {Kind(kind)}");
        return new TabularDocument("Báo cáo giấy kiểm định / hiệu chuẩn", notes,
        [
            ReportSections.Of("Giấy sắp hết hạn", d.Expiring,
                ("Thiết bị", CellKind.Text, x => x.EquipmentCode),
                ("Loại giấy", CellKind.Text, x => Kind(x.Kind)),
                ("Số", CellKind.Text, x => x.Number),
                ("Hiệu lực đến", CellKind.DateTime, x => x.ValidUntilAt),
                ("Đã có kỳ sau", CellKind.Text, x => x.SuccessorId is not null),
                ("Trạng thái kỳ sau", CellKind.Text, x => StatusLabels.Of(x.SuccessorStatus)),
                ("Khoảng trống sau hết hạn", CellKind.Text, x => x.GapAfterExpiry)),
            ReportSections.Of("Giấy theo trạng thái", d.Statuses,
                ("Loại giấy", CellKind.Text, x => Kind(x.Kind)),
                ("Trạng thái giấy", CellKind.Text, x => StatusLabels.Of(x.LifecycleStatus)),
                ("Xác minh", CellKind.Text, x => StatusLabels.Of(x.VerificationStatus)),
                ("Kết luận kỹ thuật", CellKind.Text, x => StatusLabels.Of(x.AcceptanceResult)),
                ("Số giấy", CellKind.Number, x => x.Count)),
            ReportSections.Of("Thiết bị chưa cấu hình yêu cầu giấy", d.Unconfigured,
                ("Mã", CellKind.Text, x => x.EquipmentCode),
                ("Tên", CellKind.Text, x => x.EquipmentName)),
        ]);
    }

    private static string Kind(string kind) => kind switch
    {
        "Inspection" => "Kiểm định",
        "Calibration" => "Hiệu chuẩn",
        _ => kind,
    };

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? Join(string? code, string? name) => code is null ? name : name is null ? code : $"{code} – {name}";
}

/// <summary>Dựng phần (bảng) của tài liệu báo cáo: cột tiếng Việt, kiểu ô, giá trị định dạng như tệp xuất danh sách.</summary>
internal static class ReportSections
{
    public static DocumentSection Of<T>(string title, IEnumerable<T> rows, params (string Header, CellKind Kind, Func<T, object?> Value)[] columns) =>
        new(title,
            new ExportTable(columns.Select(c => c.Header).ToList(),
                rows.Select(r => (IReadOnlyList<string?>)columns.Select(c => ListExportValues.Format(c.Value(r), c.Kind)).ToList()).ToList()),
            columns.Select(c => c.Kind).ToList());

    /// <summary>Khối chỉ tiêu tổng hợp (ô số trên màn hình): bảng hai cột "Chỉ tiêu | Giá trị".</summary>
    public static DocumentSection Summary(string title, params (string Label, decimal Value)[] items) =>
        Of(title, items, ("Chỉ tiêu", CellKind.Text, x => x.Label), ("Giá trị", CellKind.Number, x => x.Value));
}
