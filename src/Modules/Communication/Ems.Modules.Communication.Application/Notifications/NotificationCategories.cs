namespace Ems.Modules.Communication.Application.Notifications;

/// <summary>
/// Nhóm thông báo để người dùng phân biệt nhanh (yêu cầu giao diện 2026-11-22) – suy ra từ loại hồ sơ nguồn (Notification_Source_Type),
/// không thêm cột. Loại nguồn mới chưa khai báo ở đây rơi vào <see cref="Other"/>.
/// </summary>
public static class NotificationCategories
{
    public const string Case = "Case";
    public const string Document = "Document";
    public const string Personnel = "Personnel";
    public const string Schedule = "Schedule";
    public const string Equipment = "Equipment";
    public const string Other = "Other";

    /// <summary>Thứ tự hiển thị cố định của các nhóm.</summary>
    public static readonly IReadOnlyList<string> All = [Case, Document, Personnel, Schedule, Equipment, Other];

    private static readonly Dictionary<string, string[]> SourceTypes = new()
    {
        [Case] = ["Case", "Portal_Case", "Customer", "Care_Program"],
        [Document] = ["Document"],
        [Personnel] = ["Employee", "Employee_Credential", "Employee_Probation", "Employee_Contract", "Employee_Decision", "Employee_Evaluation",
            "Employee_Change_Request", "Training_Course", "Training_Enrollment"],
        [Schedule] = ["Roster", "Shift_Swap_Request", "Time_Clock_Device", "Attendance", "Attendance_Adjustment", "Leave_Request",
            "Leave_Request_Cancellation"],
        [Equipment] = ["Equipment", "Equipment_Certificate", "Equipment_Disposal"],
    };

    private static readonly Dictionary<string, string> BySource = SourceTypes
        .SelectMany(kv => kv.Value.Select(s => (Source: s, Category: kv.Key)))
        .ToDictionary(x => x.Source, x => x.Category, StringComparer.Ordinal);

    /// <summary>Mọi loại nguồn đã khai báo (dùng để lọc nhóm <see cref="Other"/>).</summary>
    public static IReadOnlyCollection<string> KnownSourceTypes => BySource.Keys;

    public static string Of(string sourceType) => BySource.GetValueOrDefault(sourceType, Other);

    public static bool IsValid(string category) => All.Contains(category, StringComparer.Ordinal);

    /// <summary>Các loại nguồn của một nhóm (rỗng với <see cref="Other"/> – nhóm đó lọc bằng "không thuộc nhóm nào").</summary>
    public static IReadOnlyCollection<string> SourcesOf(string category) => SourceTypes.GetValueOrDefault(category, []);
}
