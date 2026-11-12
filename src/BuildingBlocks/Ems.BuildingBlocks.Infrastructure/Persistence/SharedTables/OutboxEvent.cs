using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;

/// <summary>
/// Giá trị Outbox_Event_State (đề xuất trong docs/architecture/outbox-and-worker.md; danh sách chính thức lấy từ sổ 06).
/// </summary>
public static class OutboxStates
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Retry = "Retry";
    public const string Done = "Done";
    public const string Failed = "Failed";
    public const string NeedsReconciliation = "Needs_Reconciliation";
}

/// <summary>[Communication].[Outbox_Event] – ghi cùng transaction nghiệp vụ, Worker nhận việc bằng lease.</summary>
public sealed class OutboxEvent
{
    private OutboxEvent() { }

    public Guid Id { get; private set; }
    public Guid CompanyId { get; private set; }
    public string SourceType { get; private set; } = null!;
    public Guid SourceId { get; private set; }
    public string DeduplicationKey { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public string State { get; private set; } = OutboxStates.Pending;
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? LeaseUntil { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public Guid? UpdatedByUserId { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static OutboxEvent Create(Guid companyId, string sourceType, Guid sourceId, string deduplicationKey,
        string payload, DateTimeOffset now, Guid? userId, DateTimeOffset? notBefore = null) => new()
    {
        CompanyId = companyId,
        SourceType = sourceType,
        SourceId = sourceId,
        DeduplicationKey = deduplicationKey,
        Payload = payload,
        State = OutboxStates.Pending,
        NextAttemptAt = notBefore is { } at && at > now ? at : now,
        CreatedAt = now,
        CreatedByUserId = userId,
    };
}

internal sealed class OutboxEventConfiguration(bool ownsTable) : IEntityTypeConfiguration<OutboxEvent>
{
    public void Configure(EntityTypeBuilder<OutboxEvent> builder)
    {
        builder.ToTable("Outbox_Event", "Communication", t =>
        {
            if (!ownsTable) t.ExcludeFromMigrations();
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.SourceType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.DeduplicationKey).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Payload).IsRequired();
        builder.Property(x => x.State).HasMaxLength(30).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        // Chống tạo trùng (SQ08, NFR-INT-001).
        builder.HasIndex(x => new { x.CompanyId, x.DeduplicationKey }).IsUnique();
        // Index gợi ý cho truy vấn nhận việc có lease.
        builder.HasIndex(x => new { x.State, x.NextAttemptAt }).IncludeProperties(x => x.LeaseUntil);
        // Liên kết đa loại: không FK, index ghép (AGENTS.md quy tắc 11).
        builder.HasIndex(x => new { x.SourceType, x.SourceId });
    }
}
