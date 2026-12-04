# 0004 · Outbox trong SQL Server, không dùng message broker

- **Trạng thái:** Đề xuất
- **Ngày:** 2026-11-06
- **Liên quan:** SQ00, SQ08, AC14, ERD20; bảng `Outbox_Event`

## Bối cảnh

Mô hình đã có `Outbox_Event` với `Lease_Until`, `Next_Attempt_At`, `Deduplication_Key`. Tài liệu 07 yêu cầu trạng thái nghiệp vụ và Outbox ghi cùng giao dịch SQL, Worker nhận việc có lease và giới hạn thử lại.
Khối lượng việc nền của một bệnh viện (email, nhắc hạn, tích hợp tệp) ở mức vài nghìn việc mỗi ngày.

## Các phương án

1. RabbitMQ hoặc broker khác – thêm một hệ thống phải vận hành, sao lưu, giám sát; vẫn cần Outbox để ghi cùng transaction.
2. Outbox trong SQL Server, Worker đọc bằng `UPDATE … OUTPUT` với `READPAST`.

## Quyết định

Chọn phương án 2. Mẫu truy vấn và quy trình gửi email trong `docs/architecture/outbox-and-worker.md`.

## Hệ quả

- Ít thành phần vận hành; sao lưu SQL đã bao gồm hàng đợi.
- Cần index cho truy vấn nhận việc và dọn dữ liệu Outbox đã xong theo lịch.
- Nếu sau này cần tích hợp sự kiện với nhiều hệ thống, có thể thêm broker phía sau Worker mà không đổi use case.
