# Kiến trúc tổng quan

EMS là một ứng dụng mô-đun (modular monolith): một API và một Worker dùng chung SQL Server.
API ghi dữ liệu nghiệp vụ, `Audit_Log` và `Outbox_Event` trong một transaction; Worker đọc Outbox để làm việc nền.

```mermaid
flowchart TB
  web["Web React + TypeScript"]
  app["App React Native (GĐ 7)"]
  subgraph host["Máy chủ Docker nội bộ (Linux)"]
    proxy["Nginx: TLS, web tĩnh, chuyển tiếp /api"]
    api["ems-api · ASP.NET Core<br/>quyền + công ty, use case 19 phân hệ"]
    worker["ems-worker · .NET Worker<br/>Outbox có lease, email, nhắc hạn, đối soát"]
    files["Kho tệp (IFileStore)<br/>tệp bằng chứng có phiên bản"]
    sql[("SQL Server<br/>17 schema, 105 bảng<br/>nghiệp vụ + Audit_Log + Outbox_Event")]
    seq["Seq · log tập trung"]
  end
  ext["Hệ thống ngoài<br/>SMTP bệnh viện, ngân hàng, kế toán, máy chấm công"]
  backup["Bản sao lưu ngoài máy chủ"]
  web -->|HTTPS| proxy
  app -->|HTTPS| proxy
  proxy --> api
  api -->|đọc, ghi trong quyền| sql
  api --> files
  worker -->|nhận việc có lease| sql
  worker --> files
  worker -->|gửi email, tích hợp| ext
  api -.-> seq
  worker -.-> seq
  sql -->|sao lưu| backup
  files -->|nhân bản| backup
```

## Thành phần

| Thành phần | Vai trò | Ghi chú |
| --- | --- | --- |
| Nginx | TLS, phục vụ web tĩnh, chuyển `/api` vào API | Chứng chỉ nội bộ của bệnh viện |
| ems-api | Xác thực, phân quyền, use case, OpenAPI | Không gọi hệ thống ngoài trong transaction |
| ems-worker | Outbox, email, nhắc hạn, đối soát, nhập/xuất tệp tích hợp | Có thể chạy 2 bản nhờ lease |
| SQL Server | Dữ liệu giao dịch, Outbox, nhật ký | Ổ dữ liệu tách khỏi ổ hệ điều hành |
| Kho tệp | Tệp bằng chứng, văn bản, đính kèm | Lựa chọn theo ADR-0005 |
| Seq | Xem log có cấu trúc | Có thể thay bằng OpenTelemetry + Grafana |

## Ranh giới phân hệ

- 19 phân hệ là module logic trong cùng solution; thư mục mã trùng tên schema SQL.
- Gọi chéo phân hệ qua interface công khai của `Ems.Application` hoặc qua sự kiện Outbox; kiểm thử kiến trúc chặn truy cập phần nội bộ.
- Giao dịch liên phân hệ trong cùng CSDL có thể dùng chung transaction. Email, ngân hàng, hệ thống ngoài luôn đi qua Outbox và có mã đối soát (tài liệu 07, mục “Ranh giới giao dịch”).

## Xác thực và phân quyền

- Quyết định chọn tài khoản EMS hay đăng nhập AD/LDAP: KT-01 (`docs/decisions/open-decisions.md`).
- Web dùng cookie HttpOnly; app di động dùng access token ngắn hạn + refresh token.
- Quyền hành động = vai trò × phạm vi công ty × phạm vi hồ sơ × quyền trường (CL01). Kiểm tra lại tại API dù giao diện đã ẩn (AC12).
- Khóa tài khoản dùng `Session_Revocation`; nghỉ việc khóa quyền theo ngày hiệu lực, không xóa hồ sơ (SQ02, AC01).

## Thời gian

- Lưu UTC (`datetimeoffset`). Hiển thị và quy đổi ngày trên giấy tờ theo `Asia/Ho_Chi_Minh`.
- Mọi logic phụ thuộc thời điểm nhận `TimeProvider` để kiểm thử được.

## Quan sát và vận hành

- Log có cấu trúc (Serilog hoặc logging mặc định + OpenTelemetry) gửi về Seq; mỗi request có correlation id ghi cả vào `Audit_Log`.
- Health check `/health/live`, `/health/ready` cho API và Worker.
- Sao lưu SQL: full hằng ngày, log mỗi 15 phút, một bản sao ngoài máy chủ; thử khôi phục hằng tháng.
