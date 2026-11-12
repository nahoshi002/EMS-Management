using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;

/// <summary>[Platform].[Audit_Log] – bảng chỉ thêm, không có API sửa/xóa (FR-IAM-008, NFR-AUD-001).</summary>
public sealed class AuditLog
{
    private AuditLog() { }

    public Guid Id { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string ResourceType { get; private set; } = null!;
    public Guid? ResourceId { get; private set; }
    public string Action { get; private set; } = null!;
    public string? BeforeAfter { get; private set; }
    public string CorrelationId { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    public static AuditLog Create(Guid companyId, Guid? actorUserId, string resourceType, Guid? resourceId, string action,
        string? beforeAfter, string correlationId, DateTimeOffset occurredAt) => new()
    {
        CompanyId = companyId,
        ActorUserId = actorUserId,
        ResourceType = Truncate(resourceType, 100),
        ResourceId = resourceId,
        Action = Truncate(action, 100),
        BeforeAfter = beforeAfter,
        CorrelationId = Truncate(correlationId, 100),
        OccurredAt = occurredAt,
        CreatedAt = occurredAt,
        CreatedByUserId = actorUserId,
    };

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

internal sealed class AuditLogConfiguration(bool ownsTable) : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("Audit_Log", "Platform", t =>
        {
            if (!ownsTable) t.ExcludeFromMigrations();
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ActorUserId).HasColumnName("Actor_User_ID");
        builder.Property(x => x.ResourceType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(100).IsRequired();
        builder.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => new { x.CompanyId, x.ResourceType, x.ResourceId });
        builder.HasIndex(x => x.CorrelationId);
    }
}
