# Triển khai

## Dev – chỉ hạ tầng (chạy API/Worker bằng `dotnet run`)

```bash
cp deploy/.env.example deploy/.env      # đổi mọi giá trị
docker compose -f deploy/docker-compose.dev.yml --env-file deploy/.env up -d
```

| Dịch vụ | Địa chỉ |
| --- | --- |
| SQL Server | `localhost,1433` (user `sa`) |
| Mailpit – xem thư Worker gửi | http://localhost:8025 (SMTP `localhost:1025`) |
| Seq – xem log | http://localhost:5341 |

Không có Docker: dùng SQL Server LocalDB, chuỗi kết nối đặt bằng `dotnet user-secrets` hoặc biến môi trường `ConnectionStrings__Ems`
(không ghi vào `appsettings.json`).

## Dev/thử nghiệm – toàn bộ hệ thống trong container

```bash
docker build -f src/Ems.Api/Dockerfile -t ems-api:local .
docker build -f src/Ems.Worker/Dockerfile -t ems-worker:local .
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d
```

API: http://localhost:5080 (`/health/ready`, tài liệu `/scalar`). Môi trường Development tự áp migration – chỉ dùng cho CSDL thử.
Danh mục nghiệp vụ (loại hợp đồng, loại quyết định…) của Worker truyền bằng biến môi trường, ví dụ `HumanResource__DecisionTypes__0__Code`.

## Script CSDL

`deploy/sql/<nn>_<Schema>.sql` = `dotnet ef migrations script --idempotent` của từng schema, chạy theo thứ tự số. Đọc trước khi chạy trên CSDL
dùng chung; chạy lại không lỗi (kiểm thử tích hợp `Idempotent_deploy_scripts_build_the_same_schema_and_can_run_twice`).

## UAT và production (máy chủ Linux nội bộ) – chưa làm

- `docker-compose.prod.yml`: nginx (TLS), ems-api, ems-worker, kho tệp, seq; SQL Server container hoặc máy ảo riêng.
- Image lấy từ registry nội bộ theo tag phiên bản, không dùng `latest` (chưa có địa chỉ registry – CI hiện chỉ build thử image).
- Biến môi trường và chứng chỉ TLS lấy từ thư mục bí mật trên máy chủ, không nằm trong repo.
- Sao lưu: SQL full hằng ngày, log 15 phút, bản sao ngoài máy chủ; script thử khôi phục.
- Nâng cấp: sao lưu → áp script `--idempotent` đã duyệt → đổi tag image → kiểm tra `/health/ready`.