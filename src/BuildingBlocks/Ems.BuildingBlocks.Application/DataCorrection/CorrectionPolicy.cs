namespace Ems.BuildingBlocks.Application.DataCorrection;

/// <summary>
/// Giới hạn của công cụ vượt quyền (chốt 2026-11-28) – khai báo một chỗ, có test:
/// <list type="bullet">
/// <item>Bảng ẩn hẳn: nhật ký kiểm toán, Outbox, mật khẩu băm.</item>
/// <item>Trường ẩn: trường nội bộ trong sổ mở rộng (khóa kho tệp…) và mọi cột chứa Password/Token/Secret/Storage_Key/File_Key/Protected.</item>
/// <item>Bảng chỉ xem: bảng chỉ thêm (AGENTS quy tắc 10), bảng không có Row_Version, cấu hình hệ thống (sửa ở màn riêng – có mã hóa).</item>
/// <item>Bảng/trường nhạy cảm: vẫn cần quyền riêng của phân hệ (lương, hồ sơ hạn chế, số định danh – AC12).</item>
/// <item>Tự bảo vệ: không sửa tài khoản, vai trò, ủy quyền của chính mình hay quyền của vai trò mình đang giữ.</item>
/// </list>
/// </summary>
public static class CorrectionPolicy
{
    public static readonly IReadOnlySet<string> HiddenTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Platform.Audit_Log", "Communication.Outbox_Event", "Platform.Outbox_Event", "Security.User_Credential",
    };

    private static readonly string[] SecretMarkers = ["Password", "Token", "Secret", "Storage_Key", "File_Key", "Protected"];

    public static readonly IReadOnlyDictionary<string, string> ManagedElsewhere = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Platform.System_Setting"] = "Cấu hình hệ thống sửa ở màn Cấu hình hệ thống (giá trị bí mật được mã hóa).",
    };

    /// <summary>Quyền phân hệ cần có thêm để XEM cả bảng qua công cụ (dữ liệu nhạy cảm – BR-IAM-02, AC12).</summary>
    public static string? TablePermission(string schema, string table) => (schema, table) switch
    {
        ("Payroll", _) => "PAY.PayrollLine.Read",
        ("Service", _) => "CASE.Case.ReadRestricted",
        ("Risk", var t) when t.Contains("Incident", StringComparison.OrdinalIgnoreCase) => "RSK.Incident.ReadRestricted",
        ("Human_Resource", "Employee_Decision") => "HR.EmployeeDecision.ReadRestricted",
        ("Project", "Project_Labor_Rate") => "PRJ.LaborRate.Manage",
        _ => null,
    };

    public static bool IsSecretColumn(string column, CatalogField? catalog) =>
        catalog?.Internal == true || SecretMarkers.Any(m => column.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lý do không cho người dùng hiện tại sửa dòng này (null = được sửa).</summary>
    /// <param name="values">Giá trị hiện tại của dòng theo tên cột.</param>
    /// <param name="myRoleIds">Các vai trò đang hiệu lực của người dùng hiện tại.</param>
    public static string? SelfProtection(string schema, string table, Guid id, IReadOnlyDictionary<string, string?> values, Guid me,
        IReadOnlySet<Guid> myRoleIds)
    {
        if (!string.Equals(schema, "Security", StringComparison.OrdinalIgnoreCase)) return null;
        bool Is(string column, Guid value) => values.TryGetValue(column, out var v) && Guid.TryParse(v, out var g) && g == value;
        bool HoldsRole(string column) => values.TryGetValue(column, out var v) && Guid.TryParse(v, out var g) && myRoleIds.Contains(g);

        var own = table switch
        {
            "User" => id == me,
            "User_Role" => Is("User_ID", me) || HoldsRole("Role_ID"),
            "Delegation" => Is("From_User_ID", me) || Is("To_User_ID", me),
            "Role" => myRoleIds.Contains(id),
            "Role_Permission" => HoldsRole("Role_ID"),
            _ => false,
        };
        return own
            ? "Không dùng công cụ vượt quyền để sửa tài khoản, vai trò, ủy quyền của chính mình hoặc quyền của vai trò mình đang giữ – nhờ quản trị khác."
            : null;
    }
}
