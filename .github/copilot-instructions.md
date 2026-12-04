# Hướng dẫn cho GitHub Copilot · EMS NAH Management

Bản rút gọn của `AGENTS.md` ở gốc repo (đọc tệp đó để có đầy đủ). Áp dụng cho Copilot trong Visual Studio và VS Code.

## Bối cảnh

- Modular monolith: `src/Ems.Api`, `src/Ems.Worker`, `src/Ems.Application`, `src/Ems.Domain`, `src/Ems.Infrastructure`, `src/Ems.Contracts`; web React + TypeScript trong `web/`.
- C# .NET 10, EF Core 10, SQL Server; mỗi phân hệ một schema, thư mục mã trùng tên schema.
- Mô hình dữ liệu: `docs/model/Model_Data_Excerpt.json`. Tóm tắt từng phân hệ: `docs/modules/<MÃ>.md`. Sơ đồ: `docs/diagrams/mermaid/`.

## Luôn làm

- Trích mã FR/BR/sơ đồ cho mỗi quy tắc nghiệp vụ; không tự nghĩ ra quy tắc.
- Kiểm tra quyền và `Company_ID` tại API/use case.
- Ghi nghiệp vụ + `Audit_Log` + `Outbox_Event` trong cùng transaction; gọi hệ thống ngoài ở Worker.
- `Row_Version` → nhận `If-Match`, xung đột trả 409.
- Dùng `TimeProvider`, lưu `DateTimeOffset` UTC.
- Giữ nguyên tên bảng/cột SQL theo sổ dữ liệu; viết `[Security].[User]`, `[Service].[Case]`.
- Viết test cho mỗi nhánh alt/else và mỗi quyết định trên sơ đồ.

## Không bao giờ

- Xóa cứng dữ liệu nghiệp vụ, dùng cascade delete, hay thêm API sửa/xóa cho 12 bảng chỉ thêm.
- Tạo FK cho trường `*_Source_ID` / `*_Resource_ID`.
- Ghi `Delivered` khi chỉ có `Accepted_By_Provider`; tự gửi lại thư `Unknown`.
- Cho phép dùng thiết bị khi kết quả là `Undetermined`.
- Sửa tay thư mục `Generated/`, sửa test để cho qua, đưa secret vào repo.

Nếu việc phụ thuộc một mục “Chưa chốt” trong `docs/decisions/open-decisions.md`, nêu mã mục đó và hỏi trước khi viết mã.
