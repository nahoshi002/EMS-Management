# 0005 · Kho tệp bằng chứng sau giao diện IFileStore

- **Trạng thái:** Đã chấp nhận 2026-11-22 (KT-04, NV-03 – chủ dự án)
- **Ngày:** 2026-11-06
- **Liên quan:** DOC, EQC; SQ05, SQ11; `Document_Version_Storage_Key`

## Bối cảnh

Tài liệu 07 yêu cầu “kho tệp riêng lưu bằng chứng có phiên bản”. `Document_Version` đã giữ số phiên bản và `Storage_Key`;
bản phát hành không được sửa nội dung. Hệ thống chạy trên máy chủ nội bộ.

## Các phương án

1. Kho đối tượng kiểu S3 tự host (MinIO, SeaweedFS…) – có versioning, object lock; cần kiểm tra giấy phép (MinIO dùng AGPL) và cách phát hành bản cộng đồng hiện tại trước khi chọn.
2. Thư mục trên NAS/ổ riêng, tệp ghi một lần với tên theo mã băm SHA-256 – đơn giản, sao lưu bằng snapshot của NAS; tự cài kiểm soát “không ghi đè”.
3. Lưu tệp trong SQL Server (FILESTREAM hoặc varbinary) – một chỗ sao lưu, nhưng CSDL phình to và dễ chạm giới hạn bản Express.

## Quyết định

Mã ứng dụng chỉ dùng `IFileStore` (Put trả `Storage_Key` và SHA-256, Get theo khóa, không có Overwrite/Delete).
Dev dùng thư mục cục bộ. **Production (KT-04, chốt 2026-11-22): phương án 2** – thư mục trên NAS của bệnh viện gắn vào máy chủ
(`EMS_FILES_DIR`), dùng `LocalFileStore` sẵn có; tài khoản của EMS trên NAS chỉ được tạo/ghi tệp mới, không được xóa hay sửa. Không dùng
phương án 1 (thêm dịch vụ phải vận hành, giấy phép AGPL) và phương án 3 (CSDL phình to, chạm giới hạn Express – VH-04).
Sao lưu kho tệp: đồng bộ chỉ thêm sau mỗi lần sao lưu log, bản sao giữ vĩnh viễn, chép sang NAS ở tòa nhà khác (VH-01).

## Hệ quả

- Tải tệp luôn đi qua API sau khi kiểm tra quyền và ghi Audit_Log (SQ11); không đưa đường dẫn trực tiếp cho trình duyệt.
- Lưu SHA-256 cùng `Document_Version` để phát hiện tệp bị thay đổi.
