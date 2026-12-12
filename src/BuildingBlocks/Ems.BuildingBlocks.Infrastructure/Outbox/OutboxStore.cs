using System.Text.Json;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Infrastructure.Persistence.SharedTables;
using Microsoft.EntityFrameworkCore;

namespace Ems.BuildingBlocks.Infrastructure.Outbox;

/// <summary>Một việc Outbox đã nhận bằng lease.</summary>
public sealed record ClaimedOutboxEvent(
    Guid Id, Guid CompanyId, string SourceType, Guid SourceId, string Payload, DateTimeOffset CreatedAt, Guid? CreatedByUserId)
{
    /// <summary>
    /// Hạn lease lúc nhận việc = thẻ giữ việc (A8, SQ08): gia hạn / ghi hoàn tất chỉ khi dòng còn đúng hạn này – Worker khác nhận lại sau khi lease hết
    /// thì hạn đổi, Worker cũ không ghi đè được kết quả.
    /// </summary>
    public DateTimeOffset LeaseUntil { get; init; }

    /// <summary>Thời điểm hẹn xử lý ghi trong phong bì (<c>notBefore</c>, vd giờ hẹn gửi thư – FR-EML-008); null nếu sự kiện không hẹn.</summary>
    public DateTimeOffset? NotBefore
    {
        get
        {
            try
            {
                using var doc = JsonDocument.Parse(Payload);
                return doc.RootElement.TryGetProperty("notBefore", out var at) && at.ValueKind == JsonValueKind.String
                                                                                   && at.TryGetDateTimeOffset(out var value)
                    ? value
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Mốc bắt đầu cửa sổ thử lại (A7, SQ08): giờ hẹn xử lý nếu sau lúc tạo, không phải lúc tạo – thư hẹn gửi sau 48 giờ vẫn được thử lại đủ cửa sổ
    /// tính từ giờ hẹn.
    /// </summary>
    public DateTimeOffset RetryWindowStart => NotBefore is { } at && at > CreatedAt ? at : CreatedAt;

    /// <summary>Đọc <c>eventType</c> trong phong bì JSON do EmsDbContext ghi.</summary>
    public string EventType
    {
        get
        {
            try
            {
                using var doc = JsonDocument.Parse(Payload);
                return doc.RootElement.TryGetProperty("eventType", out var type) ? type.GetString() ?? string.Empty : string.Empty;
            }
            catch (JsonException)
            {
                return string.Empty;
            }
        }
    }

    private static readonly JsonSerializerOptions ReadOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    /// <summary>Đọc phần <c>data</c> (thân sự kiện miền) của phong bì thành kiểu <typeparamref name="T"/>; null nếu không đọc được.</summary>
    public T? ReadData<T>() where T : class
    {
        try
        {
            using var doc = JsonDocument.Parse(Payload);
            return doc.RootElement.TryGetProperty("data", out var data)
                ? data.Deserialize<T>(ReadOptions)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Kết quả xử lý một việc; Worker cập nhật Outbox_Event_State tương ứng.</summary>
public enum OutboxHandleResult
{
    Done,
    Retry,
    Failed,
    /// <summary>Không biết kết quả gọi ra ngoài (vd email Unknown): chờ đối soát, không tự gửi lại (SQ08).</summary>
    NeedsReconciliation,
}

/// <summary>Bộ xử lý một loại sự kiện Outbox. Không giữ transaction SQL trong lúc gọi hệ thống ngoài.</summary>
public interface IOutboxMessageHandler
{
    string EventType { get; }

    Task<OutboxHandleResult> HandleAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken);

    /// <summary>
    /// Hết cửa sổ thử lại (A7, SQ08): Worker chuyển việc sang Failed và gọi hàm này để bộ xử lý đưa hồ sơ nghiệp vụ về trạng thái cuối (vd thư → Failed /
    /// Unknown để đợt gửi kết thúc được). Không gọi lại hệ thống ngoài ở đây. Mặc định không làm gì.
    /// </summary>
    Task OnRetryExhaustedAsync(ClaimedOutboxEvent message, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Nhận việc có lease theo docs/architecture/outbox-and-worker.md; hai Worker chạy song song không nhận trùng.</summary>
public sealed class OutboxStore(SharedDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<ClaimedOutboxEvent>> ClaimAsync(int batchSize, TimeSpan lease, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var leaseSeconds = (int)lease.TotalSeconds;

        return await db.Database.SqlQuery<ClaimedOutboxEvent>($"""
            WITH due AS (
                SELECT TOP ({batchSize}) *
                FROM [Communication].[Outbox_Event] WITH (ROWLOCK, UPDLOCK, READPAST)
                WHERE Outbox_Event_Next_Attempt_At <= {now}
                  AND (   Outbox_Event_State IN (N'Pending', N'Retry')
                       OR (Outbox_Event_State = N'Processing' AND Outbox_Event_Lease_Until <= {now}))
                ORDER BY Outbox_Event_Next_Attempt_At
            )
            UPDATE due
            SET Outbox_Event_State       = N'Processing',
                Outbox_Event_Lease_Until = DATEADD(SECOND, {leaseSeconds}, {now}),
                Outbox_Event_Updated_At  = {now}
            OUTPUT inserted.Outbox_Event_ID          AS Id,
                   inserted.Company_ID               AS CompanyId,
                   inserted.Outbox_Event_Source_Type AS SourceType,
                   inserted.Outbox_Event_Source_ID   AS SourceId,
                   inserted.Outbox_Event_Payload     AS Payload,
                   inserted.Outbox_Event_Created_At  AS CreatedAt,
                   inserted.Outbox_Event_Created_By_User_ID AS CreatedByUserId,
                   inserted.Outbox_Event_Lease_Until AS LeaseUntil;
            """).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Gia hạn lease ngay trước khi xử lý một việc của lô (việc cuối lô có thể bắt đầu sau khi lease của lô hết). Chỉ gia hạn khi Worker này còn giữ việc:
    /// đúng hạn lease <paramref name="heldUntil"/> và hạn chưa qua – hết hạn thì Worker khác có thể đã nhận lại: trả null, bỏ qua việc này (không xử lý trùng).
    /// Gia hạn được → trả hạn mới (thẻ giữ việc mới).
    /// </summary>
    public async Task<DateTimeOffset?> RenewLeaseAsync(Guid id, DateTimeOffset heldUntil, TimeSpan lease, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        DateTimeOffset? until = now.Add(lease);
        DateTimeOffset? held = heldUntil;
        var renewed = await db.OutboxEvents
            .Where(e => e.Id == id && e.State == OutboxStates.Processing && e.LeaseUntil == held && e.LeaseUntil > now)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.LeaseUntil, until).SetProperty(e => e.UpdatedAt, now), cancellationToken) == 1;
        return renewed ? until : null;
    }

    /// <summary>
    /// Đánh dấu Done nhiều việc trong một lệnh (sự kiện không có bộ xử lý – không cần gia hạn lease từng việc). Chỉ việc Worker này còn giữ (đúng hạn lease
    /// lúc nhận – A8).
    /// </summary>
    public async Task CompleteManyAsync(IReadOnlyCollection<ClaimedOutboxEvent> events, CancellationToken cancellationToken)
    {
        if (events.Count == 0) return;
        var now = clock.GetUtcNow();
        foreach (var group in events.GroupBy(e => e.LeaseUntil))
        {
            var ids = group.Select(e => e.Id).ToList();
            DateTimeOffset? held = group.Key;
            await db.OutboxEvents
                .Where(e => ids.Contains(e.Id) && e.State == OutboxStates.Processing && e.LeaseUntil == held)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.State, OutboxStates.Done)
                    .SetProperty(e => e.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(e => e.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(e => e.UpdatedAt, now), cancellationToken);
        }
    }

    /// <summary>
    /// Ghi kết quả xử lý (A8, SQ08): chỉ khi việc còn <c>Processing</c> với đúng hạn lease <paramref name="heldUntil"/> mà Worker này đang giữ. Lease đã hết
    /// và Worker khác đã nhận lại (hạn đổi) hoặc đã ghi kết quả → trả false, không ghi đè; trạng thái giữ theo Worker đang giữ việc.
    /// </summary>
    public async Task<bool> CompleteAsync(Guid id, DateTimeOffset heldUntil, OutboxHandleResult result, DateTimeOffset? nextAttemptAt,
        CancellationToken cancellationToken)
    {
        DateTimeOffset? held = heldUntil;
        var state = result switch
        {
            OutboxHandleResult.Done => OutboxStates.Done,
            OutboxHandleResult.Retry => OutboxStates.Retry,
            OutboxHandleResult.Failed => OutboxStates.Failed,
            _ => OutboxStates.NeedsReconciliation,
        };
        var now = clock.GetUtcNow();

        return await db.OutboxEvents
            .Where(e => e.Id == id && e.State == OutboxStates.Processing && e.LeaseUntil == held)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.State, state)
                .SetProperty(e => e.LeaseUntil, (DateTimeOffset?)null)
                .SetProperty(e => e.NextAttemptAt, nextAttemptAt)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken) == 1;
    }
}
