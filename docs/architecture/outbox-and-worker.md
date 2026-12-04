# Outbox, Worker và gửi email

Căn cứ: SQ00, SQ08, AC14, CL12, ERD20; BR-EML-01 đến 05.

## Nguyên tắc

1. Use case ghi dữ liệu nghiệp vụ, `Audit_Log` và `Outbox_Event` trong **một** transaction SQL.
2. Worker nhận việc bằng lease; hai Worker chạy song song không nhận trùng một việc.
3. Không giữ transaction SQL trong lúc gọi SMTP, ngân hàng hay hệ thống ngoài.
4. Không có bảo đảm “gửi đúng một lần” qua dịch vụ ngoài (SQ08). Thay vào đó: chống tạo trùng bằng `Deduplication_Key`, và không tự gửi lại khi kết quả là `Unknown`.

## Trường dùng trong `[Communication].[Outbox_Event]`

`Outbox_Event_Source_Type`, `Outbox_Event_Source_ID` (liên kết đa loại), `Outbox_Event_Deduplication_Key`,
`Outbox_Event_Payload`, `Outbox_Event_State`, `Outbox_Event_Next_Attempt_At`, `Outbox_Event_Lease_Until`.

Giá trị `State` dưới đây là đề xuất (`Pending`, `Processing`, `Retry`, `Done`, `Failed`, `Needs_Reconciliation`); danh sách chính thức lấy từ sổ 06.

## Nhận việc có lease

```sql
-- @now truyền từ TimeProvider của ứng dụng; @batchSize, @leaseSeconds từ cấu hình
WITH due AS (
    SELECT TOP (@batchSize) *
    FROM [Communication].[Outbox_Event] WITH (ROWLOCK, UPDLOCK, READPAST)
    WHERE Outbox_Event_Next_Attempt_At <= @now
      AND (   Outbox_Event_State IN (N'Pending', N'Retry')
           OR (Outbox_Event_State = N'Processing' AND Outbox_Event_Lease_Until <= @now))
    ORDER BY Outbox_Event_Next_Attempt_At
)
UPDATE due
SET Outbox_Event_State      = N'Processing',
    Outbox_Event_Lease_Until = DATEADD(SECOND, @leaseSeconds, @now),
    Outbox_Event_Updated_At  = @now
OUTPUT inserted.Outbox_Event_ID,
       inserted.Outbox_Event_Source_Type,
       inserted.Outbox_Event_Source_ID,
       inserted.Outbox_Event_Payload;
```

Index gợi ý: `(Outbox_Event_State, Outbox_Event_Next_Attempt_At) INCLUDE (Outbox_Event_Lease_Until)`.

## Gửi một thư (theo SQ08)

1. Nhận `Outbox_Event` bằng lease như trên.
2. Transaction ngắn: thêm `Email_Attempt` (số lần thử tiếp theo, `Result` = đang gửi), commit.
3. Gọi dịch vụ email có timeout, ngoài transaction.
4. Ghi kết quả trong transaction mới:

| Phản hồi | Email_Attempt_Result | Email_Message_Status | Outbox_Event_State |
| --- | --- | --- | --- |
| Dịch vụ trả mã tiếp nhận | Accepted | Accepted_By_Provider | Done |
| Lỗi tạm thời rõ ràng (chưa gửi nội dung) | Failed_Temporary | giữ nguyên | Retry, `Next_Attempt_At` lùi dần; quá giới hạn → Failed |
| Lỗi vĩnh viễn (địa chỉ sai…) | Failed_Permanent | Failed | Done |
| Mất kết nối, timeout sau khi đã gửi nội dung | Unknown | Unknown | Needs_Reconciliation, tạo thông báo cho người vận hành |

5. Nếu Worker dừng giữa bước 2 và 4: lần nhận việc sau thấy `Email_Attempt` đang gửi mà không có kết quả → ghi `Unknown`, **không gửi lại**.
6. `Delivered`, `Bounced`, đã đọc chỉ ghi khi dịch vụ gửi sự kiện tương ứng; SMTP nội bộ thông thường không có các sự kiện này. Xử lý callback là transaction độc lập (AC14).

## Đối soát `Unknown`

- Màn hình cho người vận hành: danh sách thư `Unknown`, căn cứ (mã phản hồi, thời điểm, tóm tắt lỗi).
- Người vận hành chọn: xác nhận đã gửi (theo nhật ký máy chủ thư) hoặc cho phép gửi lại (tạo lần thử mới, ghi Audit_Log).

## Việc định kỳ khác của Worker

- Nhắc hạn giấy kiểm định, chứng chỉ (chỉ để chuẩn bị, không quyết định quyền dùng thiết bị).
- Tính mốc SLA (GĐ 6), nhập/xuất tệp tích hợp qua `Import_Batch`, `Integration_Message`.
- Mỗi việc định kỳ ghi `Notification_Deduplication_Key` hoặc `Outbox_Event_Deduplication_Key` để chạy lại không tạo trùng.
