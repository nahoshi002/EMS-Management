# 0005 · Kho tệp bằng chứng sau giao diện IFileStore

- **Trạng thái:** Đề xuất (chờ KT-04, NV-03)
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
Dev dùng thư mục cục bộ. Chọn triển khai production khi chốt KT-04.

## Hệ quả

- Tải tệp luôn đi qua API sau khi kiểm tra quyền và ghi Audit_Log (SQ11); không đưa đường dẫn trực tiếp cho trình duyệt.
- Lưu SHA-256 cùng `Document_Version` để phát hiện tệp bị thay đổi.
