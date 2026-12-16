using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Asset.Application;
using Ems.Modules.Asset.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Asset.Infrastructure.Persistence;

/// <summary>Schema Asset: AST (thiết bị, bàn giao, bảo trì, lịch) và EQC (yêu cầu giấy, giấy, phạm vi, tệp, nhật ký đánh giá) – D02.</summary>
public sealed class AssetDbContext(DbContextOptions<AssetDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), IAssetDbContext
{
    public const string SchemaName = "Asset";

    public override string Schema => SchemaName;

    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<EquipmentAssignment> EquipmentAssignments => Set<EquipmentAssignment>();
    public DbSet<MaintenanceRequest> MaintenanceRequests => Set<MaintenanceRequest>();
    public DbSet<EquipmentBooking> EquipmentBookings => Set<EquipmentBooking>();
    public DbSet<EquipmentRequirement> EquipmentRequirements => Set<EquipmentRequirement>();
    public DbSet<EquipmentCertificate> EquipmentCertificates => Set<EquipmentCertificate>();
    public DbSet<EquipmentCertificateScope> EquipmentCertificateScopes => Set<EquipmentCertificateScope>();
    public DbSet<EquipmentCertificateDocument> EquipmentCertificateDocuments => Set<EquipmentCertificateDocument>();
    public DbSet<EquipmentEligibilityLog> EquipmentEligibilityLogs => Set<EquipmentEligibilityLog>();
    public DbSet<EquipmentOrigin> EquipmentOrigins => Set<EquipmentOrigin>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AssetDbContext).Assembly);
}

public sealed class AssetDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<AssetDbContext>
{
    protected override string Schema => AssetDbContext.SchemaName;

    protected override AssetDbContext Create(DbContextOptions<AssetDbContext> options, EmsDbContextServices services) => new(options, services);
}

// Phần viết tay bổ sung cho cấu hình sinh trong Generated/: index phục vụ kiểm tra chồng lấn và đánh giá.

internal sealed partial class EquipmentAssignmentConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EquipmentAssignment> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EquipmentId, x.StartAt });
}

internal sealed partial class EquipmentBookingConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EquipmentBooking> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EquipmentId, x.StartAt });
}

internal sealed partial class EquipmentCertificateConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EquipmentCertificate> builder) =>
        builder.HasIndex(x => new { x.CompanyId, x.EquipmentId, x.Kind, x.ValidFromAt });
}

internal sealed partial class EquipmentCertificateDocumentConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EquipmentCertificateDocument> builder) =>
        // Một phiên bản tệp gắn một lần với một giấy (gửi song song → 409).
        builder.HasIndex(x => new { x.CompanyId, x.EquipmentCertificateId, x.DocumentVersionId }).IsUnique();
}

internal sealed partial class EquipmentOriginConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<EquipmentOrigin> builder) =>
        // C8: mỗi đơn vị của một dòng nguồn tạo đúng một hồ sơ thiết bị – Worker giao lại sự kiện không tạo trùng.
        builder.HasIndex(x => new { x.CompanyId, x.SourceType, x.SourceId, x.Sequence }).IsUnique();
}
