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
}

/// <summary>
/// Mã quyền AST. Ma trận sổ 06: EQM "Xem tạo sửa trình" (phạm vi được giao), MAN "Xem; tạo đề nghị" (đơn vị được giao),
/// APP "Xem phục vụ duyệt", LEAD "Báo cáo", AUD "Chỉ xem", ADMIN "Không" (BR-IAM-02). Duyệt thuộc SYS Workflow (NV-02).
/// </summary>
public static class AssetPermissions
{
    public static class EquipmentType
    {
        public const string Read = "AST.EquipmentType.Read";
        public const string Manage = "AST.EquipmentType.Manage";
    }

    public static class Equipment
    {
        public const string Read = "AST.Equipment.Read";
        public const string Create = "AST.Equipment.Create";
        public const string Update = "AST.Equipment.Update";

        /// <summary>API-AST-05: trình phát hành hồ sơ thiết bị.</summary>
        public const string Submit = "AST.Equipment.Submit";

        /// <summary>FR-AST-006: trình thanh lý (duyệt qua SYS).</summary>
        public const string Dispose = "AST.Equipment.Dispose";

        /// <summary>CL07 Equipment_Change_Technical_Status() trực tiếp (ngoài luồng báo hỏng/bảo trì).</summary>
        public const string TechnicalStatus = "AST.Equipment.TechnicalStatus";

        /// <summary>API-AST-06 báo cáo; số liệu vẫn theo phạm vi AST.Equipment.Read.</summary>
        public const string Report = "AST.Equipment.Report";
    }

    public static class EquipmentAssignment
    {
        /// <summary>FR-AST-002/003: lập biên bản bàn giao, điều chuyển, cho mượn, thu hồi.</summary>
        public const string Manage = "AST.EquipmentAssignment.Manage";
    }

    public static class MaintenanceRequest
    {
        /// <summary>MAN "tạo đề nghị": báo hỏng, đề nghị bảo trì.</summary>
        public const string Create = "AST.MaintenanceRequest.Create";

        /// <summary>Tiếp nhận, thực hiện, hoàn thành và xác nhận khôi phục (FR-AST-004, FR-AST-005).</summary>
        public const string Process = "AST.MaintenanceRequest.Process";
    }

    public static class EquipmentBooking
    {
        /// <summary>API-AST-07/08: đặt lịch, bắt đầu, kết thúc, hủy lịch của chính mình.</summary>
        public const string Create = "AST.EquipmentBooking.Create";

        /// <summary>Thao tác trên lịch của người khác.</summary>
        public const string Manage = "AST.EquipmentBooking.Manage";
    }
}

/// <summary>
/// Mã quyền EQC. Ma trận sổ 06: EQM "Xem tạo sửa trình", EQA "Xem và kết luận" (xác nhận kỹ thuật), APP duyệt theo quy trình,
/// AUD chỉ xem. Miễn yêu cầu giấy cần quyền riêng (BR-EQC-01).
/// </summary>
public static class CertificatePermissions
{
    public const string RequirementRead = "EQC.EquipmentRequirement.Read";
    public const string RequirementManage = "EQC.EquipmentRequirement.Manage";

    /// <summary>BR-EQC-01: miễn yêu cầu (Is_Required = 0) phải được cấu hình bởi người có thẩm quyền.</summary>
    public const string RequirementExempt = "EQC.EquipmentRequirement.Exempt";

    public const string Read = "EQC.EquipmentCertificate.Read";
    public const string Create = "EQC.EquipmentCertificate.Create";
    public const string Update = "EQC.EquipmentCertificate.Update";
    public const string Submit = "EQC.EquipmentCertificate.Submit";

    /// <summary>API-EQC-08 – EQA "Xem và kết luận", xác nhận kỹ thuật.</summary>
    public const string Verify = "EQC.EquipmentCertificate.Verify";

    /// <summary>API-EQC-09 – thu hồi/đình chỉ có lý do (FR-EQC-008).</summary>
    public const string Revoke = "EQC.EquipmentCertificate.Revoke";

    public const string Report = "EQC.EquipmentCertificate.Report";

    /// <summary>API-EQC-07 đánh giá điều kiện tại khoảng đề nghị (không tạo lịch).</summary>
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
