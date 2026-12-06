using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Platform.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Platform.Application;

public interface IPlatformDbContext : IUnitOfWork
{
    DbSet<WorkflowDefinition> WorkflowDefinitions { get; }
    DbSet<WorkflowVersion> WorkflowVersions { get; }
    DbSet<WorkflowInstance> WorkflowInstances { get; }
    DbSet<WorkflowTask> WorkflowTasks { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<IntegrationMessage> IntegrationMessages { get; }
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<SigningRequest> SigningRequests { get; }
    DbSet<WorkflowPolicy> WorkflowPolicies { get; }
    DbSet<Translation> Translations { get; }
}

/// <summary>
/// Mã quyền SYS. Ma trận sổ 06: ADMIN "Xem tạo sửa trình", không duyệt; APP duyệt "theo quy trình và hạn mức"
/// trên "hồ sơ bước được giao"; EMP "Xem; gửi yêu cầu khi phù hợp – bản thân hoặc được giao".
/// </summary>
public static class PlatformPermissions
{
    public static class Definition
    {
        [PermissionInfo("Xem quy trình duyệt", "Xem định nghĩa và phiên bản quy trình duyệt.")]
        public const string Read = "SYS.WorkflowDefinition.Read";
        [PermissionInfo("Cấu hình quy trình duyệt", "Tạo, sửa, kích hoạt, ngừng quy trình và bước duyệt.", Sensitive = true)]
        public const string Manage = "SYS.WorkflowDefinition.Manage";
    }

    public static class Instance
    {
        [PermissionInfo("Xem hồ sơ trình duyệt", "Xem các hồ sơ đang/đã trình duyệt trong phạm vi.")]
        public const string Read = "SYS.WorkflowInstance.Read";
        [PermissionInfo("Trình / rút hồ sơ duyệt", "Tạo, trình và rút hồ sơ trình duyệt.")]
        public const string Create = "SYS.WorkflowInstance.Create";
        [PermissionInfo("Hủy hồ sơ trình duyệt", "Hủy hồ sơ trình duyệt đang chạy.")]
        public const string Cancel = "SYS.WorkflowInstance.Cancel";

        /// <summary>Xác định lại người duyệt cho quy trình đang giữ chờ (FR-SYS-004).</summary>
        [PermissionInfo("Điều chỉnh người duyệt", "Xác định lại người duyệt cho hồ sơ đang chạy.", Sensitive = true)]
        public const string Manage = "SYS.WorkflowInstance.Manage";

        /// <summary>API-SYS-06 báo cáo quy trình (FR-SYS-008) – số liệu theo phạm vi SYS.WorkflowInstance.Read.</summary>
        [PermissionInfo("Xem báo cáo duyệt", "Báo cáo thời gian duyệt, hồ sơ quá hạn.")]
        public const string Report = "SYS.WorkflowInstance.Report";
    }

    public static class Task
    {
        /// <summary>Xem hàng đợi và quyết định bước được giao (hoặc được ủy quyền).</summary>
        [PermissionInfo("Duyệt hồ sơ được giao", "Xem hộp việc duyệt và quyết định (duyệt, trả lại, từ chối) các bước được giao cho mình.")]
        public const string Decide = "SYS.WorkflowTask.Decide";
    }

    /// <summary>FR-SYS-006. Ngoài quyền này, người nhập cần quyền nghiệp vụ của loại lô (vd HR.Employee.Create).</summary>
    /// <summary>Module cấu hình (quyết định 2026-11-23): tham số tích hợp sửa trên màn hình, áp dụng ngay.</summary>
    public static class Setting
    {
        [PermissionInfo("Xem cấu hình hệ thống", "Xem tham số tích hợp (SMTP, SMS, Zalo, đẩy thông báo, máy chấm công, bản đồ…) và nguồn giá trị; không xem được khóa bí mật.")]
        public const string Read = "SYS.Setting.Read";
        [PermissionInfo("Sửa cấu hình hệ thống", "Sửa tham số tích hợp, áp dụng ngay cho toàn hệ thống; nhập khóa bí mật.", Sensitive = true)]
        public const string Manage = "SYS.Setting.Manage";
        /// <summary>
        /// Chốt bảo mật 2026-12-06: cấu hình áp dụng cho TOÀN hệ thống nhưng quyền gán theo công ty → khóa bí mật và địa chỉ dịch vụ ngoài (nơi gửi mật khẩu,
        /// lệnh chi) cần thêm quyền riêng này, chỉ gán cho vai trò toàn quyền.
        /// </summary>
        [PermissionInfo("Sửa cấu hình tích hợp và khóa bí mật", "Đổi khóa bí mật và địa chỉ dịch vụ ngoài (SmartCA, ngân hàng, SMS, máy chủ thư…) – áp dụng cho toàn hệ thống. Cần kèm quyền Sửa cấu hình hệ thống.", Sensitive = true)]
        public const string ManageIntegration = "SYS.Setting.ManageIntegration";
    }

    /// <summary>Thư viện ngôn ngữ (ADR-0013; màn hình chốt 2026-11-29, làm 2026-12-06): chỉ người có quyền mới dịch và cấu hình chữ.</summary>
    public static class Language
    {
        [PermissionInfo("Quản lý thư viện ngôn ngữ", "Xem và sửa bản dịch chữ giao diện web, app và thông báo máy chủ; bản sửa áp dụng ngay cho toàn hệ thống.", Sensitive = true)]
        public const string Manage = "SYS.Language.Manage";
    }

    /// <summary>
    /// Công cụ quản trị vượt quyền 3 mức (chốt 2026-11-28, ADR-0009). Mức trên bao gồm mức dưới. Không gán sẵn cho vai trò nào; chỉ có tác dụng
    /// toàn công ty; mọi thao tác bắt buộc lý do và ghi nhật ký Admin_Override.*. Không xóa cứng, không sửa nhật ký kiểm toán.
    /// </summary>
    public static class Override
    {
        [PermissionInfo("Tra cứu dữ liệu vượt phạm vi (mức 1)", "Xem mọi bảng nghiệp vụ trong công ty, chỉ đọc; lương, hồ sơ hạn chế, số định danh vẫn cần quyền riêng. Mỗi lần mở bản ghi ghi nhật ký kèm lý do.", Sensitive = true, CompanyWideOnly = true)]
        public const string Read = "SYS.Override.Read";
        [PermissionInfo("Gỡ kẹt quy trình duyệt (mức 2)", "Gồm mức 1; xem hồ sơ trình duyệt bị kẹt, giao lại bước duyệt, hủy quy trình, tính lại người duyệt – kèm lý do.", Sensitive = true, CompanyWideOnly = true)]
        public const string Workflow = "SYS.Override.Workflow";
        [PermissionInfo("Sửa dữ liệu vượt quyền (mức 3)", "Gồm mức 1–2; sửa trường và trạng thái của mọi bản ghi (kể cả lương, tài chính, kho, tài khoản) không qua quy tắc nghiệp vụ – kèm lý do, ghi nhật ký trước/sau.", Sensitive = true, CompanyWideOnly = true)]
        public const string Edit = "SYS.Override.Edit";
    }

    public static class Import
    {
        [PermissionInfo("Xem lô nhập dữ liệu", "Xem lô nhập, mẫu nhập và tải danh sách lỗi.")]
        public const string Read = "SYS.ImportBatch.Read";
        [PermissionInfo("Nhập dữ liệu hàng loạt", "Kiểm tra, ghi, hủy lô nhập dữ liệu từ tệp.", Sensitive = true)]
        public const string Create = "SYS.ImportBatch.Create";
    }

    /// <summary>BR-INT-01, NFR-INT-001. Receive chỉ cấp cho tài khoản dịch vụ của hệ thống ngoài.</summary>
    public static class Integration
    {
        [PermissionInfo("Xem tin tích hợp", "Xem nhật ký tin trao đổi với hệ thống ngoài.")]
        public const string Read = "SYS.IntegrationMessage.Read";
        [PermissionInfo("Nhận tin tích hợp", "Dành cho tài khoản kỹ thuật của hệ thống ngoài gửi dữ liệu vào.")]
        public const string Receive = "SYS.IntegrationMessage.Receive";
        [PermissionInfo("Đối soát tin tích hợp", "Ghi kết quả đối soát tin tích hợp cần xử lý.")]
        public const string Reconcile = "SYS.IntegrationMessage.Reconcile";
    }
}

internal sealed class PlatformPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
        new[]
        {
            PlatformPermissions.Definition.Read, PlatformPermissions.Definition.Manage,
            PlatformPermissions.Instance.Read, PlatformPermissions.Instance.Create, PlatformPermissions.Instance.Cancel,
            PlatformPermissions.Instance.Manage, PlatformPermissions.Instance.Report,
            PlatformPermissions.Task.Decide,
            PlatformPermissions.Import.Read, PlatformPermissions.Import.Create,
            PlatformPermissions.Integration.Read, PlatformPermissions.Integration.Receive, PlatformPermissions.Integration.Reconcile,
            PlatformPermissions.Setting.Read, PlatformPermissions.Setting.Manage, PlatformPermissions.Setting.ManageIntegration,
            PlatformPermissions.Language.Manage,
            PlatformPermissions.Override.Read, PlatformPermissions.Override.Workflow, PlatformPermissions.Override.Edit,
        }.Select(code => PermissionDefinition.FromCode(code));
}
