namespace Ems.SharedKernel.Domain;

/// <summary>
/// Sự kiện miền. Khi lưu, DbContext chuyển mỗi sự kiện thành một dòng <c>Outbox_Event</c>
/// trong cùng transaction với dữ liệu nghiệp vụ và <c>Audit_Log</c> (SQ00).
/// </summary>
public abstract record DomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    /// <summary>Tên loại sự kiện, Worker dùng để chọn bộ xử lý.</summary>
    public virtual string EventType => GetType().Name;

    /// <summary>
    /// Khóa chống trùng (<c>Outbox_Event_Deduplication_Key</c>). Mặc định <c>{EventType}:{EventId}</c>;
    /// ghi đè khi cần chống tạo trùng theo nghiệp vụ.
    /// </summary>
    public virtual string? DeduplicationKey => null;

    /// <summary>
    /// Thời điểm sớm nhất Worker được xử lý (<c>Outbox_Event_Next_Attempt_At</c>), vd thư hẹn giờ (FR-EML-008).
    /// Null = xử lý ngay.
    /// </summary>
    public virtual DateTimeOffset? NotBefore => null;
}
