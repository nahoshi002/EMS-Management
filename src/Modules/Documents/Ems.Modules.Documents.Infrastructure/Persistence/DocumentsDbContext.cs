using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Documents.Application;
using Ems.Modules.Documents.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Documents.Infrastructure.Persistence;

public sealed class DocumentsDbContext(DbContextOptions<DocumentsDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), IDocumentsDbContext
{
    public const string SchemaName = "Document";

    public override string Schema => SchemaName;

    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<DocumentLink> DocumentLinks => Set<DocumentLink>();
    public DbSet<DocumentRead> DocumentReads => Set<DocumentRead>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<DocumentDetail> DocumentDetails => Set<DocumentDetail>();
    public DbSet<DocumentAssignment> DocumentAssignments => Set<DocumentAssignment>();
    public DbSet<DocumentReadRequirement> DocumentReadRequirements => Set<DocumentReadRequirement>();
    public DbSet<DocumentAttachmentProfile> DocumentAttachmentProfiles => Set<DocumentAttachmentProfile>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DocumentsDbContext).Assembly);
}

public sealed class DocumentsDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<DocumentsDbContext>
{
    protected override string Schema => DocumentsDbContext.SchemaName;

    protected override DocumentsDbContext Create(DbContextOptions<DocumentsDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}

// Phần viết tay bổ sung cho cấu hình sinh trong Generated/.

internal sealed partial class DocumentReadConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentRead> builder) =>
        // FR-DOC-008: mỗi người xác nhận một phiên bản một lần (gửi lại song song → trùng khóa 409, không tạo bản ghi đôi).
        builder.HasIndex(x => new { x.CompanyId, x.DocumentVersionId, x.UserId }).IsUnique();
}

// Hoàn thiện DOC (chốt 2026-11-14).
internal sealed partial class DocumentTypeConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentType> builder) => builder.HasCompanyUniqueIndex(nameof(DocumentType.Code));
}

// TN-12: mỗi nơi đính kèm một cấu hình; số thứ tự tự động tìm theo sổ.
internal sealed partial class DocumentAttachmentProfileConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentAttachmentProfile> builder) =>
        builder.HasCompanyUniqueIndex(nameof(DocumentAttachmentProfile.Context));
}

internal sealed partial class DocumentDetailConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentDetail> builder)
    {
        builder.HasCompanyUniqueIndex(nameof(DocumentDetail.DocumentId)); // 1–1 với Document
        // Số văn bản không trùng trong sổ (loại × hướng) và năm – chặn cả khi hai người ghi cùng lúc.
        builder.HasIndex(x => new { x.CompanyId, x.DocumentTypeId, x.Direction, x.BookYear, x.Number }).IsUnique()
            .HasFilter("[Document_Detail_Number] IS NOT NULL");
        builder.HasIndex(x => new { x.CompanyId, x.DepartmentId });
        builder.HasIndex(x => new { x.CompanyId, x.RetentionUntil });
        // TN-12 (sửa 2026-12-10): số thứ tự tự động không trùng trong sổ của đơn vị ban hành × năm (trống = bệnh viện; SQL Server coi NULL bằng nhau
        // trong chỉ mục duy nhất) – lưới an toàn nếu khóa cấp số bị vượt.
        builder.HasIndex(x => new { x.CompanyId, x.IssuerDepartmentId, x.BookYear, x.Sequence }).IsUnique().HasFilter("[Document_Detail_Sequence] IS NOT NULL");
    }
}

internal sealed partial class DocumentAssignmentConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentAssignment> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId, x.Status });
        builder.HasIndex(x => new { x.CompanyId, x.DepartmentId, x.Status });
    }
}

internal sealed partial class DocumentReadRequirementConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<DocumentReadRequirement> builder)
    {
        builder.HasIndex(x => new { x.CompanyId, x.DocumentVersionId, x.Status });
        builder.HasIndex(x => new { x.CompanyId, x.EmployeeId });
        builder.HasIndex(x => new { x.CompanyId, x.DepartmentId });
    }
}
