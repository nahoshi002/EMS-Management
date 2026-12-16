using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.Modules.Asset.Domain;
using Microsoft.EntityFrameworkCore;

namespace Ems.Modules.Asset.Application;

public interface IAssetDbContext : IUnitOfWork
{
    DbSet<EquipmentType> EquipmentTypes { get; }
    DbSet<Equipment> Equipment { get; }
    DbSet<EquipmentAssignment> EquipmentAssignments { get; }
    DbSet<MaintenanceRequest> MaintenanceRequests { get; }
    DbSet<EquipmentBooking> EquipmentBookings { get; }
    DbSet<EquipmentRequirement> EquipmentRequirements { get; }
    DbSet<EquipmentCertificate> EquipmentCertificates { get; }
    DbSet<EquipmentCertificateScope> EquipmentCertificateScopes { get; }
    DbSet<EquipmentCertificateDocument> EquipmentCertificateDocuments { get; }
    DbSet<EquipmentEligibilityLog> EquipmentEligibilityLogs { get; }
    DbSet<EquipmentOrigin> EquipmentOrigins { get; }
}

/// <summary>
/// Mã quyền AST. Ma trận sổ 06: EQM "Xem tạo sửa trình" (phạm vi được giao), MAN "Xem; tạo đề nghị" (đơn vị được giao),
/// APP "Xem phục vụ duyệt", LEAD "Báo cáo", AUD "Chỉ xem", ADMIN "Không" (BR-IAM-02). Duyệt thuộc SYS Workflow (NV-02).
/// </summary>
public static class AssetPermissions
{
    public static class EquipmentType
    {
        [PermissionInfo("Xem loại thiết bị", "Xem danh mục loại thiết bị.")]
        public const string Read = "AST.EquipmentType.Read";
        [PermissionInfo("Quản lý loại thiết bị", "Tạo, sửa, ngừng loại thiết bị.")]
        public const string Manage = "AST.EquipmentType.Manage";
    }

    public static class Equipment
    {
        [PermissionInfo("Xem thiết bị", "Xem danh sách, chi tiết thiết bị, bàn giao, đặt lịch dùng và yêu cầu bảo trì trong phạm vi.")]
        public const string Read = "AST.Equipment.Read";
        [PermissionInfo("Tạo hồ sơ thiết bị", "Tạo hồ sơ thiết bị nháp.")]
        public const string Create = "AST.Equipment.Create";
        [PermissionInfo("Sửa hồ sơ thiết bị", "Sửa thông tin hồ sơ thiết bị.")]
        public const string Update = "AST.Equipment.Update";

        /// <summary>API-AST-05: trình phát hành hồ sơ thiết bị.</summary>
        [PermissionInfo("Trình duyệt thiết bị", "Trình hồ sơ thiết bị nháp vào quy trình duyệt.")]
        public const string Submit = "AST.Equipment.Submit";

        /// <summary>FR-AST-006: trình thanh lý (duyệt qua SYS).</summary>
        [PermissionInfo("Đề nghị thanh lý thiết bị", "Trình đề nghị thanh lý thiết bị vào quy trình duyệt.")]
        public const string Dispose = "AST.Equipment.Dispose";

        /// <summary>CL07 Equipment_Change_Technical_Status() trực tiếp (ngoài luồng báo hỏng/bảo trì).</summary>
        [PermissionInfo("Cập nhật tình trạng kỹ thuật", "Đổi tình trạng kỹ thuật thiết bị (hoạt động tốt, hỏng, đang bảo trì).")]
        public const string TechnicalStatus = "AST.Equipment.TechnicalStatus";

        /// <summary>API-AST-06 báo cáo; số liệu vẫn theo phạm vi AST.Equipment.Read.</summary>
        [PermissionInfo("Xem báo cáo thiết bị", "Báo cáo thiết bị theo tình trạng, đơn vị, chi phí bảo trì.")]
        public const string Report = "AST.Equipment.Report";
    }

    public static class EquipmentAssignment
    {
        /// <summary>FR-AST-002/003: lập biên bản bàn giao, điều chuyển, cho mượn, thu hồi.</summary>
        [PermissionInfo("Bàn giao thiết bị", "Bàn giao, thu hồi, hủy bàn giao thiết bị cho người/đơn vị.")]
        public const string Manage = "AST.EquipmentAssignment.Manage";
    }

    public static class MaintenanceRequest
    {
        /// <summary>MAN "tạo đề nghị": báo hỏng, đề nghị bảo trì.</summary>
        [PermissionInfo("Báo hỏng / yêu cầu bảo trì", "Lập yêu cầu bảo trì hoặc báo hỏng thiết bị.")]
        public const string Create = "AST.MaintenanceRequest.Create";

        /// <summary>Tiếp nhận, thực hiện, hoàn thành và xác nhận khôi phục (FR-AST-004, FR-AST-005).</summary>
        [PermissionInfo("Xử lý bảo trì", "Bắt đầu, hoàn thành, hủy yêu cầu bảo trì.")]
        public const string Process = "AST.MaintenanceRequest.Process";
    }

    public static class EquipmentBooking
    {
        /// <summary>API-AST-07/08: đặt lịch, bắt đầu, kết thúc, hủy lịch của chính mình.</summary>
        [PermissionInfo("Đặt lịch dùng thiết bị", "Đặt, bắt đầu, kết thúc và hủy lịch dùng thiết bị của mình.")]
        public const string Create = "AST.EquipmentBooking.Create";

        /// <summary>Thao tác trên lịch của người khác.</summary>
        [PermissionInfo("Quản lý lịch dùng thiết bị", "Xử lý lịch dùng thiết bị của người khác.")]
        public const string Manage = "AST.EquipmentBooking.Manage";
    }
}

/// <summary>
/// Mã quyền EQC. Ma trận sổ 06: EQM "Xem tạo sửa trình", EQA "Xem và kết luận" (xác nhận kỹ thuật), APP duyệt theo quy trình,
/// AUD chỉ xem. Miễn yêu cầu giấy cần quyền riêng (BR-EQC-01).
/// </summary>
public static class CertificatePermissions
{
    [PermissionInfo("Xem yêu cầu kiểm định", "Xem yêu cầu kiểm định/hiệu chuẩn bắt buộc theo loại thiết bị.")]
    public const string RequirementRead = "EQC.EquipmentRequirement.Read";
    [PermissionInfo("Quản lý yêu cầu kiểm định", "Tạo và kết thúc yêu cầu kiểm định/hiệu chuẩn theo loại thiết bị.")]
    public const string RequirementManage = "EQC.EquipmentRequirement.Manage";

    /// <summary>BR-EQC-01: miễn yêu cầu (Is_Required = 0) phải được cấu hình bởi người có thẩm quyền.</summary>
    [PermissionInfo("Miễn yêu cầu kiểm định", "Miễn yêu cầu kiểm định cho thiết bị cụ thể (có căn cứ).", Sensitive = true)]
    public const string RequirementExempt = "EQC.EquipmentRequirement.Exempt";

    [PermissionInfo("Xem giấy kiểm định / hiệu chuẩn", "Xem giấy kiểm định, hiệu chuẩn và nhật ký đánh giá điều kiện sử dụng.")]
    public const string Read = "EQC.EquipmentCertificate.Read";
    [PermissionInfo("Khai báo giấy kiểm định", "Tạo giấy kiểm định/hiệu chuẩn mới.")]
    public const string Create = "EQC.EquipmentCertificate.Create";
    [PermissionInfo("Sửa giấy kiểm định", "Sửa giấy, thêm phạm vi đo và tài liệu kèm theo.")]
    public const string Update = "EQC.EquipmentCertificate.Update";
    [PermissionInfo("Trình xác nhận giấy kiểm định", "Trình giấy kiểm định để người có chuyên môn xác nhận.")]
    public const string Submit = "EQC.EquipmentCertificate.Submit";

    /// <summary>API-EQC-08 – EQA "Xem và kết luận", xác nhận kỹ thuật.</summary>
    [PermissionInfo("Xác nhận giấy kiểm định", "Xác nhận kết quả kỹ thuật và chấp nhận/không chấp nhận giấy kiểm định.")]
    public const string Verify = "EQC.EquipmentCertificate.Verify";

    /// <summary>API-EQC-09 – thu hồi/đình chỉ có lý do (FR-EQC-008).</summary>
    [PermissionInfo("Thu hồi giấy kiểm định", "Thu hồi giấy kiểm định đang hiệu lực.", Sensitive = true)]
    public const string Revoke = "EQC.EquipmentCertificate.Revoke";

    [PermissionInfo("Xem báo cáo kiểm định", "Báo cáo tình trạng kiểm định/hiệu chuẩn của thiết bị.")]
    public const string Report = "EQC.EquipmentCertificate.Report";

    /// <summary>API-EQC-07 đánh giá điều kiện tại khoảng đề nghị (không tạo lịch).</summary>
    [PermissionInfo("Đánh giá điều kiện sử dụng", "Chạy đánh giá thiết bị có đủ giấy tờ để sử dụng hay không.")]
    public const string Evaluate = "EQC.Equipment.Evaluate";
}

internal sealed class AssetPermissionProvider : IPermissionDefinitionProvider
{
    public IEnumerable<PermissionDefinition> GetDefinitions() =>
    [
        PermissionDefinition.FromCode(AssetPermissions.EquipmentType.Read),
        PermissionDefinition.FromCode(AssetPermissions.EquipmentType.Manage),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Read),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Create),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Update),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Submit),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Dispose),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.TechnicalStatus),
        PermissionDefinition.FromCode(AssetPermissions.Equipment.Report),
        PermissionDefinition.FromCode(AssetPermissions.EquipmentAssignment.Manage),
        PermissionDefinition.FromCode(AssetPermissions.MaintenanceRequest.Create),
        PermissionDefinition.FromCode(AssetPermissions.MaintenanceRequest.Process),
        PermissionDefinition.FromCode(AssetPermissions.EquipmentBooking.Create),
        PermissionDefinition.FromCode(AssetPermissions.EquipmentBooking.Manage),
        PermissionDefinition.FromCode(CertificatePermissions.RequirementRead),
        PermissionDefinition.FromCode(CertificatePermissions.RequirementManage),
        PermissionDefinition.FromCode(CertificatePermissions.RequirementExempt),
        PermissionDefinition.FromCode(CertificatePermissions.Read),
        PermissionDefinition.FromCode(CertificatePermissions.Create),
        PermissionDefinition.FromCode(CertificatePermissions.Update),
        PermissionDefinition.FromCode(CertificatePermissions.Submit),
        PermissionDefinition.FromCode(CertificatePermissions.Verify),
        PermissionDefinition.FromCode(CertificatePermissions.Revoke),
        PermissionDefinition.FromCode(CertificatePermissions.Report),
        PermissionDefinition.FromCode(CertificatePermissions.Evaluate),
    ];
}
