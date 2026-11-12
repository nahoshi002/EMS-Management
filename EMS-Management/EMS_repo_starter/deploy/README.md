# Triển khai

## Dev (máy lập trình)

```bash
cp deploy/.env.example deploy/.env      # đổi mật khẩu
docker compose -f deploy/docker-compose.dev.yml --env-file deploy/.env up -d
```

| Dịch vụ | Địa chỉ |
| --- | --- |
| SQL Server | `localhost,1433` (user `sa`) |
| Mailpit – xem thư Worker gửi | http://localhost:8025 (SMTP `localhost:1025`) |
| Seq – xem log | http://localhost:5341 |

Kho tệp ở Dev dùng thư mục cục bộ (`IFileStore` dạng filesystem) cho tới khi chốt KT-04.
Chuỗi kết nối đặt bằng `dotnet user-secrets`, không ghi vào `appsettings.json`.

## UAT và production (máy chủ Linux nội bộ)

Sẽ bổ sung ở cuối GĐ 1:

- `docker-compose.prod.yml`: nginx, ems-api, ems-worker, kho tệp, seq; SQL Server chạy container hoặc máy ảo riêng.
- Image ứng dụng lấy từ registry nội bộ theo tag phiên bản, không dùng `latest`.
- Biến môi trường và chứng chỉ TLS lấy từ thư mục bí mật trên máy chủ, không nằm trong repo.
- Script sao lưu: SQL full hằng ngày, log 15 phút, bản sao ngoài máy chủ; script thử khôi phục.
- Quy trình nâng cấp: sao lưu → áp script migration `--idempotent` đã duyệt → đổi tag image → kiểm tra `/health/ready`.
