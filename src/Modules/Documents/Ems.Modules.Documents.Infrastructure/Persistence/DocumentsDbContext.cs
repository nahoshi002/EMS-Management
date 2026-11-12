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
