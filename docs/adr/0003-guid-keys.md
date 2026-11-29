# 0003 · Khóa GUID sinh tuần tự theo cách SQL Server sắp xếp

- **Trạng thái:** Đề xuất
- **Ngày:** 2026-11-06
- **Liên quan:** 105 khóa chính `uniqueidentifier` trong sổ 06

## Bối cảnh

Mọi khóa chính là `uniqueidentifier`. GUID ngẫu nhiên làm khóa clustered gây phân mảnh index khi chèn nhiều.
SQL Server so sánh `uniqueidentifier` theo nhóm byte cuối trước, nên GUID “có thứ tự thời gian” kiểu UUID v7
(`Guid.CreateVersion7()`) không tăng dần theo cách SQL Server sắp xếp.

## Các phương án

1. GUID ngẫu nhiên (`Guid.NewGuid()`) – đơn giản, phân mảnh index.
2. UUID v7 – tăng dần với hệ khác, nhưng không tăng dần trong SQL Server.
3. GUID tuần tự kiểu SQL Server: bộ sinh mặc định của EF Core provider SQL Server, hoặc `NEWSEQUENTIALID()` ở CSDL.

## Quyết định

Chọn phương án 3, dùng bộ sinh mặc định của EF Core cho khóa `Guid` (sinh phía ứng dụng nên biết khóa trước khi lưu, tiện cho Outbox và Audit_Log).

## Hệ quả

- Không gán `Guid.NewGuid()` hay `Guid.CreateVersion7()` thủ công cho khóa chính.
- Script nhập dữ liệu cũ dùng `NEWSEQUENTIALID()` hoặc gọi qua ứng dụng.
