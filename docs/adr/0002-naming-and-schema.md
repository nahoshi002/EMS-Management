# 0002 · Schema theo phân hệ, giữ tên SQL của sổ 06, rút gọn tên C#

- **Trạng thái:** Đã chấp nhận (áp dụng từ GĐ 1; chủ dự án xác nhận 2026-11-22 – KT-03)
- **Ngày:** 2026-11-06
- **Liên quan:** KT-03; tài liệu 07 mục “Cách sử dụng” (quy ước Pascal_Snake_Case)

## Bối cảnh

Sổ dữ liệu dùng tên Pascal_Snake_Case có tiền tố thực thể, ví dụ `Equipment_Certificate_Valid_Until_At`.
Một số tên bị lặp: `Document_Version_Version_Number`, `Email_Template_Version_Version_Number`.
Hai bảng trùng từ khóa T-SQL: `User`, `Case`.

## Các phương án

1. Giữ nguyên tên ở cả SQL và C# – truy vết 1:1, nhưng mã C# dài, trái quy ước .NET (cảnh báo CA1707).
2. Giữ nguyên tên SQL, rút gọn tên C# và map bằng `HasColumnName` do ModelGen sinh – mã gọn, truy vết qua cấu hình sinh tự động và chú thích XML.

## Quyết định

Chọn phương án 2. 17 schema SQL theo sổ 06 (`Organization`, `Security`, `Human_Resource`, `Attendance`, `Payroll`,
`Finance`, `Asset`, `Inventory`, `Purchase`, `Document`, `Training`, `Project`, `Risk`, `Customer`, `Service`,
`Communication`, `Platform`). SQL viết tay luôn ghi `[Schema].[Bảng]`.

## Hệ quả

- ModelGen là nơi duy nhất giữ quy tắc map tên; không viết tay cấu hình cột.
- Khi tìm kiếm theo tên trong sổ 06, tìm trong thư mục `Generated/` hoặc chú thích XML.
