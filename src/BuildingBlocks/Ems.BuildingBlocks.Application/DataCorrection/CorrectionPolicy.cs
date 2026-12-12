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

    /// <summary>
    /// Chốt bảo mật 2026-12-06: công cụ vượt quyền không sửa cột trạng thái (đổi trạng thái chỉ qua máy trạng thái – AGENTS quy tắc 3) và cột số
    /// (số tiền, số lượng – quy tắc lương/kho/chứng từ); các cột này chỉ xem. Sửa bằng hồ sơ điều chỉnh của phân hệ.
    /// </summary>
    public static bool IsProtectedColumn(CorrectionField field) =>
        field.Kind == CorrectionKinds.Decimal
        || field.Column.Equals("Status", StringComparison.OrdinalIgnoreCase)
        || field.Column.EndsWith("_Status", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Quyền phân hệ cần có để XEM một bảng qua công cụ khi bảng không có quyền nhạy cảm riêng (chốt bảo mật 2026-12-06: mọi bảng phải có quyền riêng):
    /// quyền đọc của chính thực thể (vd HR.Employee_Contract → HR.EmployeeContract.Read), không có thì của thực thể cha theo tiền tố tên bảng
    /// (Employee_Contract → HR.Employee.Read). Không tìm được quyền nào → null (bảng bị chặn).
    /// </summary>
    public static string? DerivedTablePermission(string module, string table, IReadOnlySet<string> knownCodes, string? key = null)
    {
        if (key is not null && ReadPermissionOverrides.TryGetValue(key, out var mapped)) return mapped;
        var parts = table.Split('_', StringSplitOptions.RemoveEmptyEntries);
        for (var k = parts.Length; k >= 1; k--)
        {
            // Quyền đọc trước; danh mục chỉ có quyền quản lý (vd CER.CredentialType.Manage) thì dùng quyền đó.
            foreach (var action in new[] { "Read", "Manage" })
            {
                var code = $"{module}.{string.Concat(parts.Take(k))}.{action}";
                if (knownCodes.Contains(code)) return code;
            }
        }
        return null;
    }

    /// <summary>Bảng không suy được quyền theo tên (tên bảng khác tên quyền) – khai báo tay, có test phủ mọi bảng.</summary>
    public static readonly IReadOnlyDictionary<string, string> ReadPermissionOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Human_Resource.Onboarding_Task"] = "HR.Employee.Read",
        ["Human_Resource.Offboarding_Closure"] = "HR.OffboardingTask.Read",
        ["Organization.Organization_Change_Plan"] = "ORG.Department.Read",
        ["Security.Session_Revocation"] = "IAM.User.Read",
        ["Organization.Company"] = "ORG.Company.Update",
        ["Platform.Signing_Request"] = "SYS.Setting.Manage",
        ["Platform.System_Setting"] = "SYS.Setting.Read",
        ["Platform.Translation"] = "SYS.Language.Manage",
        ["Platform.Workflow_Policy"] = "SYS.WorkflowDefinition.Read",
        ["Platform.Workflow_Version"] = "SYS.WorkflowDefinition.Read",
        ["Platform.Workflow_Task"] = "SYS.WorkflowInstance.Read",
        ["Asset.Maintenance_Request"] = "AST.Equipment.Read",
        ["Asset.Equipment_Eligibility_Log"] = "EQC.EquipmentCertificate.Read",
        ["Customer.Interaction"] = "CRM.Customer.Read",
        ["Customer.Survey_Invitation"] = "CRM.Customer.Read",
        ["Communication.Email_Attempt"] = "EML.EmailMessage.Read",
        ["Communication.Email_Recipient"] = "EML.EmailCampaign.Read",
        ["Communication.Mobile_Device"] = "IAM.User.Read",
        ["Communication.Notification"] = "EML.ChannelMessage.Read",
        ["Communication.Zalo_OA_Connection"] = "EML.ZaloOa.Manage",
        ["Communication.Zalo_OA_Follower"] = "EML.ZaloOa.Manage",
        ["Communication.Zalo_Template"] = "EML.ZaloOa.Manage",
        ["Inventory.Stock_Balance"] = "INV.StockMovement.Read",
        ["Inventory.Stock_Lot"] = "INV.StockMovement.Read",
        ["Purchase.Service_Acceptance"] = "PUR.PurchaseOrder.Read",
        ["Attendance.Biometric_Consent"] = "TIME.Face.Manage",
        ["Attendance.Employee_Face_Profile"] = "TIME.Face.Manage",
        ["Attendance.Mobile_Punch_Face"] = "TIME.Face.Manage",
        ["Attendance.Mobile_Punch"] = "TIME.MobilePunch.Review",
        ["Attendance.Rotation_Pattern"] = "TIME.Roster.Read",
        ["Attendance.Work_Schedule"] = "TIME.ShiftAssignment.Read",
        ["Attendance.Staffing_Requirement"] = "TIME.Roster.Read",
        ["Training.Training_Repayment"] = "TRN.TrainingCommitment.Read",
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
