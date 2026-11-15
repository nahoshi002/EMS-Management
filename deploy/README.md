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

## UAT và production (máy chủ Linux nội bộ)

Quyết định 2026-11-13: image trên **GHCR**; **SQL Server ở máy chủ riêng**; đăng nhập **chỉ qua OIDC** (KT-01); phát hành theo tag phiên bản.

| Thành phần | Ở đâu |
| --- | --- |
| `ems-web` | nginx không root: SPA React, TLS (cổng 443), chuyển `/api`, `/health` tới ems-api; HTTP 80 chỉ chuyển hướng HTTPS |
| `ems-api`, `ems-worker` | `ASPNETCORE_ENVIRONMENT=Production`, không tự migrate, không có Dev-Token/Scalar/OpenAPI |
| SQL Server | máy chủ riêng (bản quyền Standard, DBA sao lưu) – không chạy trong compose |
| Tệp (DOC, minh chứng) | `EMS_FILES_DIR` (thư mục cục bộ/NAS – chốt theo KT-04), sao lưu cùng CSDL |
| Bí mật | `EMS_SECRETS_DIR` (vd `/etc/ems`, quyền 700): `ems.env`, `certs/tls.crt`, `certs/tls.key` |

### Phát hành image (CI, job `docker`)

| Sự kiện | Tag image | Dùng cho |
| --- | --- | --- |
| push `develop` (CI đạt) | `develop-<7 ký tự sha>` | UAT |
| git tag `vX.Y.Z` trỏ vào commit trên `master` | `X.Y.Z` | production |
| PR, push `master` không tag | chỉ build thử, không đẩy | – |

Image: `ghcr.io/<chủ-repo>/ems-api`, `ems-worker`, `ems-web` (private). Không dùng `latest`. Phát hành production:
`git tag v1.0.0 <commit-trên-master> && git push origin v1.0.0`.

### Chuẩn bị máy chủ (một lần)

1. Cài Docker Engine + compose plugin; mở cổng 80/443 trong mạng nội bộ.
2. Tạo token GitHub **chỉ đọc** (`read:packages`) cho máy chủ; `docker login ghcr.io -u <tài-khoản> --password-stdin`.
3. `mkdir -p /etc/ems/certs && chmod 700 /etc/ems`; chép `deploy/prod/ems.env.example` → `/etc/ems/ems.env` (chmod 600) và điền;
   đặt chứng chỉ TLS nội bộ vào `/etc/ems/certs/` (người dùng nginx uid 101 phải đọc được `tls.key`).
4. Chép `deploy/prod/compose.env.example` → `/etc/ems/compose.env`, đặt `EMS_IMAGE_TAG`, `EMS_SERVER_NAME`, `EMS_FILES_DIR`.
5. DBA tạo CSDL + tài khoản ứng dụng (đọc/ghi dữ liệu, không `db_owner`), chạy `deploy/sql/*.sql` theo thứ tự số.

### Chạy / nâng cấp / quay lui

```bash
C="docker compose -f deploy/docker-compose.prod.yml --env-file /etc/ems/compose.env"
$C pull && $C up -d                      # chạy hoặc nâng cấp sau khi đổi EMS_IMAGE_TAG
curl -fsS https://ems.nah.local/health/ready
```

Nâng cấp: sao lưu CSDL + thư mục tệp → DBA áp script `deploy/sql` (`--idempotent`) của phiên bản mới đã duyệt → đổi `EMS_IMAGE_TAG` →
`pull` + `up -d` → kiểm tra `/health/ready` và đăng nhập. Quay lui: đặt lại tag cũ (script idempotent chỉ thêm, không xóa cột/bảng).

### Còn mở

- **Đăng nhập (KT-01):** chưa có nhà cung cấp OIDC → UAT/production chưa đăng nhập được; điền `Auth__Jwt__Authority/Issuer/Audience` khi chốt.
- **Kho tệp (KT-04):** chưa chốt NAS/đối tượng lưu trữ – tạm thư mục gắn vào container.
- **Nhật ký:** API/Worker ghi log ra stdout (docker `json-file`, xoay vòng 10 × 50 MB); chưa tích hợp Seq/ELK.
- **Sao lưu:** SQL full hằng ngày, log 15 phút, đồng bộ kho tệp ngay sau mỗi lần sao lưu log, bản sao ngoài máy chủ, diễn tập khôi phục định kỳ – script `deploy/backup/`, đối soát `tools/RestoreCheck`, sổ tay `docs/plan/backup-restore-runbook.md` (NFR-DATA-002).