---
applyTo: "src/**/*.cs"
description: "Quy ước C# cho API, Worker, Application, Domain, Infrastructure của EMS"
---

# Quy ước C# backend

## Phân lớp

- `Ems.Domain`: entity, enum trạng thái, quy tắc thuần. Không tham chiếu EF Core, ASP.NET Core hay thư viện I/O.
- `Ems.Application`: use case (command/query handler), mỗi phân hệ một thư mục. Gọi Domain, dùng interface cho kho dữ liệu, kho tệp, đồng hồ.
- `Ems.Infrastructure`: `EmsDbContext`, cấu hình EF theo phân hệ, triển khai `IFileStore`, SMTP.
- `Ems.Api`: endpoint mỏng: xác thực, map DTO, gọi use case, trả `ProblemDetails` khi lỗi.
- Phân hệ A không dùng lớp `internal` của phân hệ B; trao đổi qua interface công khai của Application hoặc qua Outbox.

## Entity

- Thuộc tính PascalCase bỏ tiền tố tên thực thể; tên cột gốc khai báo bằng `HasColumnName` trong cấu hình EF.
  Ví dụ `Equipment_Certificate_Valid_Until_At` → `ValidUntilAt`.
- `uniqueidentifier` → `Guid`; `datetimeoffset` → `DateTimeOffset`; `date` → `DateOnly`; `rowversion` → `byte[]` với `IsRowVersion()`.
- Setter của trường trạng thái để `private`; đổi trạng thái qua phương thức có kiểm tra điều kiện, ném `DomainException` có mã lỗi.
- Mọi entity (trừ `Company`) có `CompanyId`; `EmsDbContext` áp bộ lọc toàn cục theo công ty của phiên.

## Use case

- Một use case = một transaction. Ghi `Audit_Log` và `Outbox_Event` trong transaction đó.
- Kiểm tra quyền ở đầu use case (vai trò + công ty + hồ sơ + trường), không dựa vào UI.
- Trả kết quả có kiểu (`Result<T>` hoặc tương đương), không dùng exception cho lỗi nghiệp vụ dự kiến.
- Chú thích mã FR/BR/sơ đồ ở đầu handler: `// SQ06, BR-EQC-03`.

## API

- Route: `/api/{phan-he}/{tai-nguyen}`; JSON camelCase; enum dạng chuỗi; thời gian ISO 8601 có offset.
- Lỗi: `ProblemDetails` có `code` nghiệp vụ ổn định (vd `EQC_UNDETERMINED`).
- `GET` trả `ETag` từ `Row_Version`; `PUT/PATCH` yêu cầu `If-Match`; xung đột → 409.
- Việc chạy nền trả `202 Accepted` kèm mã công việc.

## Worker

- `BackgroundService` + `PeriodicTimer`; nhận việc theo mẫu lease trong `docs/architecture/outbox-and-worker.md`.
- Mọi lời gọi ra ngoài có timeout, ghi kết quả từng lần thử; không giữ transaction SQL trong lúc gọi ra ngoài.
