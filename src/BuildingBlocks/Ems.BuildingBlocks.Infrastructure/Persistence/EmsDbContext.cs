using System.Linq.Expressions;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Ems.BuildingBlocks.Application.Persistence;
using Ems.BuildingBlocks.Application.Security;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Ems.SharedKernel.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Ems.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Dịch vụ mà DbContext gốc cần, gom lại để constructor của DbContext phân hệ gọn.</summary>
public sealed record EmsDbContextServices(ICurrentUser CurrentUser, TimeProvider Clock, ICorrelationContext Correlation,
    IEnumerable<Ems.BuildingBlocks.Application.Persistence.IEntityChangeListener>? ChangeListeners = null);

/// <summary>
/// DbContext gốc cho mọi phân hệ. Mỗi phân hệ có DbContext riêng theo schema (sẵn sàng tách dịch vụ),
/// và tự động có:
/// <list type="bullet">
/// <item>Bộ lọc toàn cục theo <c>Company_ID</c> của phiên (AGENTS.md quy tắc 7, BR-DATA-01).</item>
/// <item>Ghi Created/Updated At/By, <c>Row_Version</c> là rowversion.</item>
/// <item>Mỗi thay đổi sinh một dòng <c>Audit_Log</c>; mỗi sự kiện miền sinh một dòng <c>Outbox_Event</c> –
/// tất cả trong cùng một lần SaveChanges, tức cùng một transaction SQL (SQ00).</item>
/// <item>Chặn xóa cứng và sửa bảng chỉ thêm (quy tắc 10), không cascade delete.</item>
/// <item>Quy ước tên bảng/cột theo sổ 06 (<see cref="EmsNamingConvention"/>).</item>
/// </list>
/// </summary>
public abstract class EmsDbContext : DbContext, IUnitOfWork
{
    // Giữ tiếng Việt dễ đọc trong Audit_Log/Outbox (cột nvarchar), vẫn escape ký tự HTML.
    // Enum ghi bằng tên (vd "Reviewed" thay vì 1) để Audit_Log đọc được khi tra soát (FR-SYS-007).
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly MethodInfo ApplyDefaultsMethod =
        typeof(EmsDbContext).GetMethod(nameof(ApplyEntityDefaults), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly HashSet<string> NonAuditedProperties =
        [nameof(AuditableEntity.RowVersion), nameof(AuditableEntity.CreatedAt), nameof(AuditableEntity.CreatedByUserId),
         nameof(AuditableEntity.UpdatedAt), nameof(AuditableEntity.UpdatedByUserId)];

    private const string RedactedValue = "***";

    private readonly EmsDbContextServices _services;

    protected EmsDbContext(DbContextOptions options, EmsDbContextServices services) : base(options) => _services = services;

    /// <summary>Schema SQL của phân hệ (vd <c>Organization</c>).</summary>
    public abstract string Schema { get; }

    /// <summary>Chỉ context sở hữu bảng dùng chung mới đưa Audit_Log/Outbox_Event vào migration.</summary>
    protected virtual bool OwnsSharedTables => false;

    /// <summary>Công ty của phiên; Guid.Empty khi chưa xác thực → mọi truy vấn có lọc trả rỗng.</summary>
    public Guid CurrentCompanyId => _services.CurrentUser.IsAuthenticated ? _services.CurrentUser.CompanyId : Guid.Empty;

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new AuditLogConfiguration(OwnsSharedTables));
        modelBuilder.ApplyConfiguration(new OutboxEventConfiguration(OwnsSharedTables));

        ConfigureModel(modelBuilder);

        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Distinct().ToList())
            ApplyDefaultsMethod.MakeGenericMethod(clrType).Invoke(this, [modelBuilder]);

        EmsNamingConvention.Apply(modelBuilder);
    }

    /// <summary>Phân hệ cấu hình entity của mình ở đây (thường là ApplyConfigurationsFromAssembly).</summary>
    protected abstract void ConfigureModel(ModelBuilder modelBuilder);

    public void SetExpectedRowVersion<TEntity>(TEntity entity, byte[] expectedRowVersion) where TEntity : class, IHasRowVersion =>
        Entry(entity).Property(e => e.RowVersion).OriginalValue = expectedRowVersion;

    public void LockForUpdate<TEntity>(TEntity entity) where TEntity : class, IHasRowVersion
    {
        var entry = Entry(entity);
        if (entry.State == EntityState.Unchanged) entry.State = EntityState.Modified;
    }

    public void RecordAccess(string resourceType, Guid? resourceId, string action, object? details = null)
    {
        Guid? userId = _services.CurrentUser.IsAuthenticated ? _services.CurrentUser.UserId : null;
        AuditLogs.Add(AuditLog.Create(CurrentCompanyId, userId, resourceType, resourceId, action,
            details is null ? null : JsonSerializer.Serialize(details, JsonOptions),
            _services.Correlation.CorrelationId, _services.Clock.GetUtcNow()));
    }

    public void RecordAccess(Guid companyId, Guid? actorUserId, string resourceType, Guid? resourceId, string action, object? details = null) =>
        AuditLogs.Add(AuditLog.Create(companyId, actorUserId, resourceType, resourceId, action,
            details is null ? null : JsonSerializer.Serialize(details, JsonOptions),
            _services.Correlation.CorrelationId, _services.Clock.GetUtcNow()));

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var changes = BeforeSave();
        try
        {
            var saved = base.SaveChanges(acceptAllChangesOnSuccess);
            AfterSave(changes);
            return saved;
        }
        catch (DbUpdateException ex) when (TryGetUniqueViolation(ex, out var constraint))
        {
            throw new UniqueConstraintViolationException(constraint, ex);
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var changes = BeforeSave();
        try
        {
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            AfterSave(changes);
            return saved;
        }
        catch (DbUpdateException ex) when (TryGetUniqueViolation(ex, out var constraint))
        {
            throw new UniqueConstraintViolationException(constraint, ex);
        }
    }

    private void ApplyEntityDefaults<T>(ModelBuilder modelBuilder) where T : class
    {
        var builder = modelBuilder.Entity<T>();

        if (typeof(IHasRowVersion).IsAssignableFrom(typeof(T)))
            builder.Property<byte[]>(nameof(IHasRowVersion.RowVersion)).IsRowVersion();

        if (typeof(ICompanyScoped).IsAssignableFrom(typeof(T)))
        {
            var e = Expression.Parameter(typeof(T), "e");
            var filter = Expression.Lambda(
                Expression.Equal(
                    Expression.Property(e, nameof(ICompanyScoped.CompanyId)),
                    Expression.Property(Expression.Constant(this), nameof(CurrentCompanyId))),
                e);
            builder.HasQueryFilter(filter);
        }

        foreach (var foreignKey in builder.Metadata.GetForeignKeys())
            foreignKey.DeleteBehavior = DeleteBehavior.NoAction;
    }

    /// <summary>Báo người nghe (bộ nhớ tạm) sau khi lưu thành công; lỗi của người nghe không làm hỏng thao tác đã lưu.</summary>
    private void AfterSave(IReadOnlyCollection<Ems.BuildingBlocks.Application.Persistence.EntityChange> changes)
    {
        if (changes.Count == 0 || _services.ChangeListeners is not { } listeners) return;
        foreach (var listener in listeners)
        {
            try
            {
                listener.OnSaved(changes);
            }
            catch
            {
                // Bộ nhớ tạm hết hạn theo thời gian – không chặn nghiệp vụ.
            }
        }
    }

    private IReadOnlyCollection<Ems.BuildingBlocks.Application.Persistence.EntityChange> BeforeSave()
    {
        var changes = new HashSet<Ems.BuildingBlocks.Application.Persistence.EntityChange>();
        var now = _services.Clock.GetUtcNow();
        Guid? userId = _services.CurrentUser.IsAuthenticated ? _services.CurrentUser.UserId : null;
        var correlationId = _services.Correlation.CorrelationId;

        // Một lượt phát hiện thay đổi cho cả hai vòng (nhật ký + sự kiện) – trước đây mỗi vòng gọi Entries() một lần, mỗi lần quét toàn bộ.
        var tracked = ChangeTracker.Entries().ToList();
        var audits = new List<AuditLog>();
        foreach (var entry in tracked)
        {
            if (entry.Entity is AuditLog or OutboxEvent) continue;
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;

            if (entry.State == EntityState.Deleted && entry.Entity is not IHardDeletable)
                throw new InvalidOperationException($"Không được xóa cứng {entry.Metadata.ClrType.Name} (AGENTS.md quy tắc 10).");
            if (entry.State == EntityState.Modified && entry.Entity is IAppendOnly)
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} là bảng chỉ thêm, không được sửa.");

            changes.Add(new(entry.Metadata.ClrType.Name, ResolveCompanyId(entry.Entity)));
            if (entry.State == EntityState.Added && entry.Entity is ICreationAudited created) created.MarkCreated(now, userId);
            if (entry.State == EntityState.Modified && entry.Entity is IAuditable updated) updated.MarkUpdated(now, userId);

            audits.Add(AuditLog.Create(
                ResolveCompanyId(entry.Entity),
                userId,
                entry.Metadata.GetTableName() ?? entry.Metadata.ClrType.Name,
                (entry.Entity as Entity)?.Id,
                entry.State switch { EntityState.Added => "Create", EntityState.Deleted => "Delete", _ => "Update" },
                DescribeChanges(entry),
                correlationId,
                now));
        }

        var outbox = new List<OutboxEvent>();
        foreach (var entry in tracked)
        {
            if (entry.Entity is not Entity entity) continue;
            var events = entity.GetDomainEvents();
            if (events.Count == 0) continue;

            var sourceType = entry.Metadata.GetTableName() ?? entry.Metadata.ClrType.Name;
            foreach (var domainEvent in events)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    eventType = domainEvent.EventType,
                    eventId = domainEvent.EventId,
                    sourceType,
                    sourceId = entity.Id,
                    occurredAt = now,
                    // Giờ hẹn xử lý (vd giờ hẹn gửi thư): Worker tính cửa sổ thử lại từ mốc này, không từ lúc tạo (A7).
                    notBefore = domainEvent.NotBefore,
                    correlationId,
                    data = (object)domainEvent,
                }, JsonOptions);

                outbox.Add(OutboxEvent.Create(
                    ResolveCompanyId(entity), sourceType, entity.Id,
                    domainEvent.DeduplicationKey ?? $"{domainEvent.EventType}:{domainEvent.EventId:N}",
                    payload, now, userId, domainEvent.NotBefore));
            }
            entity.ClearDomainEvents();
        }

        AuditLogs.AddRange(audits);
        OutboxEvents.AddRange(outbox);
        return changes;
    }

    private Guid ResolveCompanyId(object entity) => entity switch
    {
        ICompanyScoped scoped => scoped.CompanyId,
        ICompanyRoot root => root.Id,
        _ => CurrentCompanyId,
    };

    /// <summary>Giá trị trước/sau dạng JSON cho Audit_Log_Before_After (FR-IAM-008).</summary>
    private static string? DescribeChanges(EntityEntry entry)
    {
        var before = new Dictionary<string, object?>();
        var after = new Dictionary<string, object?>();

        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (NonAuditedProperties.Contains(name) || property.Metadata.ClrType == typeof(byte[])) continue;
            var redacted = property.Metadata.FindAnnotation(ModelBuilderExtensions.AuditRedactedAnnotation)?.Value is true;

            switch (entry.State)
            {
                case EntityState.Added:
                    after[name] = redacted ? RedactedValue : property.CurrentValue;
                    break;
                case EntityState.Deleted:
                    before[name] = redacted ? RedactedValue : property.OriginalValue;
                    break;
                case EntityState.Modified when property.IsModified && !Equals(property.OriginalValue, property.CurrentValue):
                    before[name] = redacted ? RedactedValue : property.OriginalValue;
                    after[name] = redacted ? RedactedValue : property.CurrentValue;
                    break;
            }
        }

        if (before.Count == 0 && after.Count == 0) return null;
        return JsonSerializer.Serialize(new { before = before.Count > 0 ? before : null, after = after.Count > 0 ? after : null }, JsonOptions);
    }

    private static bool TryGetUniqueViolation(DbUpdateException ex, out string? constraint)
    {
        constraint = null;
        if (ex.InnerException is not SqlException { Number: 2601 or 2627 } sql) return false;

        // Thông điệp SQL Server có dạng: "... with unique index 'IX_...'" hoặc "... constraint 'UQ_...'".
        var start = sql.Message.IndexOf('\'');
        var end = start >= 0 ? sql.Message.IndexOf('\'', start + 1) : -1;
        if (start >= 0 && end > start) constraint = sql.Message[(start + 1)..end];
        return true;
    }
}
