using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.Modules.Platform.Application;
using Ems.Modules.Platform.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.Modules.Platform.Infrastructure.Persistence;

/// <summary>SYS – quy trình duyệt. Cùng schema Platform với Audit_Log (SharedDbContext) nên dùng bảng lịch sử migration riêng.</summary>
public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options, EmsDbContextServices services)
    : EmsDbContext(options, services), IPlatformDbContext
{
    public const string SchemaName = "Platform";
    public const string HistoryTable = "__EFMigrationsHistory_Workflow";

    public override string Schema => SchemaName;

    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    public DbSet<WorkflowVersion> WorkflowVersions => Set<WorkflowVersion>();
    public DbSet<WorkflowInstance> WorkflowInstances => Set<WorkflowInstance>();
    public DbSet<WorkflowTask> WorkflowTasks => Set<WorkflowTask>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<IntegrationMessage> IntegrationMessages => Set<IntegrationMessage>();

    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<SigningRequest> SigningRequests => Set<SigningRequest>();
    public DbSet<WorkflowPolicy> WorkflowPolicies => Set<WorkflowPolicy>();
    public DbSet<Translation> Translations => Set<Translation>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);
}

public sealed class PlatformDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<PlatformDbContext>
{
    protected override string Schema => PlatformDbContext.SchemaName;

    protected override string HistoryTable => PlatformDbContext.HistoryTable;

    protected override PlatformDbContext Create(DbContextOptions<PlatformDbContext> options, EmsDbContextServices services) =>
        new(options, services);
}

// Phần viết tay bổ sung cho cấu hình sinh trong Generated/.

internal sealed partial class WorkflowInstanceConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<WorkflowInstance> builder)
    {
        // Một hồ sơ chỉ có một quy trình chưa kết thúc: hai lệnh trình song song → trùng khóa 409.
        builder.HasIndex(x => new { x.CompanyId, x.ResourceType, x.ResourceId })
            .IsUnique()
            .HasFilter("[Workflow_Instance_Status] IN (N'Draft', N'Submitted', N'In_Review')")
            .HasDatabaseName("UX_Workflow_Instance_Running_Resource");
        // Phạm vi "Bản thân" (quy trình tôi trình), sắp mặc định theo ngày tạo, báo cáo theo kỳ – tối ưu 2026-11-29.
        builder.HasIndex(x => new { x.CompanyId, x.CreatedByUserId });
        builder.HasIndex(x => new { x.CompanyId, x.CreatedAt });
    }
}

internal sealed partial class IntegrationMessageConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<IntegrationMessage> builder)
    {
        // BR-INT-01: cặp hệ thống nguồn và mã sự kiện phải duy nhất – CSDL chặn cả hai lần nhận song song.
        builder.HasIndex(x => new { x.CompanyId, x.SystemCode, x.ExternalEventId }).IsUnique()
            .HasDatabaseName("UX_Integration_Message_System_Event");
        // Danh sách cần đối soát.
        builder.HasIndex(x => new { x.Status, x.SystemCode });
    }
}

internal sealed partial class ImportBatchConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<ImportBatch> builder) =>
        // FR-SYS-006: tìm lô đã nạp cùng nội dung tệp.
        builder.HasIndex(x => new { x.CompanyId, x.Type, x.SourceHash });
}

internal sealed partial class WorkflowTaskConfiguration
{
    partial void ConfigureCustom(EntityTypeBuilder<WorkflowTask> builder) =>
        // Hàng đợi duyệt: việc đang chờ của một người.
        builder.HasIndex(x => new { x.AssignedUserId, x.Status });
}

internal sealed partial class TranslationConfiguration
{
    // Thư viện ngôn ngữ (ADR-0013): mỗi (ngôn ngữ, khóa) một bản sửa trong công ty.
    partial void ConfigureCustom(EntityTypeBuilder<Translation> builder) =>
        builder.HasCompanyUniqueIndex(nameof(Translation.Language), nameof(Translation.Key));
}
