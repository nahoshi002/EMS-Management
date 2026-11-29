namespace Ems.Modules.TimeAttendance.Application.Leaves;

/// <summary>
/// Tên tiếng Việt của các mã loại nghỉ mặc định (Attendance:LeaveTypes) cho tệp xuất – mã do bệnh viện tự cấu hình thêm thì giữ nguyên mã.
/// Cùng bảng với web (vi.time.leaveTypes).
/// </summary>
public static class LeaveTypeNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Annual"] = "Phép năm",
        ["Sick"] = "Nghỉ ốm",
        ["Unpaid"] = "Nghỉ không lương",
    };

    public static string Of(string code) => Names.TryGetValue(code, out var name) ? name : code;
}
