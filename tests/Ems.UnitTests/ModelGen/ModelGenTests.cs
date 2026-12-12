using Ems.Tools.ModelGen.Config;
using Ems.Tools.ModelGen.Generation;
using Ems.Tools.ModelGen.Model;

namespace Ems.UnitTests.ModelGen;

internal static class Repo
{
    public static readonly string Root = Find();

    public static ModelGenConfig Config => ModelGenConfig.Load(Path.Combine(Root, "tools/ModelGen/modelgen.json"));

    public static DataModel Model => DataModel.Load(Path.Combine(Root, Config.ModelPath));

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EMS.sln"))) return dir.FullName;
        throw new InvalidOperationException("Không tìm thấy EMS.sln.");
    }
}

public class ModelGenTests
{
    [Fact]
    public void Model_matches_workbook_counts_and_passes_validation()
    {
        var model = Repo.Model;
        var output = GenerationRunner.Generate(model, Repo.Config);

        Assert.Equal(105, model.Entities.Count);
        Assert.Equal(1302, model.FieldCount);
        Assert.Equal(465, model.ForeignKeys.Count);
        Assert.Empty(output.Errors);
    }

    [Fact]
    public void All_105_entities_map_to_a_shared_kernel_base_class()
    {
        var model = Repo.Model;
        var plans = model.Entities.Select(e => Planner.Plan(e, Repo.Config, [])).ToList();

        Assert.DoesNotContain(plans, p => p.Kind == BaseKind.Unsupported);
        Assert.Equal(12, plans.Count(p => p.Kind == BaseKind.AppendOnly)); // AGENTS.md quy tắc 10: 12 bảng chỉ thêm
        Assert.Equal("Company", Assert.Single(plans, p => p.Kind == BaseKind.CompanyRoot).Entity.Name);
    }

    [Theory]
    [InlineData("Equipment_Certificate", "Equipment_Certificate_Valid_Until_At", "ValidUntilAt")]
    [InlineData("Document_Version", "Document_Version_Version_Number", "VersionNumber")]
    [InlineData("Equipment_Certificate", "Equipment_ID", "EquipmentId")]
    [InlineData("Equipment_Certificate", "Previous_Certificate_ID", "PreviousCertificateId")]
    [InlineData("Employee", "Employee_ID", "Id")]
    [InlineData("Employee_Assignment", "Company_ID", "CompanyId")]
    public void Naming_follows_spec(string entity, string field, string expected)
    {
        var e = new EntityDef("X", "X", entity, "", []);
        var f = new FieldDef(entity, field, "uniqueidentifier", true, field == $"{entity}_ID" ? "PK" : "", "", "");
        Assert.Equal(expected, Naming.PropertyName(e, f));
    }

    [Fact]
    public void Generation_is_deterministic()
    {
        var first = GenerationRunner.Generate(Repo.Model, Repo.Config).Files;
        var second = GenerationRunner.Generate(Repo.Model, Repo.Config).Files;
        Assert.Equal(first, second);
    }

    /// <summary>AGENTS.md quy tắc 18: không sửa tay Generated/ – mã trên đĩa phải đúng bằng kết quả sinh.</summary>
    [Fact]
    public void Generated_files_on_disk_are_up_to_date()
    {
        var output = GenerationRunner.Generate(Repo.Model, Repo.Config);
        var stale = GenerationRunner.Compare(Repo.Root, output, Repo.Config).Where(c => c.Kind != ChangeKind.Unchanged).ToList();
        Assert.True(stale.Count == 0, "Chạy lại: dotnet run --project tools/ModelGen. Khác: " + string.Join(", ", stale));
    }

    /// <summary>Bảng ngoài sổ 06 chỉ được sinh khi khai báo trong "extensions" kèm căn cứ; không làm đổi số liệu kiểm tra sổ 06.</summary>
    [Fact]
    public void Extension_tables_are_declared_with_a_decision_and_do_not_change_workbook_counts()
    {
        var config = Repo.Config;
        var extended = Repo.Model.WithExtensions(config);
        Assert.Equal((105, 1302, 465), (extended.WorkbookEntityCount, extended.WorkbookFieldCount, extended.WorkbookForeignKeyCount));
        var extensions = extended.Entities.Where(e => e.IsExtension).ToList();
        // INV (chốt 2026-11-12) + PRJ (chốt 2026-11-12: NV-08, FR-PRJ-003/005/006) + CRM (chốt 2026-11-12: FR-CRM-003/007) + CASE (chốt 2026-11-12: FR-CASE-002/003/007/008, NV-09)
        // + RSK (chốt 2026-11-12: NV-07, FR-RSK-001/003/006, AC15) + CER (FR-CER-003/005) + TRN (FR-TRN-001/002/003/005/006)
        // + HR thử việc (chốt 2026-11-13: FR-HR-002, UAT-017) + HR tự phục vụ (chốt 2026-11-13: FR-HR-008, UAT-024) + TRN cam kết (chốt 2026-11-13: FR-TRN-006, UAT-092).
        // + cổng EXT (chốt 2026-11-14: tài khoản cổng của người liên hệ, tệp hồ sơ – FR-CASE-001/005).
        // + máy chấm công LAN (chốt 2026-11-14: NV-05, FR-TIME-002) + phân ca bệnh viện (chốt 2026-11-14: FR-TIME-001 mở rộng)
        // + kênh SMS/Zalo, đồng ý nhận tin, thông tin chăm sóc người liên hệ (chốt 2026-11-14: chăm sóc khách hàng).
        // + app di động (chốt 2026-11-14: KT-05 – vùng chấm công GPS, lượt chấm điện thoại, thiết bị nhận thông báo đẩy).
        // + mật khẩu tài khoản EMS (chốt 2026-11-22: KT-01 – OpenIddict, tài khoản EMS).
        // + kết nối Zalo OA lưu token tự làm mới (2026-11-23: theo tài liệu Zalo OA OpenAPI – refresh token dùng một lần).
        // + mẫu tin ZBS, người quan tâm OA (2026-11-23, chủ dự án: kênh Zalo mẫu + mẫu dự phòng; tự gắn người liên hệ trùng số điện thoại).
        // + module cấu hình (2026-11-23, chủ dự án: tham số tích hợp sửa trên màn hình, lưu CSDL, áp dụng ngay).
        // + lượt ký số VNPT SmartCA (2026-11-28, chủ dự án: ký văn bản DOC và báo cáo PDF).
        // + đa ngôn ngữ (2026-11-29, chủ dự án: ngôn ngữ lưu theo tài khoản, thư viện ngôn ngữ lưu CSDL).
        // + xác thực CCCD (2026-12-06, chủ dự án: QR + ảnh hai mặt, Nhân sự duyệt qua FR-HR-008).
        // + tài khoản nhận lương, mẫu/tệp chi lương, lệnh chi qua API ngân hàng (2026-12-06, chủ dự án: bước 7).
        // + cấu hình nơi đính kèm văn bản (2026-12-10, chủ dự án: TN-12 – mẫu số theo loại, tự trình/phát hành khi đính kèm).
        // + dòng chi của lô chi lương (2026-12-12, chủ nghiệp vụ: rà soát luồng A1 – lô bổ sung chỉ lấy phần chưa chi).
        // + việc tiếp nhận, đóng hồ sơ nghỉ việc, phương án thay đổi cơ cấu (chốt 2026-12-12: C2, C3, C4).
        // + nguồn gốc thiết bị từ phiếu nhận, lỗi ghi điều chỉnh kiểm kê (chốt 2026-12-12: C8, A9).
        // + lịch làm việc cố định và ca bổ sung làm thêm/trực (2026-12-11, chủ dự án: TN-14).
        Assert.Equal(["Attendance_Extra_Shift", "Attendance_Geofence", "Bank_File_Template", "Bank_Transfer_Line", "Bank_Transfer_Order", "Biometric_Consent", "Branch_Manager", "Care_Program", "Care_Program_Run", "Case_Attachment", "Case_Feedback", "Case_Link", "Case_Participant", "Channel_Message", "Contact_Consent", "Contact_Detail", "Contact_Portal_Account", "Corrective_Action_Detail", "Customer_Care_Task", "Customer_Segment_Rule", "Document_Assignment", "Document_Attachment_Profile", "Document_Detail", "Document_Read_Requirement", "Document_Type",
            "Employee_Bank_Account", "Employee_Change_Request", "Employee_Credential_Renewal", "Employee_Credential_Verification", "Employee_Face_Profile", "Employee_Hiring_Task", "Employee_Identity_Check", "Employee_Photo", "Employee_Probation", "Equipment_Origin", "Face_Challenge", "Item_Unit_Conversion", "Item_Warehouse_Setting", "Mobile_Device", "Mobile_Punch", "Mobile_Punch_Face",
            "Offboarding_Closure", "Onboarding_Task", "Organization_Change_Plan", "Payment_Batch_File", "Payment_Batch_Line", "Position_Leadership", "Project_Baseline", "Project_Labor_Rate", "Project_Task_Dependency", "Project_Task_Update", "Risk_Incident", "Risk_Link", "Risk_Review", "Roster", "Roster_Entry", "Rotation_Pattern", "Shift_Swap_Request", "Signing_Request", "SLA_Policy_State", "Staffing_Requirement",
            "Stock_Count_Line", "Stock_Count_Posting_Error", "Survey_Invitation", "System_Setting", "Time_Clock_Batch", "Time_Clock_Device", "Time_Clock_Enrollment", "Training_Commitment", "Training_Course_Detail",
            "Training_Enrollment_State", "Training_Need",
            "Training_Repayment", "Translation", "User_Credential", "User_Preference", "Work_Schedule", "Work_Shift_Setting", "Workflow_Policy", "Zalo_OA_Connection", "Zalo_OA_Follower", "Zalo_Template"], extensions.Select(e => e.Name).Order());
        Assert.All(extensions, e => Assert.False(string.IsNullOrWhiteSpace(e.Extension)));
        Assert.All(extensions, e => Assert.Equal(BaseKind.CompanyScoped, Planner.Plan(e, config, []).Kind)); // đủ trường kỹ thuật theo quy ước

        var entity = GenerationRunner.Generate(Repo.Model, config).Files.Single(f => f.RelativePath.EndsWith("/StockCountLine.g.cs"));
        Assert.Contains("BẢNG MỞ RỘNG ngoài sổ 06 – NV-06", entity.Content);

        config.Extensions[0].Decision = "";
        Assert.Contains(GenerationRunner.Generate(Repo.Model, config).Errors, e => e.Contains("thiếu căn cứ"));
    }

    [Fact]
    public void Generated_configuration_uses_company_scoped_fk_and_flags_cross_module_references()
    {
        var file = GenerationRunner.Generate(Repo.Model, Repo.Config).Files
            .Single(f => f.RelativePath.EndsWith("EmployeeAssignmentConfiguration.g.cs"));

        Assert.Contains("HasCompanyScopedReference<EmployeeAssignment, Employee>", file.Content);
        Assert.Contains("Position_ID → [Organization].[Position]", file.Content);
        Assert.DoesNotContain("HasOne<Position>", file.Content);
    }
}
