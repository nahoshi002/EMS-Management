using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.TimeAttendance.Contracts;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

/// <summary>API-TIME-06 dạng bảng cho tệp xlsx/pdf (quyết định 2026-11-23): bảng công tổng hợp theo nhân viên của một phiên bản kỳ.</summary>
public static class AttendanceReportDocument
{
    public static TabularDocument Build(AttendanceReportDto report)
    {
        var kinds = new[]
        {
            CellKind.Text, CellKind.Text, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number,
            CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number, CellKind.Number,
        };
        var columns = new[]
        {
            "Mã nhân viên", "Họ tên", "Số ngày", StatusLabels.Of("Present")!, StatusLabels.Of("Late_Or_Early")!, StatusLabels.Of("Incomplete")!,
            StatusLabels.Of("Absent")!, StatusLabels.Of("Leave")!, "Giờ công (phút)", "Làm thêm đã duyệt (phút)", "Đi muộn (phút)", "Về sớm (phút)",
            "Ngoài ca (phút)",
        };
        var rows = report.Employees.Select(e => Cells(kinds,
            e.EmployeeCode, e.EmployeeName, e.Days, e.Present, e.LateOrEarly, e.Incomplete, e.Absent, e.Leave, e.WorkedMinutes,
            e.ApprovedOvertimeMinutes, e.LateMinutes, e.EarlyMinutes, e.OutsideShiftMinutes)).ToList();

        return new TabularDocument("Bảng công tổng hợp",
            [
                $"Kỳ công: {report.Code} – phiên bản {report.VersionNumber}",
                $"Kỳ: {Day(report.StartDate)} – {Day(report.EndDate)}",
                $"Trạng thái kỳ: {StatusLabels.Of(report.Status)}",
            ],
            [new DocumentSection("Bảng công theo nhân viên", new ExportTable(columns, rows), kinds)]);
    }

    private static string Day(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string?> Cells(IReadOnlyList<CellKind> kinds, params object?[] values) =>
        values.Select((v, i) => ListExportValues.Format(v, kinds[i])).ToList();
}
