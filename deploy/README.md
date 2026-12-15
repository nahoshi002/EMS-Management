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

## Thử trên máy khách – toàn bộ hệ thống trong container

Lấy mã từ GitHub về một máy bất kỳ có Docker rồi chạy cả hệ thống (SQL Server, API, Worker, web, hộp thư giả Mailpit) bằng **một lệnh**.
Image dựng ngay trên máy (không cần quyền đọc GHCR). Môi trường Development: tự tạo bảng, công ty NAH, tài khoản `admin`, có đăng nhập
nhanh Dev-Token – **chỉ để thử, không dùng cho dữ liệu thật** (UAT/production: mục bên dưới).

**Yêu cầu máy:** Docker Desktop (Windows bật WSL 2) hoặc Docker Engine + compose plugin; RAM trống ≥ 4 GB (SQL Server cần ≥ 2 GB);
đĩa trống ≥ 10 GB; lần đầu cần internet để tải image (.NET SDK, Node, SQL Server…). Image SQL Server chỉ có bản x64: máy Apple Silicon/ARM
chạy qua giả lập (bật Rosetta trong Docker Desktop), chậm hơn.

```bash
git clone <địa-chỉ-repo> EMS && cd EMS
git checkout develop
powershell -ExecutionPolicy Bypass -File deploy/new-env.ps1   # Linux/macOS: bash deploy/new-env.sh
#   → tạo deploy/.env với mật khẩu SQL, khóa ký, khóa chủ, mật khẩu admin ngẫu nhiên (không lên GitHub). Cho máy khác trong LAN thử:
#     thêm -TestHost <IP máy này> (bash: bash deploy/new-env.sh <IP>). Tự điền tay thì chép deploy/.env.example thành deploy/.env.
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env ps   # chờ ems-api "healthy"
```

Lần đầu dựng image mất khoảng 5–15 phút; API khởi động lần đầu (tạo bảng) khoảng 1–2 phút.

| Địa chỉ | Dùng để |
| --- | --- |
| https://localhost:8443 | Web EMS. Chứng chỉ tự ký → trình duyệt cảnh báo, chọn "Nâng cao → Tiếp tục". Gõ thẳng cổng 8443 (cổng 8080 chuyển hướng sang 443 mặc định) |
| http://localhost:5080/scalar | Tài liệu API; app di động (Expo Go) trỏ máy chủ `<IP máy>:5080` |
| http://localhost:8025 | Mailpit – xem thư Worker gửi |
| http://localhost:5341 | Seq (xem log, nếu cần) |

**Đăng nhập:** "Đăng nhập nhanh (Dev-Token)" với mã công ty `NAH`, tên đăng nhập `admin` (không mật khẩu). Hoặc "Đăng nhập bằng tài khoản
EMS": `admin` + mật khẩu ở dòng `EMS_ADMIN_INITIAL_PASSWORD` trong `deploy/.env` (buộc đổi ở lần đầu; chỉ áp khi chạy lần đầu trên CSDL mới).

**Dữ liệu mẫu** (đơn vị, nhân viên, tài khoản lãnh đạo/nhân viên, quy trình duyệt 2 cấp – xem `tools/dev-seed/README.md`): sau khi ems-api
"healthy" và ems-worker đang chạy, trên Windows chạy `powershell -File tools/dev-seed/seed-dev.ps1` (Linux/macOS: `pwsh`). Script gọi API
`http://localhost:5080`; chỉ chạy một lần trên CSDL mới.

**Tham số nghiệp vụ / tích hợp:** `new-env` tạo thêm `deploy/ems.env`. Đây là bản sao mẫu đầy đủ `deploy/prod/ems.env.example`, gồm mọi
tham số API và Worker đọc. Điền dần khi có dữ liệu: SMTP, Zalo, SmartCA, Google Maps, danh mục loại hồ sơ, loại hợp đồng… rồi chạy lại
`up -d`. Các tham số riêng của máy thử (CSDL, đăng nhập, Mailpit) do compose đặt và luôn thắng giá trị trong tệp này. Tham số đánh dấu
[màn hình] cũng sửa được ở Quản trị → Cấu hình hệ thống. Giá trị lưu trên màn hình thắng giá trị trong tệp.

**Cho máy khác trong LAN cùng thử:** đặt `EMS_TEST_HOST=<IP máy chạy Docker>` trong `deploy/.env`, chạy lại lệnh `up -d`, (chứng chỉ thử được tạo lại cho IP mới, ems-web tự nạp trong khoảng 30 giây), mở tường lửa cổng
8443 (web) và 5080 (app). Người thử mở `https://<IP>:8443`.

| Việc | Lệnh (thêm `-f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env` sau `docker compose`) |
| --- | --- |
| Xem log | `docker compose … logs -f ems-api ems-worker` |
| Cập nhật mã mới | `git pull` rồi `docker compose … up -d --build` |
| Dừng (giữ dữ liệu) | `docker compose … down` |
| Xóa sạch để thử lại từ đầu | `docker compose … down -v` (xóa CSDL, tệp, chứng chỉ thử – không hoàn tác được) |

Lưu ý: khóa ký token đăng nhập ở Development tạo lại khi container ems-api được tạo lại (sau `up --build`) → người thử phải đăng nhập lại.
Thông báo đẩy, SMS, Zalo ở Development chỉ ghi tệp trong container, không gửi thật.
Danh mục nghiệp vụ mẫu (loại hợp đồng, loại quyết định…) lấy từ `appsettings.Development.json`; đổi bằng biến môi trường, ví dụ
`HumanResource__DecisionTypes__0__Code`.

**Kiểm thử tự động (Playwright) trên CSDL riêng `EMS_E2E`** (2026-12-13) – dữ liệu thử không lẫn vào CSDL `EMS` dùng để giới thiệu:

1. Bật bộ kiểm thử (API cổng 5081 + Worker, cùng SQL Server/Mailpit, kho tệp riêng): `docker compose … --profile e2e up -d`.
2. Nạp dữ liệu mẫu MỘT lần: `powershell -File tools/dev-seed/seed-dev.ps1 -Api http://localhost:5081`.
3. Chạy: `npm --prefix web run e2e:docker` (thêm `-- e2e/<tên>.e2e.ts` để chạy một bài). Vite riêng ở cổng 5174; IP máy chấm công tự đẩy
   (cổng mạng Docker) và địa chỉ máy giả lập (`host.docker.internal`) được tự dò.
4. Tắt khi xong: `docker compose … --profile e2e stop ems-api-e2e ems-worker-e2e`. Làm mới từ đầu: dừng hai container, xóa CSDL `EMS_E2E` và
   volume `deploy_ems-files-e2e`, rồi lặp lại bước 1–2.

**Diễn tập sao lưu – khôi phục trên máy thử:** `deploy/backup/restore-drill.ps1` chạy được với SQL Server trong Docker (`-SqlUser sa`, mật khẩu
trong biến `SQLCMDPASSWORD`, `-ServerBackupDir /var/opt/mssql/backup`, `-TrustServerCertificate`) – xem
[sổ tay sao lưu – khôi phục](../docs/plan/backup-restore-runbook.md) mục 5.

### App điện thoại qua Expo Go (profile `mobile`)

Máy chủ Expo (Metro) chạy trong container `ems-mobile`. App vẫn chạy trên điện thoại; container chỉ phát mã JS. Tiếng Anh: Expo dev server for Expo Go.

```bash
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env --profile mobile up -d --build ems-mobile
```

1. Điện thoại cùng Wi-Fi mở **Expo Go** → *Enter URL manually* → `exp://<EMS_TEST_HOST>:8081`.
2. Màn đăng nhập: máy chủ `<EMS_TEST_HOST>:5080`.
3. Tường lửa Windows mở cổng 8081 và 5080 cho mạng Private (quản trị máy làm).

Mã app chép vào image lúc dựng: sửa mã thì chạy lại lệnh trên (có `--build`). Cần tự tải lại khi sửa mã thì chạy `npm --prefix mobile start` trên máy thay cho container.

**Ổ đĩa:** mỗi lần dựng image, ổ ảo của Docker Desktop (`%LOCALAPPDATA%\Docker\vm-data\DockerDesktop.raw`) phình thêm. Ổ C: đầy thì Docker chuyển sang chỉ đọc
(lỗi `read-only file system`, API không ghi được tệp). Dọn bằng `docker builder prune -af` và `docker image prune -af` (không xóa volume dữ liệu);
nên chuyển *Disk image location* sang ổ khác trong Docker Desktop → Settings → Resources → Advanced.

## Script CSDL

`deploy/sql/<nn>_<Schema>.sql` = `dotnet ef migrations script --idempotent` của từng schema, chạy theo thứ tự số. Đọc trước khi chạy trên CSDL
dùng chung; chạy lại không lỗi (kiểm thử tích hợp `Idempotent_deploy_scripts_build_the_same_schema_and_can_run_twice`).

## UAT và production (máy chủ Linux nội bộ)

Quyết định 2026-11-13: image trên **GHCR**; **SQL Server ở máy chủ riêng**; đăng nhập **chỉ qua OIDC** (KT-01); phát hành theo tag phiên bản.

| Thành phần | Ở đâu |
| --- | --- |
| `ems-web` | nginx không root: SPA React, TLS (cổng 443), chuyển `/api`, `/health` và đăng nhập (`/connect`, `/account`, `/.well-known`) tới ems-api; HTTP 80 chỉ chuyển hướng HTTPS |
| `ems-api`, `ems-worker` | `ASPNETCORE_ENVIRONMENT=Production`, không tự migrate, không có Dev-Token/Scalar/OpenAPI |
| SQL Server | máy chủ riêng, DBA sao lưu – không chạy trong compose. UAT: bản Developer; production: Express hoặc Standard theo dung lượng đo trên UAT (VH-04) |
| Tệp (DOC, minh chứng) | `EMS_FILES_DIR` = thư mục trên NAS gắn vào máy chủ (KT-04, ADR-0005); tài khoản EMS chỉ ghi thêm, không xóa; sao lưu cùng CSDL |
| Bí mật | `EMS_SECRETS_DIR` (vd `/etc/ems`, quyền 700): `ems.env`, `certs/tls.crt`, `certs/tls.key`, `oidc/signing.pfx`, `oidc/encryption.pfx` |

### Phát hành image (CI, job `docker`)

| Sự kiện | Tag image | Dùng cho |
| --- | --- | --- |
| push `develop` (CI đạt) | `develop-<7 ký tự sha>` | UAT |
| git tag `vX.Y.Z` trỏ vào commit trên `master` | `X.Y.Z` | production |
| PR, push `master` không tag | chỉ build thử, không đẩy | – |

Image: `ghcr.io/<chủ-repo>/ems-api`, `ems-worker`, `ems-web` (private). Không dùng `latest`. Phát hành production:
`git tag v1.0.0 <commit-trên-master> && git push origin v1.0.0`.

### Chuẩn bị máy chủ (một lần)

Dựng UAT: làm theo thứ tự trong `deploy/uat/README.md` (kèm `deploy/uat/preflight.sh` kiểm tra trên máy chủ, `tools/uat/check-remote.mjs`
kiểm tra từ máy trạm và `tools/uat/accounts.mjs` tạo tài khoản người thử).

1. Cài Docker Engine + compose plugin; mở cổng 80/443 trong mạng nội bộ.
2. Tạo token GitHub **chỉ đọc** (`read:packages`) cho máy chủ; `docker login ghcr.io -u <tài-khoản> --password-stdin`.
3. `mkdir -p /etc/ems/certs && chmod 700 /etc/ems`; chép `deploy/prod/ems.env.example` → `/etc/ems/ems.env` (chmod 600) và điền;
   đặt chứng chỉ TLS nội bộ vào `/etc/ems/certs/` (người dùng nginx uid 101 phải đọc được `tls.key`); tạo chứng chỉ token OIDC vào
   `/etc/ems/oidc/` (mục **Đăng nhập** bên dưới).
4. Chép `deploy/prod/compose.env.example` → `/etc/ems/compose.env`, đặt `EMS_IMAGE_TAG`, `EMS_SERVER_NAME`, `EMS_FILES_DIR`.
5. DBA tạo CSDL + tài khoản ứng dụng (đọc/ghi dữ liệu, không `db_owner`), chạy `deploy/sql/*.sql` theo thứ tự số.

### Đăng nhập (KT-01)

Chốt 2026-11-22: tài khoản riêng của EMS, máy chủ OIDC **ngay trong ems-api** (OpenIddict, ADR-0006); nối AD bệnh viện (SSO) làm sau.
nginx chuyển `/connect/`, `/account/`, `/.well-known/` tới ems-api; web, cổng khách hàng và app di động đăng nhập bằng mã ủy quyền + PKCE.

| Hạng mục | Giá trị |
| --- | --- |
| Mật khẩu | tối thiểu 8 ký tự, ≥ 1 chữ in hoa, ≥ 1 ký tự đặc biệt; buộc đổi lần đầu; nhắc trước 15 ngày, bắt buộc đổi sau 6 tháng |
| Nhập sai | 5 lần → khóa 5 phút; sai tiếp sau mỗi lần hết khóa → 10, 15, 30, 60 phút → cảnh báo → khóa vĩnh viễn (quản trị mở khóa) |
| Thời hạn | access token 60 phút, refresh token 14 ngày (xoay vòng), phiên trang đăng nhập 8 giờ |
| Cấp lại mật khẩu | quản trị bấm **Cấp mật khẩu tạm** (quyền `IAM.User.ResetPassword`); không có "quên mật khẩu" qua email |

**Chứng chỉ ký và mã hóa token** (một lần; tự ký là đủ – chỉ ems-api dùng, trình duyệt không kiểm):

```bash
mkdir -p /etc/ems/oidc && cd /etc/ems/oidc
P='<mật khẩu pfx>'   # = Auth__Oidc__CertificatePassword trong ems.env
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -nodes -subj "/CN=EMS OIDC signing" \
  -addext "keyUsage=critical,digitalSignature" -keyout signing.key -out signing.crt
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -nodes -subj "/CN=EMS OIDC encryption" \
  -addext "keyUsage=critical,keyEncipherment" -keyout encryption.key -out encryption.crt
openssl pkcs12 -export -inkey signing.key -in signing.crt -out signing.pfx -passout "pass:$P"
openssl pkcs12 -export -inkey encryption.key -in encryption.crt -out encryption.pfx -passout "pass:$P"
rm signing.key encryption.key && chown 1654 *.pfx && chmod 400 *.pfx   # 1654 = người dùng "app" của image aspnet
```

Đổi chứng chỉ (hết hạn 5 năm hoặc lộ khóa) làm mọi token và refresh token cũ mất hiệu lực – người dùng đăng nhập lại; sao lưu thư mục
`oidc/` cùng các bí mật khác. Thiếu `Auth__Oidc__Issuer` hoặc chứng chỉ thì ems-api dừng ngay khi khởi động (báo rõ biến thiếu).

**Tài khoản quản trị đầu tiên** (CSDL trống, sau khi DBA chạy `deploy/sql`): đặt trong `ems.env`
`Bootstrap__Enabled=true` và `Bootstrap__AdminInitialPassword=<mật khẩu tạm đạt chính sách>` → `up -d` → đăng nhập `admin` tại
`https://<EMS_SERVER_NAME>/` → hệ thống buộc đổi mật khẩu → **xóa dòng `Bootstrap__AdminInitialPassword`** khỏi `ems.env` và
`up -d` lại. Các tài khoản khác: quản trị tạo trên màn **Tài khoản** rồi **Cấp mật khẩu tạm** (hiện một lần, người dùng buộc đổi).

**Bảng kỹ thuật:** `Security.OIDC_Application/Authorization/Scope/Token` (script `deploy/sql/03b_SecurityAuth.sql`). ems-worker dọn token/ủy
quyền tạo trước 30 ngày và đã hết hạn hoặc thu hồi, mỗi 24 giờ (job `SEC.OidcTokenPrune`, ADR-0006; đổi bằng `Auth__Oidc__Pruning__RetentionDays`,
tối thiểu = hạn refresh token + 1 ngày). Lịch sử đăng nhập không phụ thuộc bảng này (nhật ký kiểm toán). Client đồng bộ từ
`Auth__Oidc__Clients__*` mỗi lần ems-api khởi động; đổi tên miền thì sửa địa chỉ của `ems-web` rồi khởi động lại.

**App di động:** người dùng nhập địa chỉ `https://<EMS_SERVER_NAME>`; điện thoại phải tin chứng chỉ TLS nội bộ của nginx (cài CA nội bộ
lên máy) – nếu không, trang đăng nhập không mở được.

### Chạy / nâng cấp / quay lui

```bash
C="docker compose -f deploy/docker-compose.prod.yml --env-file /etc/ems/compose.env"
$C pull && $C up -d                      # chạy hoặc nâng cấp sau khi đổi EMS_IMAGE_TAG
curl -fsS https://ems.nah.local/health/ready
```

Nâng cấp: sao lưu CSDL + thư mục tệp → DBA áp script `deploy/sql` (`--idempotent`) của phiên bản mới đã duyệt → đổi `EMS_IMAGE_TAG` →
`pull` + `up -d` → kiểm tra `/health/ready` và đăng nhập. Quay lui: đặt lại tag cũ (script idempotent chỉ thêm, không xóa cột/bảng).

### Còn mở

- **Đăng nhập bằng AD bệnh viện (SSO):** chốt dùng Entra ID (nếu có Microsoft 365) hoặc ADFS qua OIDC, quản trị gắn tài khoản AD vào tài khoản EMS; làm khi CNTT cấp thông tin kết nối (KT-01 phần 2) – nút "Đăng nhập bằng tài khoản bệnh viện" ở trang đăng nhập.
- **Nhật ký:** API/Worker ghi log ra stdout (docker `json-file`, xoay vòng 10 × 50 MB); chưa tích hợp Seq/ELK.
- **Sao lưu:** SQL full hằng ngày, log 15 phút, đồng bộ kho tệp ngay sau mỗi lần sao lưu log, bản sao ngoài máy chủ, diễn tập khôi phục định kỳ – script `deploy/backup/`, đối soát `tools/RestoreCheck`, sổ tay `docs/plan/backup-restore-runbook.md` (NFR-DATA-002).