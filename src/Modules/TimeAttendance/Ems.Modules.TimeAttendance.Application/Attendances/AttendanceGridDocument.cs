using System.Globalization;
using Ems.BuildingBlocks.Application.Exports;
using Ems.Modules.TimeAttendance.Contracts;

namespace Ems.Modules.TimeAttendance.Application.Attendances;

/// <summary>
/// Tệp bảng công dạng lưới (2026-12-11, chỉ hiển thị – FR-TIME-003 không đổi): mỗi dòng một nhân viên, mỗi cột một ngày của kỳ, ô ghi ký hiệu như màn hình
/// (đủ công ghi X vì phông chữ văn bản hành chính không có dấu ✓ – màn hình vẫn hiện ✓; M muộn/về sớm, T thiếu lượt, V vắng, P nghỉ phép, NT công
/// nhập tay); cuối dòng cộng giờ công, làm thêm và số ngày theo ký hiệu.
/// Bảng biểu trong tệp giữ tiếng Việt (ADR-0013).
/// </summary>
public static class AttendanceGridDocument
{
    /// <summary>Thứ tự ký hiệu ở cột tổng cuối dòng và chú thích.</summary>
    public static readonly IReadOnlyList<(string Key, string Symbol, string Name)> Symbols =
    [
        ("Present", "X", "Đủ công"),
        ("Late_Or_Early", "M", "Muộn / về sớm"),
        ("Incomplete", "T", "Thiếu lượt"),
        ("Absent", "V", "Vắng"),
        ("Leave", "P", "Nghỉ phép"),
        ("Manual", "NT", "Công nhập tay"),
    ];

    /// <summary>Công nhập tay (kể cả nháp) luôn là NT; còn lại theo trạng thái ngày công – giống màn hình web.</summary>
    public static string KeyOf(AttendanceListItemDto day) =>
        day.Origin == AttendanceOrigin.Manual || day.Status == "Draft" ? "Manual" : day.Status;

    /// <summary>
    /// Ngày tạm tính (chưa thuộc kỳ đã tính) thêm dấu * sau ký hiệu. Chốt 2026-12-11: ngày chỉ có ca làm thêm ghi LT; ngày có thêm ca làm thêm/trực
    /// thêm dấu + sau ký hiệu.
    /// </summary>
    public static string SymbolOf(AttendanceListItemDto day)
    {
        var key = KeyOf(day);
        var symbol = day.OvertimeOnly && key != "Manual" ? "LT" : (Symbols.FirstOrDefault(s => s.Key == key).Symbol ?? "?");
        return symbol + (!day.OvertimeOnly && day.ExtraShiftCodes is not null ? "+" : "") + (day.Provisional ? "*" : "");
    }

    private static IReadOnlyList<DateOnly> Days(AttendanceGridDto grid)
    {
        var days = new List<DateOnly>();
        for (var d = grid.StartDate; d <= grid.EndDate; d = d.AddDays(1)) days.Add(d);
        return days;
    }

    private static string Hours(int minutes) => (minutes / 60m).ToString("0.##", CultureInfo.InvariantCulture);

    private static IReadOnlyList<string> Header(IReadOnlyList<DateOnly> days) =>
        ["Mã NV", "Họ tên", .. days.Select(d => d.ToString("dd", CultureInfo.InvariantCulture)), "Giờ công", "Làm thêm (giờ)", "Trực (buổi)",
            "Trực (giờ)", .. Symbols.Select(s => s.Symbol)];

    private static IReadOnlyList<string?> Row(AttendanceGridRowDto row, IReadOnlyList<DateOnly> days)
    {
        var byDate = row.Days.GroupBy(d => d.WorkDate).ToDictionary(g => g.Key, g => g.First());
        var counts = row.Days.GroupBy(KeyOf).ToDictionary(g => g.Key, g => g.Count());
        return
        [
            row.EmployeeCode, row.EmployeeName,
            .. days.Select(d => byDate.TryGetValue(d, out var day) ? SymbolOf(day) : ""),
            Hours(row.WorkedMinutes), Hours(row.OvertimeMinutes), row.DutyCount.ToString(CultureInfo.InvariantCulture), Hours(row.DutyMinutes),
            .. Symbols.Select(s => counts.GetValueOrDefault(s.Key).ToString(CultureInfo.InvariantCulture)),
        ];
    }

    public static TabularDocument Build(AttendanceGridDto grid)
    {
        var days = Days(grid);
        var columns = Header(days);
        var kinds = columns.Select((_, i) => i >= 2 + days.Count ? CellKind.Number : CellKind.Text).ToList();
        var rows = grid.Rows.Select(r => Row(r, days)).ToList();
        return new TabularDocument("Bảng công dạng lưới",
            [
                .. grid.PeriodCode is { } code ? [$"Kỳ công: {code}"] : Array.Empty<string>(),
                $"Từ ngày {grid.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} đến ngày {grid.EndDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
                "Ký hiệu: " + string.Join("; ", Symbols.Select(s => $"{s.Symbol} = {s.Name}")) + "; LT = chỉ có ca làm thêm; dấu + = có thêm ca làm thêm/trực; ô trống = không có ca",
                "Cột ngày ghi số ngày trong tháng; các cột ký hiệu cuối dòng = số ngày theo ký hiệu",
                .. grid.Rows.Any(r => r.Days.Any(d => d.Provisional))
                    ? ["Dấu * = tạm tính: ngày chưa thuộc kỳ công đã tính, chỉ để xem, chưa chốt và chưa vào lương"] : Array.Empty<string>(),
            ],
            [new DocumentSection("Bảng công theo ngày", new ExportTable(columns, rows), kinds)]);
    }

    public static byte[] Csv(AttendanceGridDto grid)
    {
        var days = Days(grid);
        return Ems.BuildingBlocks.Application.Imports.Csv.Write(
            new[] { Header(days).ToArray() }.Concat(grid.Rows.Select(r => Row(r, days).Select(v => v ?? "").ToArray())));
    }
}
