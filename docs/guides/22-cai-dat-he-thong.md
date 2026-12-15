# 22. Hướng dẫn cài đặt hệ thống (tài liệu bàn giao cho CNTT bệnh viện)

> Đối tượng: cán bộ CNTT và DBA của bệnh viện nhận bàn giao hệ thống EMS.
> Tài liệu gốc trong repo (khi có khác biệt, tài liệu gốc là chuẩn): [`deploy/README.md`](../../deploy/README.md),
> [`deploy/uat/README.md`](../../deploy/uat/README.md), [sổ tay sao lưu – khôi phục](../plan/backup-restore-runbook.md),
> [chương 21 – Sổ tay vận hành](21-van-hanh.md), [các quyết định đã chốt](../decisions/open-decisions.md).

**Quy ước trong tài liệu**

- `<...>` là giá trị bệnh viện phải điền (tên miền, địa chỉ IP, mật khẩu...). Ví dụ `ems.nah.local` lấy từ tệp mẫu trong repo, thay bằng tên thật.
- "Theo quyết định của bệnh viện" nghĩa là repo không quy định; CNTT chọn và ghi vào mục 8 (Danh sách bàn giao).
- Không đưa mật khẩu, chuỗi kết nối, khóa, chứng chỉ vào repo, phiếu yêu cầu, chat hoặc email.

---

## 1. Tổng quan kiến trúc

### 1.1. Thành phần

| Thành phần | Vai trò | Ghi chú |
| --- | --- | --- |
| `ems-web` | nginx không chạy quyền root: phục vụ giao diện React, kết thúc TLS (HTTPS), chuyển `/api`, `/health`, `/connect`, `/account`, `/.well-known`, `/iclock` tới `ems-api` | Cổng trong container 8080 (HTTP) và 8443 (HTTPS), công bố ra máy chủ là `EMS_HTTP_PORT` (mặc định 80) và `EMS_HTTPS_PORT` (mặc định 443) |
| `ems-api` | API cho web và app di động; máy chủ đăng nhập OIDC (OpenIddict) nằm ngay trong API (KT-01, ADR-0006) | Cổng 8080, chỉ mở trong mạng nội bộ của Docker; không tự áp lược đồ CSDL; không có Dev-Token/Scalar/OpenAPI ở Production |
| `ems-worker` | Xử lý Outbox, gửi email/SMS/Zalo, đẩy thông báo lên app, nhắc hạn, dọn token OIDC, tải lượt chấm công | Không mở cổng; cần ra internet nếu dùng Expo Push/Zalo |
| SQL Server | CSDL EMS | Máy chủ riêng, **không** chạy trong compose; UAT bản Developer, production Express hoặc Standard theo dung lượng đo trên UAT (VH-04) |
| Kho tệp (`EMS_FILES_DIR`) | Tệp văn bản, minh chứng, ảnh | Thư mục trên NAS gắn vào máy chủ (KT-04, ADR-0005); ghi một lần, tên tệp = SHA-256 |
| App di động "EMS NAH" | Expo/React Native cho nhân viên | Kết nối `https://<EMS_SERVER_NAME>` |

### 1.2. Sơ đồ kết nối và cổng

```mermaid
flowchart LR
  subgraph LAN[Mạng bệnh viện]
    U[Trình duyệt / app di động] -- "HTTPS 443" --> W
    TC[Máy chấm công ZKTeco] -- "HTTP 80, /iclock (ADMS)" --> W
    subgraph SRV[Máy chủ EMS - Docker]
      W[ems-web nginx 8080/8443] -- "HTTP 8080 (mạng Docker)" --> A[ems-api]
      K[ems-worker]
    end
    A -- "TCP 1433" --> SQL[(SQL Server - máy riêng)]
    K -- "TCP 1433" --> SQL
    A -- "NFS/SMB" --> NAS[(NAS - EMS_FILES_DIR)]
    K -- "NFS/SMB" --> NAS
    K -- "TCP 4370 (tải lượt, nếu bật)" --> TC
    K -- "SMTP 587" --> MAIL[Máy chủ thư]
  end
  K -- "HTTPS 443 ra internet" --> EXT[exp.host, openapi.zalo.me, nhà cung cấp SMS]
  SRV -- "HTTPS 443 (kéo image)" --> GHCR[ghcr.io]
```

| Cổng | Chiều | Từ → Đến | Mục đích | Nguồn trong repo |
| --- | --- | --- | --- | --- |
| 443/TCP (`EMS_HTTPS_PORT`) | vào | người dùng, app → máy chủ EMS | Web, API, đăng nhập | `docker-compose.prod.yml` |
| 80/TCP (`EMS_HTTP_PORT`) | vào | người dùng → máy chủ EMS; máy chấm công → máy chủ EMS | Chuyển hướng sang HTTPS; nhận dữ liệu ADMS tại `/iclock/` (máy chấm công gửi HTTP thường, không theo chuyển hướng) | `web/nginx/default.conf.template` |
| 8080/TCP | nội bộ Docker | ems-web → ems-api | Không mở ra ngoài | `docker-compose.prod.yml` (`expose`) |
| 1433/TCP | ra | máy chủ EMS → SQL Server | CSDL | `ems.env.example` |
| 4370/TCP | ra | máy chủ EMS → từng máy chấm công (IP tĩnh) | Worker tải lượt định kỳ (khi `Attendance__TimeClock__PullEnabled=true`) | `ems.env.example` |
| 587/TCP | ra | máy chủ EMS → máy chủ thư | Gửi email (Worker) | `ems.env.example` |
| NFS hoặc SMB | ra | máy chủ EMS → NAS | Kho tệp | theo quyết định của bệnh viện |
| 443/TCP | ra internet | máy chủ EMS → `ghcr.io` | Kéo image khi cài/nâng cấp | `deploy/README.md` |
| 443/TCP | ra internet | Worker → `exp.host` | Thông báo đẩy (Expo Push) | `ems.env.example`, mã nguồn |
| 443/TCP | ra internet | Worker → `openapi.zalo.me`, `business.openapi.zalo.me`, `oauth.zaloapp.com` | Zalo OA / tin ZBS (khi bật) | mã nguồn (`Channels:Zalo`) |
| 443/TCP | ra internet | trình duyệt, app → `maps.googleapis.com`, `*.gstatic.com`... | Google Maps (chạy ở phía trình duyệt/app, không phải máy chủ) | `web/nginx/security-headers.conf` |

### 1.3. Ba phương án máy chủ

| Phương án | Mô tả | Khi nào dùng |
| --- | --- | --- |
| **1. Linux Ubuntu/Debian + Docker** (mục 3) | Đúng thiết kế của repo: 3 image từ GHCR, `docker compose` | **Khuyến nghị** cho UAT và production |
| **2. Windows Server 2019/2022** (mục 4) | (a) Docker trong máy ảo Linux trên Hyper-V – dùng nguyên compose; (b) chạy trực tiếp .NET trên IIS – không dùng image, tự build | Bệnh viện chỉ có hạ tầng Windows. Ưu tiên (a) |
| **3. Máy chủ đám mây** (mục 5) | VPS Viettel IDC / FPT Cloud / Azure..., hệ điều hành Ubuntu → làm như phương án 1, cộng phần mạng/bảo mật đám mây | Khi bệnh viện quyết định đặt hệ thống ngoài phòng máy (xem lưu ý pháp lý mục 5.1) |

### 1.4. Phiên bản và nguồn image

CI (`.github/workflows/ci.yml`, job `docker`) build 3 image và đẩy lên GHCR (riêng tư) theo quy tắc:

| Sự kiện | Tag image | Dùng cho |
| --- | --- | --- |
| push nhánh `develop` (CI đạt) | `develop-<7 ký tự sha>` | UAT |
| git tag `vX.Y.Z` trỏ vào commit đã có trên `master` | `X.Y.Z` | production |
| PR, push `master` không tag | chỉ build thử, không đẩy | – |

Tên image: `ghcr.io/<chủ-repo>/ems-api`, `ghcr.io/<chủ-repo>/ems-worker`, `ghcr.io/<chủ-repo>/ems-web` (mặc định trong compose
`EMS_REGISTRY=ghcr.io/nahoshi002`). **Không dùng `latest`.** Cả 3 image luôn dùng cùng một tag.

---

## 2. Chuẩn bị chung (áp dụng cho mọi phương án)

### 2.1. Thông tin cần chốt trước khi cài

| Hạng mục | Giá trị | Ghi chú |
| --- | --- | --- |
| Tên miền EMS (`EMS_SERVER_NAME`) | `<vd ems.benhvien.local>` | Bản ghi DNS trỏ về máy chủ EMS |
| Địa chỉ IP máy chủ EMS | `<...>` | IP tĩnh |
| Máy chủ SQL Server, cổng, tên CSDL | `<sql...>,1433` / `EMS` | |
| Đường dẫn NAS cho kho tệp | `<//nas/ems-files hoặc nas:/export/ems-files>` | KT-04 |
| NAS sao lưu ở tòa nhà/phòng máy khác | `<...>` | VH-01 |
| CA nội bộ cấp chứng chỉ TLS | `<...>` | Hoặc chứng chỉ công khai (phương án đám mây) |
| Máy chủ thư SMTP và tài khoản gửi | `<smtp...>:587`, `<ems@...>` | |
| Phiên bản phát hành (`EMS_IMAGE_TAG`) | `<X.Y.Z>` | Nhóm phát triển cung cấp |
| Tài khoản GitHub và token chỉ đọc | `<...>` | Quyền `read:packages` |
| Dải IP nội bộ được truy cập EMS | `<10.x.x.x/16...>` | Dùng cho tường lửa |

### 2.2. Cấu hình phần cứng

| Máy | Cấu hình | Căn cứ |
| --- | --- | --- |
| Máy chủ ứng dụng EMS (UAT) | Máy ảo Linux, **4 vCPU, 8–16 GB RAM, 100 GB đĩa** | Quyết định VH-03 |
| Máy chủ ứng dụng EMS (production) | Tối thiểu bằng UAT; điều chỉnh theo số đo trên UAT – theo quyết định của bệnh viện | Repo chưa có số đo production |
| SQL Server | Máy riêng hoặc máy chủ SQL dùng chung; bản và dung lượng theo VH-04 (dự báo 3 năm dưới khoảng 6 GB → Express, vượt → Standard) | VH-03, VH-04 |
| NAS kho tệp | Dung lượng theo khối lượng văn bản/minh chứng – theo quyết định của bệnh viện; tệp văn bản tối đa 25 MB/tệp | `Documents:MaxFileSizeBytes` |

Tham khảo hiệu năng: kiểm thử tải ngày 15/11/2026 với 50 người dùng đồng thời trên bộ dữ liệu mức bệnh viện trung bình (1.000 nhân viên,
khoảng 500.000 lượt chấm công) đạt P95 đọc 72 ms, ghi 18 ms trên máy phát triển 12 CPU/16 GB
([báo cáo](../plan/loadtest-baseline-2026-11-15-dev.md)). Phải đo lại trên hạ tầng UAT (UAT-155).

Nhật ký container dùng `json-file` xoay vòng 10 tệp × 50 MB cho mỗi dịch vụ (tối đa khoảng 1,5 GB cho 3 dịch vụ) – tính vào dung lượng đĩa.

### 2.3. DNS và chứng chỉ TLS

1. Tạo bản ghi DNS `<EMS_SERVER_NAME>` trỏ về IP máy chủ EMS (kiểm bằng `nslookup <EMS_SERVER_NAME>` từ máy trạm).
2. Xin CA nội bộ cấp chứng chỉ cho **đúng tên miền** (phải có trong SAN – Subject Alternative Name).
3. Chuẩn bị 2 tệp:
   - `tls.crt`: chứng chỉ máy chủ **kèm chuỗi trung gian** (PEM);
   - `tls.key`: khóa riêng (PEM, không đặt mật khẩu).
4. Mọi máy trạm, điện thoại dùng EMS phải **tin CA nội bộ** (cài chứng chỉ gốc CA). Nếu không, trình duyệt báo lỗi chứng chỉ và app di động
   không mở được trang đăng nhập.

### 2.4. Chuẩn bị SQL Server (DBA thực hiện)

API ở UAT/production **không tự áp lược đồ** (`Database__ApplyMigrationsOnStartup=false`). DBA áp các script trong `deploy/sql/`.
Mỗi script là `dotnet ef migrations script --idempotent` của một schema: chạy lại không lỗi, chỉ thêm, không xóa bảng/cột.

**Bước 1 – Tạo CSDL và tài khoản ứng dụng** (tên CSDL, collation, vị trí tệp dữ liệu theo quyết định của DBA – repo không quy định collation):

```sql
CREATE DATABASE [EMS];
GO
CREATE LOGIN [ems_app] WITH PASSWORD = N'<mật khẩu mạnh>', CHECK_POLICY = ON;
GO
USE [EMS];
CREATE USER [ems_app] FOR LOGIN [ems_app];
-- Chỉ đọc/ghi dữ liệu, KHÔNG db_owner (deploy/README.md):
ALTER ROLE db_datareader ADD MEMBER [ems_app];
ALTER ROLE db_datawriter ADD MEMBER [ems_app];
GO
```

**Bước 2 – Chạy script theo thứ tự số** bằng tài khoản DBA (có quyền tạo schema/bảng). Thứ tự (sắp theo tên tệp):

| # | Tệp | # | Tệp |
| --- | --- | --- | --- |
| 1 | `01_Shared.sql` | 11 | `10_Payroll.sql` |
| 2 | `02_Organization.sql` | 12 | `11_Purchase.sql` |
| 3 | `03_Security.sql` | 13 | `12_Finance.sql` |
| 4 | `03b_SecurityAuth.sql` (bảng OIDC) | 14 | `13_Inventory.sql` |
| 5 | `04_HumanResource.sql` | 15 | `14_Project.sql` |
| 6 | `05_Document.sql` | 16 | `15_Customer.sql` |
| 7 | `06_Platform.sql` | 17 | `16_Service.sql` |
| 8 | `07_Asset.sql` | 18 | `17_Risk.sql` |
| 9 | `08_Communication.sql` | 19 | `18_Training.sql` |
| 10 | `09_Attendance.sql` | | |

Script có lệnh `GO` nên chạy bằng `sqlcmd` hoặc SSMS. Với `sqlcmd` **bắt buộc thêm `-I`** (bật `QUOTED_IDENTIFIER`, cần cho các chỉ mục có
điều kiện `WHERE` trong script; `sqlcmd` mặc định tắt):

```bash
# Linux (mssql-tools18); thêm -C nếu chứng chỉ SQL Server do CA nội bộ cấp mà máy chạy chưa tin
for f in $(ls deploy/sql/*.sql | LC_ALL=C sort); do
  echo "== $f"; sqlcmd -S <sql>,1433 -U <tài khoản DBA> -d EMS -I -b -i "$f" || break
done
```

```powershell
# Windows (xác thực Windows)
Get-ChildItem deploy\sql\*.sql | Sort-Object Name -CaseSensitive | ForEach-Object {
  "== $($_.Name)"; sqlcmd -S <sql> -E -d EMS -I -b -i $_.FullName; if ($LASTEXITCODE -ne 0) { throw "Lỗi ở $($_.Name)" } }
```

Kiểm tra: không có dòng lỗi; chạy lại lần hai cũng không lỗi.

**Bước 3 – Chuyển sang mô hình FULL và sao lưu đầy đủ ngay** (để có chuỗi sao lưu log 15 phút, NFR-DATA-002):

```bash
sqlcmd -S <sql> -U <tài khoản DBA> -b -v Db=EMS -i deploy/backup/01-full-recovery.sql
sqlcmd -S <sql> -U <tài khoản DBA> -b -v Db=EMS BackupDir=<thư mục sao lưu trên máy SQL> -i deploy/backup/backup-full.sql
```

**Chuỗi kết nối** (đặt trong `ems.env`, mục 3.5): mẫu trong repo dùng `Encrypt=True;TrustServerCertificate=False`, nghĩa là ứng dụng phải tin
chứng chỉ TLS của SQL Server (xem mục 9 nếu gặp lỗi chứng chỉ).

### 2.5. Kho tệp trên NAS (KT-04)

- Tạo thư mục chia sẻ trên NAS dành riêng cho EMS. Tài khoản EMS trên NAS **chỉ được tạo/ghi tệp mới, không được xóa hay sửa** (ADR-0005).
  Ngoại lệ: thư mục con `.incoming` (EMS ghi tệp tạm ở đây rồi chuyển sang vị trí chính, xóa tệp tạm khi lỗi) cần quyền tạo/xóa.
- Ứng dụng trong container chạy bằng người dùng **uid 1654** – thư mục phải ghi được bởi uid này (mục 3.3).
- Kho tệp được sao lưu cùng CSDL (mục 3.15); bản sao kho tệp giữ vĩnh viễn (VH-01, NV-03).

### 2.6. Chứng chỉ ký và mã hóa token OIDC

Hai tệp `signing.pfx` và `encryption.pfx` (tự ký là đủ – chỉ ems-api dùng, trình duyệt không kiểm). Thiếu một trong hai hoặc thiếu
`Auth__Oidc__Issuer` thì ems-api **dừng ngay khi khởi động** và báo rõ biến thiếu. Cách tạo trên Linux: mục 3.6; trên Windows: mục 4.3.4.
Hạn 5 năm. Đổi chứng chỉ làm mọi token và refresh token cũ mất hiệu lực (người dùng đăng nhập lại). Sao lưu thư mục `oidc/` cùng các bí mật khác.

### 2.7. Khóa chủ cấu hình `Settings__MasterKey`

Khóa mã hóa mật khẩu/khóa bí mật nhập trên màn **Quản trị hệ thống → Cấu hình hệ thống** (base64, ≥ 32 byte):

```bash
openssl rand -base64 32
```

Đặt **cùng giá trị** cho ems-api và ems-worker (với compose: cả hai đọc chung `ems.env`). Mất hoặc đổi khóa → các giá trị bí mật đã lưu trên màn
hình không giải mã được (hệ thống bỏ qua và dùng biến môi trường), phải nhập lại. Sao lưu khóa cùng `ems.env`.

---

## 3. Phương án 1 – Linux Ubuntu/Debian + Docker (khuyến nghị)

### 3.1. Cài hệ điều hành và Docker Engine

1. Cài Ubuntu Server LTS hoặc Debian ổn định (phiên bản cụ thể theo quyết định của bệnh viện), đặt IP tĩnh, đặt múi giờ:

   ```bash
   sudo timedatectl set-timezone Asia/Ho_Chi_Minh
   sudo apt-get update && sudo apt-get install -y ca-certificates curl openssl git
   ```

2. Cài Docker Engine + compose plugin từ kho chính thức của Docker (Debian: thay `ubuntu` bằng `debian` trong 2 dòng có đường dẫn):

   ```bash
   sudo install -m 0755 -d /etc/apt/keyrings
   sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
   sudo chmod a+r /etc/apt/keyrings/docker.asc
   echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" \
     | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
   sudo apt-get update
   sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
   sudo systemctl enable --now docker
   docker compose version
   ```

3. Công cụ sao lưu (nếu chạy lịch sao lưu từ máy chủ này): cài `sqlcmd` (gói `mssql-tools18` của Microsoft) và `rsync`.

### 3.2. Bố trí thư mục

| Đường dẫn | Nội dung | Quyền |
| --- | --- | --- |
| `/etc/ems` (`EMS_SECRETS_DIR`) | `ems.env`, `compose.env` | thư mục `700`, chủ root; `ems.env` `600` |
| `/etc/ems/certs/` | `tls.crt`, `tls.key` | nginx (uid 101) phải đọc được `tls.key` |
| `/etc/ems/oidc/` | `signing.pfx`, `encryption.pfx` | chủ uid 1654, quyền `400` |
| `/srv/ems/files` (`EMS_FILES_DIR`) | điểm gắn NAS kho tệp | uid 1654 ghi được |
| `<thư mục chứa repo, vd /opt/ems>` | bản `deploy/` đúng phiên bản phát hành | theo quyết định của bệnh viện |

```bash
sudo mkdir -p /etc/ems/certs /etc/ems/oidc /srv/ems/files
sudo chmod 700 /etc/ems
```

### 3.3. Gắn NAS vào `EMS_FILES_DIR`

Giao thức (NFS hoặc SMB) và tài khoản theo quyết định của bệnh viện. Ví dụ:

```bash
# NFS: trên NAS đặt chủ thư mục là uid/gid 1654 (hoặc ánh xạ tương đương)
echo '<nas>:/export/ems-files  /srv/ems/files  nfs  defaults,_netdev  0 0' | sudo tee -a /etc/fstab

# SMB/CIFS: cần gói cifs-utils; tệp mật khẩu /etc/ems/nas.cred (chmod 600) gồm username=..., password=...
echo '//<nas>/ems-files  /srv/ems/files  cifs  credentials=/etc/ems/nas.cred,uid=1654,gid=1654,file_mode=0640,dir_mode=0750,_netdev  0 0' | sudo tee -a /etc/fstab

sudo mount -a && df -h /srv/ems/files
sudo -u '#1654' touch /srv/ems/files/.kiemtra-ghi && echo "Ghi được"   # tệp thử – xóa bằng quyền quản trị NAS nếu tài khoản EMS không có quyền xóa
```

Khi chưa có NAS (chỉ UAT): có thể dùng thư mục cục bộ `sudo chown 1654:1654 /srv/ems/files` – production phải là NAS (KT-04).

### 3.4. Tệp `compose.env`

```bash
sudo cp deploy/prod/compose.env.example /etc/ems/compose.env
sudo nano /etc/ems/compose.env
```

| Biến | Giá trị | Ghi chú |
| --- | --- | --- |
| `EMS_SECRETS_DIR` | `/etc/ems` | |
| `EMS_FILES_DIR` | `/srv/ems/files` | điểm gắn NAS |
| `EMS_REGISTRY` | `ghcr.io/<chủ-repo>` | mặc định `ghcr.io/nahoshi002` |
| `EMS_IMAGE_TAG` | UAT: `develop-<sha>`; production: `X.Y.Z` | không dùng `latest` |
| `EMS_SERVER_NAME` | `<tên miền EMS>` | phải khớp chứng chỉ TLS và `Auth__Oidc__Issuer` |
| `EMS_HTTP_PORT` / `EMS_HTTPS_PORT` | `80` / `443` | |

`compose.env` không chứa bí mật.

### 3.5. Tệp `ems.env` (cấu hình + bí mật của ems-api và ems-worker)

```bash
sudo cp deploy/prod/ems.env.example /etc/ems/ems.env
sudo chmod 600 /etc/ems/ems.env
sudo nano /etc/ems/ems.env
```

Tên biến theo quy ước .NET `Section__Key` (mảng: `Section__List__0__Field`). Các nhóm bắt buộc/quan trọng:

| Nhóm | Biến | Giá trị cần điền |
| --- | --- | --- |
| CSDL | `ConnectionStrings__Ems` | `Server=<sql>,1433;Database=EMS;User Id=ems_app;Password=<...>;Encrypt=True;TrustServerCertificate=False` |
| Đăng nhập | `Auth__Oidc__Issuer` | `https://<EMS_SERVER_NAME>/` (có `/` cuối) |
| | `Auth__Oidc__SigningCertificatePath`, `Auth__Oidc__EncryptionCertificatePath` | giữ nguyên `/run/ems-oidc/signing.pfx`, `/run/ems-oidc/encryption.pfx` |
| | `Auth__Oidc__CertificatePassword` | mật khẩu 2 tệp `.pfx` (mục 3.6) |
| | `Auth__Oidc__DefaultCompanyCode` | mã công ty điền sẵn ở trang đăng nhập (mẫu: `NAH`) |
| | `Auth__Oidc__Clients__0__RedirectUris__0` | `https://<EMS_SERVER_NAME>/auth/callback` |
| | `Auth__Oidc__Clients__0__PostLogoutRedirectUris__0` | `https://<EMS_SERVER_NAME>/login` |
| | `Auth__Oidc__Clients__1__*` (app di động) | giữ nguyên `emsnah://auth/callback`, `emsnah://auth/logout` |
| Lần cài đầu | `Bootstrap__Enabled`, `Bootstrap__AdminInitialPassword` | mục 3.8 |
| Email | `Email__Smtp__Host`, `__Port`, `__EnableSsl`, `__UserName`, `__Password`, `__FromAddress` | thông tin SMTP của bệnh viện |
| Máy chấm công | `Attendance__TimeClock__TrustForwardedFor=true`, `Attendance__TimeClock__OfflineAfterMinutes=30`; tùy chọn `Attendance__TimeClock__PullEnabled` ... | mục 3.11 |
| Khóa chủ | `Settings__MasterKey` | mục 2.7 |
| Ký số VNPT SmartCA (nếu dùng) | `Signing__SmartCa__Mode` (`Http`), `__BaseUrl`, `__SpId`, `__SpPassword` | tài khoản đối tác do VNPT cấp (ADR-0007); có thể nhập trên màn Cấu hình hệ thống thay cho biến môi trường. Ký số cần `Settings__MasterKey` |
| Văn bản báo cáo | `Reports__ParentOrganization`, `Reports__OrganizationName`, `Reports__OrganizationAbbreviation`, `Reports__Place`, `Reports__SignerAuthority`, `Reports__SignerTitle`, `Reports__Recipients` | phần đầu và khối ký của báo cáo/danh sách xlsx, pdf theo NĐ 30/2020 (vd `SỞ Y TẾ ...`, tên bệnh viện, viết tắt `BVHN`, địa danh, `GIÁM ĐỐC`, nơi nhận cách nhau bởi `;`); sửa được trên màn hình **Cấu hình hệ thống → Văn bản báo cáo** |
| Tùy chọn | `Push__Mode=Expo`, `Channels__Sms__*`, `Channels__Zalo__*`, `Maps__Google__ApiKey`, `Crm__Survey__PublicBaseUrl`, danh mục nghiệp vụ (`Case__Types__0`, `HumanResource__DecisionTypes__0__Code`...) | để trống tới khi có hợp đồng/quyết định; xem chú thích trong tệp mẫu |

Lưu ý:

- **Không** đặt `Auth__Jwt__*` và **không** đặt `Database__ApplyMigrationsOnStartup=true` ở UAT/production.
- Các tham số tích hợp (SMTP, SMS, Zalo, đẩy thông báo, máy chấm công, Google Maps, khảo sát, giới hạn xuất/nhập) còn sửa được trên màn hình
  **Cấu hình hệ thống**; giá trị trên màn hình **ưu tiên hơn** `ems.env`. Chuỗi kết nối, OIDC, thư mục tệp, khóa chủ **chỉ** đặt trong `ems.env`.
- Tên/mã công ty khởi tạo lấy theo `Bootstrap:CompanyCode` (`NAH`) và `Bootstrap:CompanyName` (`NAH Management`) trong `appsettings.json`;
  muốn khác thì thêm `Bootstrap__CompanyCode=<...>`, `Bootstrap__CompanyName=<...>` trước lần chạy đầu (theo quyết định của bệnh viện) và đặt
  `Auth__Oidc__DefaultCompanyCode` cùng mã.

### 3.6. Chứng chỉ TLS và chứng chỉ token OIDC

**TLS** (từ mục 2.3):

```bash
sudo cp tls.crt tls.key /etc/ems/certs/
sudo chown 101 /etc/ems/certs/tls.key && sudo chmod 400 /etc/ems/certs/tls.key   # 101 = người dùng nginx trong ems-web
sudo chmod 644 /etc/ems/certs/tls.crt
```

Khi gia hạn hoặc thay chứng chỉ, chỉ cần chép đè `tls.crt`/`tls.key` (giữ quyền như trên): ems-web tự nạp lại nginx trong khoảng 30 giây
(biến `EMS_CERT_RELOAD_INTERVAL`, `0` = tắt), không cần khởi động lại container. Chứng chỉ mới lỗi thì nginx giữ chứng chỉ cũ và ghi lỗi vào log ems-web.

**Token OIDC** (một lần, theo `deploy/README.md`):

```bash
sudo -i
mkdir -p /etc/ems/oidc && cd /etc/ems/oidc
P='<mật khẩu pfx>'   # = Auth__Oidc__CertificatePassword trong ems.env
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -nodes -subj "/CN=EMS OIDC signing" \
  -addext "keyUsage=critical,digitalSignature" -keyout signing.key -out signing.crt
openssl req -x509 -newkey rsa:3072 -sha256 -days 1825 -nodes -subj "/CN=EMS OIDC encryption" \
  -addext "keyUsage=critical,keyEncipherment" -keyout encryption.key -out encryption.crt
openssl pkcs12 -export -inkey signing.key -in signing.crt -out signing.pfx -passout "pass:$P"
openssl pkcs12 -export -inkey encryption.key -in encryption.crt -out encryption.pfx -passout "pass:$P"
rm signing.key encryption.key && chown 1654 *.pfx && chmod 400 *.pfx   # 1654 = người dùng "app" của image aspnet
history -c; exit
```

### 3.7. Đăng nhập GHCR và lấy tệp triển khai

1. Trên GitHub, tạo token **chỉ đọc** (quyền `read:packages`) dành riêng cho máy chủ; lưu vào tệp tạm quyền 600.
2. Đăng nhập (thông tin đăng nhập lưu trong `/root/.docker/config.json`):

   ```bash
   sudo docker login ghcr.io -u <tài-khoản-github> --password-stdin < /root/token_chi_doc_packages
   sudo shred -u /root/token_chi_doc_packages
   ```

3. Đặt bản `deploy/` **đúng phiên bản phát hành** lên máy chủ (clone repo và `git checkout vX.Y.Z`, hoặc chép thư mục `deploy/` do nhóm
   phát triển gửi) vào `<thư mục repo, vd /opt/ems>`. Các lệnh dưới chạy từ thư mục gốc repo đó.

### 3.8. Khởi động lần đầu và tạo tài khoản quản trị

Điều kiện: DBA đã chạy xong `deploy/sql` (mục 2.4) trên CSDL trống.

1. Thêm vào `/etc/ems/ems.env`:

   ```
   Bootstrap__Enabled=true
   Bootstrap__AdminInitialPassword=<mật khẩu tạm: ≥ 8 ký tự, ≥ 1 chữ in hoa, ≥ 1 ký tự đặc biệt>
   ```

2. Kéo image và chạy:

   ```bash
   C="docker compose -f deploy/docker-compose.prod.yml --env-file /etc/ems/compose.env"
   sudo $C pull && sudo $C up -d
   sudo $C ps
   ```

3. Mở `https://<EMS_SERVER_NAME>/`, đăng nhập `admin` bằng mật khẩu tạm → hệ thống buộc đổi mật khẩu.
4. **Xóa dòng `Bootstrap__AdminInitialPassword`** khỏi `ems.env`, rồi `sudo $C up -d`. `Bootstrap__Enabled=true` để lại cũng được (chạy lại
   không tạo trùng, đồng bộ quyền mới khi nâng cấp).
5. Các tài khoản khác: quản trị tạo trên màn **Tài khoản** rồi **Cấp mật khẩu tạm**; tạo hàng loạt bằng `tools/uat/accounts.mjs`
   (`deploy/uat/README.md`). Không có "quên mật khẩu" qua email.

### 3.9. Tường lửa

```bash
sudo ufw allow from <dải IP nội bộ> to any port 22 proto tcp
sudo ufw allow from <dải IP nội bộ> to any port 80 proto tcp    # chuyển HTTPS + máy chấm công /iclock
sudo ufw allow from <dải IP nội bộ> to any port 443 proto tcp
sudo ufw enable
```

**Lưu ý:** Docker tự thêm luật iptables cho các cổng công bố (80/443) và **bỏ qua luật ufw**. Muốn giới hạn nguồn truy cập 80/443 thật sự,
đặt luật ở tường lửa mạng (firewall phần cứng/VLAN) hoặc trong chuỗi `DOCKER-USER` của iptables – theo quyết định của bệnh viện.

Chiều ra: cho phép tới SQL Server (1433), NAS, SMTP (587), máy chấm công (4370 nếu bật tải lượt), `ghcr.io` (443) khi kéo image, và
`exp.host` / máy chủ Zalo / nhà cung cấp SMS (443) nếu dùng các kênh đó (bảng mục 1.2).

### 3.10. Kiểm tra sau khi chạy

```bash
curl -fsS https://<EMS_SERVER_NAME>/health/ready         # "Healthy" = API chạy và kết nối được CSDL
curl -fsS https://<EMS_SERVER_NAME>/health/live          # tiến trình API sống
curl -fsS http://<EMS_SERVER_NAME>/nginx-health          # nginx (cổng HTTP)
sudo bash deploy/uat/preflight.sh /etc/ems/compose.env   # chỉ đọc; mã thoát = số LỖI, phải 0
```

`preflight.sh` kiểm: công cụ; `compose.env` (tag không phải `latest`); quyền thư mục bí mật và `ems.env`; biến bắt buộc, issuer và địa chỉ
quay về khớp tên miền; không còn mật khẩu khởi tạo admin; không bật tự migrate; chứng chỉ TLS (hạn, SAN, khóa khớp, uid 101 đọc được); hai tệp
`.pfx` mở được và uid 1654 đọc được; thư mục tệp; 3 container chạy, `nginx -t`, log 24 giờ, job dọn token; `/health/ready`, OIDC discovery,
Dev-Token đã tắt.

Từ một máy trạm trong mạng bệnh viện (Node.js 20+, đã tin CA nội bộ):

```bash
NODE_EXTRA_CA_CERTS=/duong/dan/ca-noi-bo.pem node tools/uat/check-remote.mjs https://<EMS_SERVER_NAME>   # phải 0 lỗi
```

`/health/ready` trả **Degraded** khi thiếu mô hình nhận diện khuôn mặt (ADR-0014): image Docker đã có sẵn ở `/app/face-models`; cài không Docker thì chạy
`tools/face-models/download.sh <thư mục>` (Windows: `download.ps1 -Target`) rồi đặt `Face__ModelPath`. API vẫn chạy; chỉ chấm công khuôn mặt và đăng ký mặt báo lỗi.
Nhật ký API có `Unable to load shared library 'OpenCvSharpExtern'` nghĩa là máy thiếu thư viện hệ thống của OpenCV: image `ems-api` dựng trước
ngày 15/12/2026 phải dựng lại; cài không Docker trên Ubuntu 24.04 thì `apt install libgtk-3-0t64 libatomic1 libfreetype6 libharfbuzz0b libdrm2 libx11-6`.

Giám sát: theo dõi `/health/ready` mỗi phút bằng công cụ bệnh viện đang dùng (Zabbix, PRTG...), chưa có thì dựng Uptime Kuma (VH-05).

### 3.11. Máy chấm công ZKTeco

- **Đẩy dữ liệu (ADMS/iClock):** trên máy chấm công, mục "Máy chủ đám mây/ADMS" khai **IP hoặc tên máy chủ EMS, cổng `EMS_HTTP_PORT` (80), HTTP**.
  nginx chuyển `/iclock/` thẳng tới API (không chuyển hướng HTTPS). Khai báo IP/dải IP được phép của từng máy trên màn hình EMS
  (API tin `X-Forwarded-For` do nginx đặt – `Attendance__TimeClock__TrustForwardedFor=true`).
- **Tải lượt định kỳ (tùy chọn):** `Attendance__TimeClock__PullEnabled=true`, `Attendance__TimeClock__PullIntervalMinutes=5`...; mở tường lửa
  **TCP 4370** từ máy chủ EMS tới IP tĩnh của các máy chấm công.
- Cảnh báo mất kết nối sau `Attendance__TimeClock__OfflineAfterMinutes` (30 phút) gửi vai trò `Attendance__TimeClock__AlertRoleCode`.

### 3.12. Nhật ký

```bash
sudo $C logs --since 1h ems-api
sudo $C logs -f ems-worker
sudo $C logs --since 24h ems-web          # nhật ký truy cập nginx
```

API/Worker ghi ra stdout, Docker lưu `json-file` xoay vòng 10 × 50 MB. Chưa tích hợp Seq/ELK. Mỗi lỗi người dùng thấy có **mã tương quan**
(correlation id) – dùng mã này để tìm trong log. Nhật ký nginx có thể chứa đường dẫn khảo sát công khai – giới hạn người đọc log.

### 3.13. Nâng cấp phiên bản

Trong khung giờ bảo trì (tối Chủ nhật 22:00–24:00, mỗi tháng một lần – VH-05; báo trước bằng thông báo trong EMS):

1. Sao lưu FULL CSDL + đồng bộ kho tệp (mục 3.15).
2. Cập nhật thư mục `deploy/` lên phiên bản mới (`git fetch --tags && git checkout vX.Y.Z`).
3. DBA áp `deploy/sql/*.sql` của phiên bản mới (đã duyệt, `--idempotent`, lệnh như mục 2.4).
4. Đổi `EMS_IMAGE_TAG` trong `/etc/ems/compose.env`, rồi:

   ```bash
   sudo $C pull && sudo $C up -d
   curl -fsS https://<EMS_SERVER_NAME>/health/ready
   ```

5. Đăng nhập thử, mở vài màn hình chính; chạy lại `preflight.sh`.

### 3.14. Quay lui

Đặt lại `EMS_IMAGE_TAG` về tag cũ → `sudo $C up -d`. Script CSDL idempotent chỉ thêm, không xóa cột/bảng, nên bản cũ chạy được trên lược đồ
mới. Chỉ khi CSDL đã thay đổi không tương thích mới khôi phục theo sổ tay sao lưu (cần chủ nghiệp vụ đồng ý bằng văn bản – VH-02).

### 3.15. Sao lưu và khôi phục

Mục tiêu NFR-DATA-002: **RPO 15 phút, RTO 4 giờ**. Script trong `deploy/backup/`:

| Việc | Tần suất | Script |
| --- | --- | --- |
| Chuyển CSDL sang FULL | một lần | `01-full-recovery.sql` |
| Sao lưu FULL + kiểm checksum | hằng ngày 01:00 | `backup-full.sql` (thêm `COMPRESSION` nếu bản Standard trở lên) |
| Sao lưu LOG + kiểm checksum | mỗi 15 phút | `backup-log.sql` |
| Đồng bộ kho tệp (chỉ thêm, không xóa) | **ngay sau** mỗi lần sao lưu log | `backup-files.sh` (Linux) / `backup-files.ps1` (Windows) |
| Chép bản sao lưu sang NAS ở tòa nhà/phòng máy khác | sau mỗi lần trên | công cụ của bệnh viện |
| Diễn tập khôi phục + đối soát | hằng quý và trước nâng cấp lớn | `restore-drill.ps1` + `tools/RestoreCheck` |

Thứ tự "CSDL trước, tệp sau" bảo đảm mọi tệp được bản sao CSDL tham chiếu đều có trong bản sao kho tệp. Thời gian giữ (VH-01): FULL và LOG
**35 ngày**; mỗi tháng giữ 1 bản FULL trong **12 tháng**; bản sao kho tệp **giữ vĩnh viễn**. Không dùng lưu trữ đám mây. Repo không có
script xóa bản cũ – dọn theo thời gian giữ bằng công cụ của bệnh viện.

SQL Server Express không có SQL Agent → lập lịch bằng cron + `sqlcmd` (VH-04). Ví dụ chạy từ máy chủ EMS (cần `sqlcmd`, `rsync`; mật khẩu
tài khoản sao lưu đặt trong biến `SQLCMDPASSWORD` của tệp `/etc/ems/backup.env`, quyền 600):

```cron
# /etc/cron.d/ems-backup
0 1 * * *     root  . /etc/ems/backup.env && sqlcmd -S <sql> -U <tk sao lưu> -b -v Db=EMS BackupDir=<thư mục trên máy SQL> -i /opt/ems/deploy/backup/backup-full.sql >> /var/log/ems-backup.log 2>&1
*/15 * * * *  root  . /etc/ems/backup.env && sqlcmd -S <sql> -U <tk sao lưu> -b -v Db=EMS BackupDir=<thư mục trên máy SQL> -i /opt/ems/deploy/backup/backup-log.sql >> /var/log/ems-backup.log 2>&1 && /opt/ems/deploy/backup/backup-files.sh /srv/ems/files <thư mục sao lưu kho tệp> >> /var/log/ems-backup.log 2>&1
```

(`BackupDir` là đường dẫn **trên máy SQL Server**, vd `/var/opt/mssql/backup` hoặc `D:\backup\db`; trên Windows đặt trong ngoặc kép như sổ tay.)

Ngoài ra sao lưu `/etc/ems` (gồm `ems.env`, `certs/`, `oidc/`, `Settings__MasterKey`) vào nơi an toàn có kiểm soát truy cập.

**Khôi phục** (DBA, khi chủ nghiệp vụ đồng ý bằng văn bản):

1. Dừng `ems-api`, `ems-worker`: `sudo $C stop ems-api ems-worker`.
2. Khôi phục sang **CSDL mới** và đối soát bằng `restore-drill.ps1` (Windows PowerShell, cần `sqlcmd`, .NET SDK 10 để chạy `tools/RestoreCheck`,
   xác thực Windows `-E`; chạy trên máy mà đường dẫn `-BackupDir` giống với đường dẫn SQL Server thấy, thường là chính máy SQL):

   ```powershell
   .\deploy\backup\restore-drill.ps1 -Server <sql> -SourceDb EMS -BackupDir <thư mục bản sao> -TargetDb EMS_Restore `
     -FilesBackup <bản sao kho tệp> -StopAt "<yyyy-MM-ddTHH:mm:ss+07:00>"
   ```

3. Đối soát phải **KHỚP** (0 tệp thiếu, 0 sai băm).
4. Trỏ `EMS_FILES_DIR` sang bản sao kho tệp (hoặc chép về), đổi `ConnectionStrings__Ems` sang CSDL đã khôi phục (hoặc đổi tên CSDL),
   `sudo $C up -d`, kiểm `/health/ready`, đăng nhập thử.
5. Ghi biên bản (thời điểm sự cố, thời điểm khôi phục tới, thời gian thực hiện, kết quả đối soát).

Chi tiết: [sổ tay sao lưu – khôi phục](../plan/backup-restore-runbook.md).

---

## 4. Phương án 2 – Windows Server 2019/2022

### 4.1. Chọn cách triển khai

| | (a) Docker trong máy ảo Linux – **khuyến nghị** | (b) Chạy trực tiếp .NET trên IIS – **không dùng ảnh Docker, tự build** |
| --- | --- | --- |
| Image | Dùng nguyên image GHCR và compose | Tự build từ mã nguồn mỗi phiên bản |
| Tài liệu | Mục 3 (không đổi) | Mục 4.3 |
| Kiểm tra tự động | `preflight.sh`, `check-remote.mjs` | Chỉ `check-remote.mjs` và kiểm tra tay |
| Rủi ro | Thấp – đúng thiết kế, đã kiểm trong CI | Cao hơn – cấu hình IIS tự dịch từ nginx; Worker chưa hỗ trợ Windows Service (mục 4.3.7) |

Windows Server không chạy được trực tiếp image Linux của EMS bằng Docker cho Windows container, nên cách (a) cần một máy ảo Linux.

### 4.2. Cách (a) – Docker trong máy ảo Linux

1. Bật vai trò **Hyper-V** trên Windows Server; tạo **External Virtual Switch** gắn card mạng LAN.
2. Tạo máy ảo Generation 2: Ubuntu Server LTS, cấu hình như mục 2.2 (4 vCPU, 8–16 GB RAM, 100 GB đĩa), IP tĩnh riêng trong LAN.
   Đặt **Automatic Start Action = Always start** để máy ảo tự chạy khi Windows khởi động lại.
3. Làm toàn bộ **mục 3** bên trong máy ảo. Bản ghi DNS `EMS_SERVER_NAME` trỏ về **IP của máy ảo** (không phải IP Windows).
4. Sao lưu máy ảo (checkpoint/export) theo chính sách của bệnh viện – không thay cho sao lưu CSDL + kho tệp ở mục 3.15.

WSL2: chỉ có trên Windows Server 2022 (Windows Server 2019 chỉ có WSL1, không chạy được Docker Engine). WSL2 dùng mạng NAT và không tự khởi động
cùng hệ thống, phải thêm chuyển cổng – **không khuyến nghị** cho máy chủ; dùng Hyper-V như trên.

### 4.3. Cách (b) – Chạy trực tiếp trên Windows (không dùng ảnh Docker – tự build)

Cách này tái tạo đúng những gì 3 image làm: API chạy trong IIS (ASP.NET Core Module), web tĩnh trên IIS, IIS (URL Rewrite + ARR) thay nginx
chuyển tiếp `/api`, `/connect`, `/account`, `/.well-known`, `/health`, `/iclock` tới API và gắn header bảo mật như `web/nginx/security-headers.conf`.

#### 4.3.1. Những gì phải build (trên máy build, không trên máy chủ)

Lấy mã nguồn đúng tag phát hành (`git checkout vX.Y.Z`). Máy build cần **.NET SDK 10** và **Node.js 24** (bản dùng trong `web/Dockerfile`).

| Thành phần | Lệnh build | Kết quả chép lên máy chủ |
| --- | --- | --- |
| API | `dotnet publish src/Ems.Api/Ems.Api.csproj -c Release -o out\api` | `C:\EMS\api\` (có sẵn `web.config` do publish sinh ra) |
| Worker | `dotnet publish src/Ems.Worker/Ems.Worker.csproj -c Release -r win-x64 --self-contained false -o out\worker` | `C:\EMS\worker\` (`Ems.Worker.exe`) |
| Web | `cd web` → `npm ci` → `npm run build` (bản build mặc định đăng nhập OIDC, client `ems-web`) | nội dung `web\dist\` → `C:\EMS\web\` |
| Mô hình khuôn mặt (ADR-0014) | `powershell -File tools/face-models/download.ps1 -Target out\api\face-models` (kiểm SHA-256) | `C:\EMS\api\face-models\` |
| Lược đồ CSDL | không build – dùng `deploy/sql/*.sql` của cùng tag | DBA chạy (mục 2.4) |
| Sao lưu | không build – `deploy/backup/*` | `C:\EMS\backup\` |

Không build kèm `appsettings.Development.json` vào máy chủ (publish Release vẫn chép tệp này – xóa khỏi `C:\EMS\api` và `C:\EMS\worker` cho chắc).

#### 4.3.2. Cài thành phần Windows

```powershell
Install-WindowsFeature Web-Server, Web-Static-Content, Web-Http-Redirect, Web-Stat-Compression, Web-Filtering, Web-IP-Security, Web-Mgmt-Console
tzutil /s "SE Asia Standard Time"
```

Tải và cài (theo thứ tự, sau IIS):

1. **ASP.NET Core 10.0 Runtime – Windows Hosting Bundle** (gồm .NET Runtime cho Worker và ASP.NET Core Module cho IIS).
2. **IIS URL Rewrite 2.1**.
3. **Application Request Routing (ARR) 3.0**.

Cấu hình ARR làm reverse proxy (giữ Host, không ghép cổng vào `X-Forwarded-For` – API đọc IP cuối của header này để kiểm IP máy chấm công;
thời gian chờ 120 giây như nginx):

```powershell
$appcmd = "$env:windir\System32\inetsrv\appcmd.exe"
& $appcmd set config -section:system.webServer/proxy /enabled:"True" /preserveHostHeader:"True" /reverseRewriteHostInResponseHeaders:"False" /includePortInXForwardedFor:"False" /timeout:"00:02:00" /commit:apphost
```

#### 4.3.3. Thư mục, tài khoản và quyền

| Đường dẫn | Nội dung | Quyền |
| --- | --- | --- |
| `C:\EMS\api` | API đã publish | app pool API: đọc |
| `C:\EMS\worker` | Worker đã publish | tài khoản chạy Worker: đọc |
| `C:\EMS\web` | web tĩnh | app pool web: đọc |
| `C:\EMS\secrets\oidc` | `signing.pfx`, `encryption.pfx` | chỉ Administrators + app pool API: đọc |
| `C:\EMS\secrets\tls.pfx` | chứng chỉ TLS (để nhập vào kho máy) | chỉ Administrators |
| `\\<nas>\ems-files` hoặc `D:\EMS\files` | kho tệp (KT-04) | app pool API và tài khoản Worker: tạo/ghi (và xóa trong `.incoming`) |
| `C:\EMS\logs` | log stdout | app pool API, tài khoản Worker: ghi |

Để truy cập NAS qua UNC, app pool API và Worker phải chạy bằng **tài khoản miền/gMSA** có quyền trên NAS (tên tài khoản theo quyết định của
bệnh viện). Nếu kho tệp ở đĩa cục bộ, dùng `ApplicationPoolIdentity` (`IIS AppPool\EMS-API`).

#### 4.3.4. Chứng chỉ token OIDC trên Windows

Cách 1: tạo bằng `openssl` như mục 3.6 (có sẵn trong Git for Windows) rồi chép `.pfx` vào `C:\EMS\secrets\oidc`.
Cách 2: PowerShell (chạy quyền Administrator):

```powershell
New-Item -ItemType Directory -Force C:\EMS\secrets\oidc | Out-Null
$p = Read-Host -AsSecureString "Mật khẩu pfx (= Auth__Oidc__CertificatePassword)"
foreach ($n in 'signing','encryption') {
  $ku = if ($n -eq 'signing') { 'DigitalSignature' } else { 'KeyEncipherment' }
  $c = New-SelfSignedCertificate -Subject "CN=EMS OIDC $n" -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
       -KeyUsage $ku -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(5) -CertStoreLocation Cert:\LocalMachine\My
  Export-PfxCertificate -Cert $c -FilePath "C:\EMS\secrets\oidc\$n.pfx" -Password $p | Out-Null
  Remove-Item "Cert:\LocalMachine\My\$($c.Thumbprint)" -DeleteKey
}
```

API nạp `.pfx` bằng khóa tạm thời (`EphemeralKeySet`) nên không cần nạp hồ sơ người dùng cho app pool.

#### 4.3.5. Biến môi trường (mức máy)

Dùng cùng tên biến như `deploy/prod/ems.env.example`. Soạn tệp `C:\EMS\secrets\ems.env` (chỉ Administrators đọc được), bổ sung các biến mà
compose vốn tự đặt, rồi nạp vào biến môi trường mức máy:

```
DOTNET_ENVIRONMENT=Production
ASPNETCORE_ENVIRONMENT=Production
Database__ApplyMigrationsOnStartup=false
FileStore__Local__RootPath=\\<nas>\ems-files
Auth__Oidc__SigningCertificatePath=C:\EMS\secrets\oidc\signing.pfx
Auth__Oidc__EncryptionCertificatePath=C:\EMS\secrets\oidc\encryption.pfx
# ... cộng toàn bộ biến của ems.env.example (ConnectionStrings__Ems, Auth__Oidc__*, Email__Smtp__*, Settings__MasterKey, Attendance__TimeClock__*...)
```

```powershell
Get-Content C:\EMS\secrets\ems.env -Encoding UTF8 | Where-Object { $_ -match '^\s*[^#\s][^=]*=' } | ForEach-Object {
  $k, $v = $_ -split '=', 2
  [Environment]::SetEnvironmentVariable($k.Trim(), $v, 'Machine')
}
# IIS chỉ nhận biến mức máy mới sau khi khởi động lại WAS:
net stop was /y; net start w3svc
```

Lưu ý bảo mật: biến mức máy đọc được bởi mọi tiến trình trên máy – máy chủ chỉ dành cho EMS và chỉ quản trị viên được đăng nhập. Gỡ một biến
(vd sau khi tạo admin): `[Environment]::SetEnvironmentVariable('Bootstrap__AdminInitialPassword', $null, 'Machine')`.

`Attendance__TimeClock__TrustForwardedFor=true` chỉ an toàn khi API **chỉ** nghe trên `127.0.0.1` (mục 4.3.6) – mọi yêu cầu đều qua ARR.

#### 4.3.6. Site API trên IIS

```powershell
Import-Module WebAdministration
New-WebAppPool -Name EMS-API
Set-ItemProperty IIS:\AppPools\EMS-API -Name managedRuntimeVersion -Value ''          # No Managed Code
Set-ItemProperty IIS:\AppPools\EMS-API -Name startMode -Value AlwaysRunning
Set-ItemProperty IIS:\AppPools\EMS-API -Name processModel.idleTimeout -Value '00:00:00'
# Tài khoản miền/gMSA nếu kho tệp trên NAS (theo quyết định của bệnh viện):
# Set-ItemProperty IIS:\AppPools\EMS-API -Name processModel -Value @{identityType=3; userName='<MIEN\tk>'; password='<...>'}
New-Website -Name EMS-API -PhysicalPath C:\EMS\api -ApplicationPool EMS-API -IPAddress 127.0.0.1 -Port 8080
```

- Cổng 8080 chỉ gắn vào `127.0.0.1` – **không** mở tường lửa.
- Giới hạn tải lên: tệp văn bản tối đa 25 MB; đặt giới hạn yêu cầu 30 MB như nginx (`client_max_body_size 30m`):

  ```powershell
  & $appcmd set config "EMS-API" -section:system.webServer/security/requestFiltering /requestLimits.maxAllowedContentLength:31457280
  ```

- Log stdout (khi cần chẩn đoán): trong `C:\EMS\api\web.config` đặt `stdoutLogEnabled="true" stdoutLogFile="C:\EMS\logs\api\stdout"`. Lần
  publish sau sẽ ghi đè `web.config` – sửa lại sau mỗi lần nâng cấp.
- Kiểm tra: `Invoke-WebRequest http://127.0.0.1:8080/health/ready -UseBasicParsing` trả `Healthy`.

#### 4.3.7. Worker

Worker hỗ trợ chạy như Windows Service (tên dịch vụ `EMS Worker`, từ bản 2026-11-28). Đăng ký bằng tài khoản dịch vụ có quyền đọc biến môi trường
mức máy và ghi vào thư mục nhật ký/kho tệp:

```powershell
New-Service -Name EMS-Worker -DisplayName "EMS Worker" -BinaryPathName "C:\EMS\worker\Ems.Worker.exe" -StartupType Automatic `
  -Credential (Get-Credential "<MIEN\tk dich vu>")
sc.exe failure EMS-Worker reset= 86400 actions= restart/60000/restart/60000/restart/60000
Start-Service EMS-Worker
Get-Service EMS-Worker   # Status = Running
```

Nhật ký khởi động/lỗi của dịch vụ nằm trong Event Viewer → Windows Logs → Application (nguồn `EMS Worker`). Worker có thể chạy 2 bản song song an
toàn (Outbox có lease) nhưng không cần.

#### 4.3.8. Site web và reverse proxy (thay nginx)

1. Nhập chứng chỉ TLS (PFX gồm khóa và chuỗi trung gian) vào kho máy:

   ```powershell
   $p = Read-Host -AsSecureString "Mật khẩu tls.pfx"
   $cert = Import-PfxCertificate -FilePath C:\EMS\secrets\tls.pfx -CertStoreLocation Cert:\LocalMachine\My -Password $p
   ```

2. Tạo site:

   ```powershell
   New-WebAppPool -Name EMS-WEB
   Set-ItemProperty IIS:\AppPools\EMS-WEB -Name managedRuntimeVersion -Value ''
   New-Website -Name EMS-WEB -PhysicalPath C:\EMS\web -ApplicationPool EMS-WEB -HostHeader <EMS_SERVER_NAME> -Port 80
   New-WebBinding -Name EMS-WEB -Protocol https -Port 443 -HostHeader <EMS_SERVER_NAME> -SslFlags 1
   (Get-WebBinding -Name EMS-WEB -Protocol https).AddSslCertificate($cert.Thumbprint, 'My')
   ```

   Máy chấm công có thể gửi tới **IP** thay vì tên miền: thêm binding HTTP cổng 80 không có HostHeader nếu cần
   (`New-WebBinding -Name EMS-WEB -Protocol http -Port 80 -IPAddress <IP máy chủ>`), kiểm không trùng site Default Web Site (dừng site mặc định).

3. Tạo `C:\EMS\web\web.config` (dịch từ `web/nginx/default.conf.template` và `security-headers.conf`; giữ tệp này khi chép bản web mới):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <system.webServer>
    <rewrite>
      <rules>
        <!-- Máy chấm công ZKTeco (ADMS/iClock) gửi HTTP thường, không theo chuyển hướng: chuyển thẳng tới API ở cả HTTP và HTTPS -->
        <rule name="iclock" stopProcessing="true">
          <match url="^iclock/(.*)" />
          <action type="Rewrite" url="http://127.0.0.1:8080/iclock/{R:1}" />
        </rule>
        <!-- HTTP chỉ chuyển hướng HTTPS -->
        <rule name="http-to-https" stopProcessing="true">
          <match url="(.*)" />
          <conditions><add input="{HTTPS}" pattern="off" /></conditions>
          <action type="Redirect" url="https://{HTTP_HOST}/{R:1}" redirectType="Permanent" />
        </rule>
        <!-- API, đăng nhập OIDC (KT-01) và kiểm tra sức khỏe -->
        <rule name="api-proxy" stopProcessing="true">
          <match url="^(api|connect|account|\.well-known|health)/(.*)" />
          <action type="Rewrite" url="http://127.0.0.1:8080/{R:1}/{R:2}" />
        </rule>
        <!-- SPA: đường dẫn không phải tệp có thật trả index.html -->
        <rule name="spa" stopProcessing="true">
          <match url=".*" />
          <conditions logicalGrouping="MatchAll">
            <add input="{REQUEST_FILENAME}" matchType="IsFile" negate="true" />
            <add input="{REQUEST_FILENAME}" matchType="IsDirectory" negate="true" />
          </conditions>
          <action type="Rewrite" url="/index.html" />
        </rule>
      </rules>
    </rewrite>
    <security>
      <requestFiltering>
        <!-- Văn bản tối đa 25 MB + phần đầu multipart (nginx: client_max_body_size 30m) -->
        <requestLimits maxAllowedContentLength="31457280" />
      </requestFiltering>
    </security>
    <staticContent>
      <!-- index.html và trang SPA không cache để nhận bản mới ngay -->
      <clientCache cacheControlMode="DisableCache" />
    </staticContent>
    <urlCompression doStaticCompression="true" />
    <httpProtocol>
      <customHeaders>
        <remove name="X-Powered-By" />
        <add name="Strict-Transport-Security" value="max-age=31536000" />
        <add name="X-Content-Type-Options" value="nosniff" />
        <add name="X-Frame-Options" value="DENY" />
        <add name="Referrer-Policy" value="strict-origin-when-cross-origin" />
        <add name="Content-Security-Policy" value="default-src 'self'; script-src 'self' https://maps.googleapis.com https://*.gstatic.com; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; img-src 'self' data: blob: https://*.googleapis.com https://*.gstatic.com https://*.google.com https://*.ggpht.com; font-src 'self' data: https://fonts.gstatic.com; connect-src 'self' https://*.googleapis.com https://*.google.com https://*.gstatic.com; worker-src blob:; frame-src 'self' blob:; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'" />
        <add name="Permissions-Policy" value="camera=(), microphone=(), geolocation=(), payment=(), usb=()" />
      </customHeaders>
    </httpProtocol>
  </system.webServer>

  <!-- Tệp build có băm trong tên: cache 1 năm -->
  <location path="assets">
    <system.webServer>
      <staticContent>
        <clientCache cacheControlMode="UseMaxAge" cacheControlMaxAge="365.00:00:00" cacheControlCustom="public, immutable" />
      </staticContent>
    </system.webServer>
  </location>

  <!-- Trang đăng nhập: form-action thêm emsnah: để quay về app di động sau khi gửi form -->
  <location path="account">
    <system.webServer>
      <httpProtocol>
        <customHeaders>
          <remove name="Content-Security-Policy" />
          <add name="Content-Security-Policy" value="default-src 'self'; script-src 'self' https://maps.googleapis.com https://*.gstatic.com; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; img-src 'self' data: blob: https://*.googleapis.com https://*.gstatic.com https://*.google.com https://*.ggpht.com; font-src 'self' data: https://fonts.gstatic.com; connect-src 'self' https://*.googleapis.com https://*.google.com https://*.gstatic.com; worker-src blob:; frame-src 'self' blob:; object-src 'none'; base-uri 'self'; form-action 'self' emsnah:; frame-ancestors 'none'" />
        </customHeaders>
      </httpProtocol>
    </system.webServer>
  </location>
</configuration>
```

4. Những điểm nginx có mà IIS chưa có tương đương trực tiếp (theo quyết định của bệnh viện):
   - Giới hạn 10 yêu cầu/giây mỗi IP cho `/api/v1/Public/` và `/account/` (nginx `limit_req`): dùng tính năng **Dynamic IP Restrictions**
     của IIS (đã cài `Web-IP-Security`) với ngưỡng tương đương. Khóa tài khoản sau 5 lần nhập sai vẫn là chốt chặn chính.
   - Nhật ký không ghi đường dẫn `/survey/<token>` và `/api/v1/Public/...`: IIS ghi `cs-uri-stem` – giới hạn người đọc log IIS hoặc tắt trường
     URI cho site này.
   - Header `X-Forwarded-Proto`: API hiện không dùng (issuer khai báo cố định, cookie luôn `Secure`), không cần đặt.

5. Kiểm tra bằng `check-remote.mjs` (mục 3.10) – công cụ kiểm cả chuyển hướng HTTP, header bảo mật, CSP của `/account/`, OIDC discovery.

#### 4.3.9. Phông chữ báo cáo PDF

Báo cáo/danh sách PDF trình bày theo thể thức NĐ 30/2020 dùng **Times New Roman**: trên Windows API tự lấy `C:\Windows\Fonts\times*.ttf` (thường,
đậm, nghiêng, đậm nghiêng), không cần cấu hình. Chỉ khi máy thiếu phông mới đặt đường dẫn:

```
Documents__Pdf__SerifRegularFontPath=C:\Windows\Fonts\times.ttf
Documents__Pdf__SerifBoldFontPath=C:\Windows\Fonts\timesbd.ttf
Documents__Pdf__SerifItalicFontPath=C:\Windows\Fonts\timesi.ttf
Documents__Pdf__SerifBoldItalicFontPath=C:\Windows\Fonts\timesbi.ttf
```

Trên Linux/Docker, image API đã cài `fonts-liberation` (Liberation Serif – cùng kích thước chữ với Times New Roman).

Không nâng cấp gói PDFsharp-MigraDoc khỏi 6.2.4 (từ 6.3 đổi sang AGPL-3.0).

#### 4.3.10. Tường lửa

```powershell
New-NetFirewallRule -DisplayName "EMS HTTP (chuyển HTTPS, máy chấm công /iclock)" -Direction Inbound -Protocol TCP -LocalPort 80 -RemoteAddress <dải nội bộ> -Action Allow
New-NetFirewallRule -DisplayName "EMS HTTPS" -Direction Inbound -Protocol TCP -LocalPort 443 -RemoteAddress <dải nội bộ> -Action Allow
# Không mở 8080 (API chỉ nghe 127.0.0.1). Nếu tường lửa chiều ra bị chặn, mở tới SQL 1433, NAS, SMTP 587, máy chấm công 4370, exp.host/Zalo 443.
```

#### 4.3.11. Khởi động lần đầu, nâng cấp, quay lui

- **Lần đầu:** đặt `Bootstrap__Enabled=true`, `Bootstrap__AdminInitialPassword=<tạm>` (mức máy) → `net stop was /y; net start w3svc` → khởi
  động Worker → đăng nhập `admin`, đổi mật khẩu → gỡ biến `Bootstrap__AdminInitialPassword` → khởi động lại WAS/W3SVC và Worker.
- **Nâng cấp:** sao lưu → DBA áp `deploy/sql` mới → build bản mới (mục 4.3.1) → dừng Worker, dừng site EMS-API (hoặc đặt `app_offline.htm` vào
  `C:\EMS\api`) → chép đè `C:\EMS\api`, `C:\EMS\worker`, `C:\EMS\web` (giữ `web.config` của web và chỉnh lại `web.config` của API nếu đã sửa)
  → khởi động lại → kiểm `/health/ready`, đăng nhập.
- **Quay lui:** giữ lại thư mục bản cũ (vd `C:\EMS\releases\<X.Y.Z>\`) và chép lại; lược đồ CSDL không cần quay lui (script chỉ thêm).

#### 4.3.12. Sao lưu, nhật ký

- Sao lưu: như mục 3.15, lập lịch bằng SQL Agent (Standard) hoặc Task Scheduler + `sqlcmd` (Express); kho tệp dùng
  `deploy\backup\backup-files.ps1 -Source <kho tệp> -Destination <nơi sao lưu>` ngay sau mỗi lần sao lưu log. Tệp `.ps1` phải giữ mã hóa
  UTF-8 có BOM cho Windows PowerShell 5.
- Nhật ký: API – log stdout của ASP.NET Core Module (mục 4.3.6) và Event Viewer → Windows Logs → Application; Worker – .NET trên Windows ghi
  mức cảnh báo/lỗi vào Event Viewer → Application. Nhật ký truy cập IIS ở `%SystemDrive%\inetpub\logs\LogFiles`.

---

## 5. Phương án 3 – Máy chủ đám mây (Viettel IDC, FPT Cloud, Azure...)

### 5.1. Lưu ý trước khi chọn

- Quyết định VH-01 đã chốt **không dùng lưu trữ đám mây cho bản sao lưu** vì dữ liệu cá nhân (Nghị định 13/2023). Đặt cả hệ thống EMS trên
  đám mây là thay đổi lớn hơn – cần **quyết định bằng văn bản của bệnh viện** (pháp chế, an toàn thông tin), ưu tiên trung tâm dữ liệu đặt tại
  Việt Nam. Ghi quyết định vào mục 8.
- Hệ điều hành: **Ubuntu Server LTS** → làm toàn bộ **mục 3**; mục này chỉ nêu phần khác biệt.

### 5.2. Cấu hình máy

Tối thiểu như mục 2.2 (4 vCPU, 8–16 GB RAM, 100 GB đĩa SSD) cho máy ứng dụng; máy SQL riêng (mục 5.5).

### 5.3. Mạng và nhóm bảo mật (security group)

| Luật | Nguồn | Ghi chú |
| --- | --- | --- |
| Vào 443/TCP | Internet (hoặc chỉ IP công khai của bệnh viện nếu không cần truy cập từ ngoài) | Web, app, đăng nhập |
| Vào 80/TCP | như trên | Chỉ chuyển hướng HTTPS; `/iclock` qua HTTP – xem mục 5.8 |
| Vào 22/TCP | chỉ IP quản trị/VPN | SSH |
| SQL 1433 | **chỉ** mạng riêng (private network/VNet) giữa máy ứng dụng và máy SQL | Không mở ra internet |
| Ra 443/TCP | Internet | `ghcr.io`, `exp.host`, Zalo, SMS |
| Ra 587/TCP | máy chủ thư | SMTP |
| Ra 443/TCP | `rmgateway.vnptit.vn` (UAT), `gwsca.vnpt.vn` (production) | Ký số VNPT SmartCA (nếu dùng) |

### 5.4. DNS công khai và HTTPS

- Tên miền công khai `<ems.benhvien.vn>` trỏ về IP công khai của máy; đặt `EMS_SERVER_NAME`, `Auth__Oidc__Issuer`, các `RedirectUris` theo tên này.
- Chứng chỉ do CA công khai cấp (điện thoại, máy trạm không cần cài CA nội bộ). Đặt `tls.crt` (kèm chuỗi trung gian) và `tls.key` vào
  `/etc/ems/certs/` như mục 3.6. Cấu hình nginx trong ems-web chuyển mọi đường dẫn HTTP (trừ `/iclock/`, `/nginx-health`) sang HTTPS và không
  phục vụ `/.well-known/acme-challenge/` từ đĩa, nên nếu dùng Let's Encrypt phải xác thực bằng **DNS-01** hoặc mua chứng chỉ thương mại (theo
  quyết định của bệnh viện). Sau khi gia hạn: chép tệp mới rồi `sudo $C restart ems-web`.

### 5.5. SQL Server

| Lựa chọn | Lưu ý |
| --- | --- |
| SQL Server trên máy ảo riêng (khuyến nghị) | Giống on-premise: chạy được nguyên `deploy/sql` và `deploy/backup` (lệnh `BACKUP ... TO DISK`) |
| Dịch vụ SQL được quản lý (vd Azure SQL) | `deploy/backup/*.sql` dùng `BACKUP TO DISK` – **không** chạy được trên dịch vụ quản lý; dùng tính năng sao lưu/khôi phục theo thời điểm của nhà cung cấp và tự kiểm RPO 15 phút/RTO 4 giờ. Theo quyết định của bệnh viện |

Trong mọi trường hợp: chỉ kết nối qua mạng riêng; tài khoản ứng dụng chỉ đọc/ghi (mục 2.4).

### 5.6. Kho tệp

Không có NAS: gắn **đĩa dữ liệu riêng** (attached/block disk) vào máy, định dạng và gắn vào `/srv/ems/files`, `chown 1654:1654`. Bật mã hóa đĩa
của nhà cung cấp nếu có. Nguyên tắc chỉ ghi thêm (KT-04) không được NAS cưỡng chế nữa – bù bằng sao lưu chỉ thêm (`backup-files.sh`) và snapshot.

### 5.7. Sao lưu ngoài máy chủ

Giữ đúng lịch mục 3.15. Bản sao ngoài máy chủ: đưa về **NAS của bệnh viện** qua VPN (phù hợp VH-01) hoặc vùng/trung tâm dữ liệu khác của
nhà cung cấp nếu bệnh viện chấp thuận. Snapshot đĩa của nhà cung cấp chỉ là lớp bổ sung, không thay sao lưu CSDL + kho tệp.

### 5.8. Kết nối về mạng bệnh viện

- **Máy chấm công** nằm trong LAN bệnh viện, gửi ADMS qua **HTTP thường** tới `/iclock/`. Qua internet nên dùng **VPN site-to-site** giữa
  bệnh viện và đám mây; nếu bắt buộc qua internet thì giới hạn nguồn cổng 80 bằng IP công khai của bệnh viện và khai IP được phép cho từng máy.
- **Tải lượt TCP 4370** (Worker chủ động kết nối tới máy chấm công) chỉ làm được qua VPN.
- SMTP nội bộ, AD/SSO sau này (KT-01 phần 2) cũng cần VPN hoặc dịch vụ công khai.

### 5.9. Kết nối ra internet

| Đích | Ai dùng | Mục đích |
| --- | --- | --- |
| `ghcr.io` | Docker trên máy chủ | Kéo image |
| `exp.host` | ems-worker | Thông báo đẩy (`Push__Mode=Expo`) |
| `openapi.zalo.me`, `business.openapi.zalo.me`, `oauth.zaloapp.com` | ems-worker / ems-api | Zalo OA, tin ZBS, làm mới token |
| Nhà cung cấp SMS (`Channels__Sms__Url`) | ems-worker | SMS |
| `maps.googleapis.com`, `*.gstatic.com`, `*.google.com`... | trình duyệt và app | Google Maps (không đi từ máy chủ) |

### 5.10. Tích hợp cần địa chỉ công khai

| Tích hợp | Yêu cầu |
| --- | --- |
| Zalo OA webhook | Khai `https://<tên miền EMS>/api/v1/Public/Zalo/Webhook` trên trang Webhook của ứng dụng Zalo; máy chủ Zalo phải truy cập được địa chỉ này qua HTTPS bằng chứng chỉ công khai. Ảnh `Channels__Zalo__InfoRequestImageUrl` cũng phải là https công khai |
| Khảo sát hài lòng qua đường dẫn | `Crm__Survey__PublicBaseUrl=https://<tên miền EMS>/survey` – khách hàng mở từ ngoài bệnh viện |
| Google Maps | Khóa Maps JavaScript API **giới hạn theo tên miền EMS** (HTTP referrer `https://<tên miền EMS>/*`) trên Google Cloud; app di động dùng cùng khóa (bản đồ chạy trong WebView với địa chỉ gốc là máy chủ EMS). Theo dõi chi phí trên Google Cloud |

Khi triển khai nội bộ (phương án 1, 2), các tích hợp Zalo webhook và khảo sát công khai chỉ hoạt động nếu bệnh viện công bố EMS ra internet
(theo quyết định của bệnh viện).

---

## 6. Cấu hình app di động

| Hạng mục | Nội dung |
| --- | --- |
| Địa chỉ máy chủ | Ở màn hình đăng nhập, người dùng nhập `https://<EMS_SERVER_NAME>` rồi bấm **Đăng nhập** (trang đăng nhập EMS mở trong trình duyệt hệ thống) |
| Điền sẵn địa chỉ | Trước khi build, đổi `extra.defaultApiUrl` trong `mobile/app.json` (mặc định `http://10.0.2.2:5080` – chỉ cho máy ảo Android khi phát triển) thành `https://<EMS_SERVER_NAME>` |
| Chứng chỉ | Nếu dùng CA nội bộ: cài chứng chỉ gốc CA lên từng điện thoại (iPhone: cài hồ sơ rồi bật tin cậy hoàn toàn trong Cài đặt → Cài đặt chung → Giới thiệu → Cài đặt tin cậy chứng nhận). Không cài thì trang đăng nhập không mở |
| Đăng nhập OIDC | Client `ems-mobile`, quay về `emsnah://auth/callback` (đã có trong `ems.env.example`). **Expo Go không đăng nhập OIDC được** (dùng `exp://`) – người dùng thật phải dùng bản build |
| Bản build | `npx eas-cli@latest build` – **chưa cấu hình trong repo**; cần tài khoản Expo của bệnh viện và `projectId`, tài khoản Apple Developer (iOS) và kênh phân phối (Google Play, App Store, MDM hoặc cài nội bộ) – theo quyết định của bệnh viện. Định danh: `vn.nah.ems` (iOS và Android), scheme `emsnah` |
| Thông báo đẩy | `Push__Mode=Expo` trong `ems.env` (hoặc màn Cấu hình hệ thống); Worker ra được `exp.host`; bản build phải có `extra.eas.projectId`. Nội dung đẩy chỉ là "Bạn có N thông báo mới" |
| Chấm công GPS | Quản lý khai **Vùng chấm công** trên web (`/time/geofences`); ngoài vùng vẫn ghi nhưng chờ duyệt |

Chi tiết chức năng: [`mobile/README.md`](../../mobile/README.md), [chương 20](20-app-di-dong.md).

---

## 7. Danh sách kiểm tra sau cài đặt

| # | Hạng mục | Cách kiểm | Đạt |
| --- | --- | --- | --- |
| 1 | DNS đúng | `nslookup <EMS_SERVER_NAME>` từ máy trạm trả IP máy chủ | [ ] |
| 2 | HTTPS hợp lệ, không cảnh báo | Mở `https://<EMS_SERVER_NAME>/` trên máy trạm đã tin CA | [ ] |
| 3 | HTTP chuyển HTTPS | `curl -I http://<EMS_SERVER_NAME>/` trả 301 tới https | [ ] |
| 4 | API sẵn sàng | `/health/ready` trả `Healthy` | [ ] |
| 5 | OIDC đúng tên miền | `https://<EMS_SERVER_NAME>/.well-known/openid-configuration` có `issuer` = `Auth__Oidc__Issuer` | [ ] |
| 6 | Dev-Token đã tắt | `preflight.sh` mục HTTPS báo 404 | [ ] |
| 7 | `preflight.sh` (phương án 1, 2a) | 0 lỗi | [ ] |
| 8 | `check-remote.mjs` từ máy trạm | 0 lỗi | [ ] |
| 9 | Đăng nhập `admin`, đã đổi mật khẩu | Thủ công | [ ] |
| 10 | Đã xóa `Bootstrap__AdminInitialPassword` | `preflight.sh` báo "Không còn mật khẩu khởi tạo" / kiểm biến mức máy | [ ] |
| 11 | Ghi được kho tệp | Tải lên một văn bản thử, tải về lại được | [ ] |
| 12 | Gửi email, SMS, Zalo (kênh nào bật) | Cấu hình hệ thống → thẻ Email (SMTP) / SMS / Zalo OA → **Gửi thử** tới địa chỉ, số của CNTT; thư tới hộp thư, tin tới máy; trạng thái ở Email → Đợt gửi email và Tin SMS / Zalo OA | [ ] |
| 13 | Báo cáo PDF có tiếng Việt | Xuất một báo cáo PDF | [ ] |
| 13a | Ký số VNPT SmartCA (nếu dùng) | Một báo cáo → **Ký số PDF** bằng tài khoản SmartCA thật, xác nhận trên app; mở tệp đã ký bằng Adobe/Foxit thấy chữ ký hợp lệ | [ ] |
| 14 | Worker chạy tác vụ định kỳ | Log Worker có dòng "Dọn OIDC" trong 48 giờ | [ ] |
| 15 | Máy chấm công | Máy hiện "đang kết nối" trên EMS; có lượt chấm mới | [ ] |
| 16 | App di động | Bản build đăng nhập được, chấm công GPS thử | [ ] |
| 17 | Thông báo đẩy (nếu bật) | App nhận "Bạn có N thông báo mới" | [ ] |
| 18 | Google Maps (nếu bật) | Trang Vùng chấm công hiện bản đồ, bảng điều khiển trình duyệt không có lỗi CSP | [ ] |
| 19 | Sao lưu FULL, LOG, kho tệp chạy đúng lịch | Có tệp `.bak`, `.trn` mới; kho tệp sao lưu tăng | [ ] |
| 20 | Diễn tập khôi phục | `restore-drill.ps1` báo **KHỚP**, thời gian < 4 giờ | [ ] |
| 21 | Giám sát `/health/ready` mỗi phút | Công cụ giám sát báo đúng | [ ] |
| 22 | Quyền thư mục bí mật | `/etc/ems` 700, `ems.env` 600 (hoặc ACL Windows tương đương) | [ ] |

---

## 8. Danh sách bàn giao

Ghi đủ vào biên bản; **không** ghi giá trị bí mật vào tài liệu này – chỉ ghi nơi lưu và người giữ.

### 8.1. Hệ thống

| Hạng mục | Giá trị |
| --- | --- |
| Phương án triển khai (1 / 2a / 2b / 3) | ................................ |
| Phiên bản đang chạy (`EMS_IMAGE_TAG`) | ................................ |
| Tên miền EMS | ................................ |
| Máy chủ EMS (tên, IP, hệ điều hành) | ................................ |
| Máy chủ SQL (tên, IP, bản SQL Server, tên CSDL) | ................................ |
| NAS kho tệp (đường dẫn) | ................................ |
| NAS sao lưu ngoài máy chủ (vị trí, đường dẫn) | ................................ |
| Quyết định đặt trên đám mây (nếu phương án 3: số văn bản, ngày) | ................................ |

### 8.2. Tài khoản và bí mật

| Hạng mục | Nơi lưu | Người giữ |
| --- | --- | --- |
| Quản trị máy chủ EMS (root/Administrator) | .................... | .................... |
| Tài khoản DBA | .................... | .................... |
| Tài khoản ứng dụng `ems_app` (mật khẩu trong chuỗi kết nối) | .................... | .................... |
| Tài khoản sao lưu SQL | .................... | .................... |
| Tài khoản `admin` của EMS (đã đổi mật khẩu) | .................... | .................... |
| Tài khoản NAS của EMS / tài khoản dịch vụ Windows | .................... | .................... |
| Token GitHub chỉ đọc (`read:packages`) – ngày hết hạn | .................... | .................... |
| `ems.env` (bản sao an toàn) | .................... | .................... |
| `Settings__MasterKey` | .................... | .................... |
| Mật khẩu `.pfx` OIDC (`Auth__Oidc__CertificatePassword`) | .................... | .................... |
| Tài khoản SMTP | .................... | .................... |
| Expo / Apple Developer / Google Play (nếu có) | .................... | .................... |
| Zalo OA, SMS, Google Cloud (Maps) (nếu có) | .................... | .................... |

### 8.3. Chứng chỉ

| Chứng chỉ | Nơi lưu | Ngày hết hạn | Người gia hạn |
| --- | --- | --- | --- |
| TLS `tls.crt` / `tls.key` | `/etc/ems/certs/` | ............ | ............ |
| OIDC `signing.pfx` | `/etc/ems/oidc/` | ............ (5 năm) | ............ |
| OIDC `encryption.pfx` | `/etc/ems/oidc/` | ............ (5 năm) | ............ |
| CA nội bộ (gốc) đã phát cho máy trạm/điện thoại | ............ | ............ | ............ |
| Chứng chỉ TLS của SQL Server | ............ | ............ | ............ |

### 8.4. Sao lưu

| Hạng mục | Giá trị |
| --- | --- |
| Lịch FULL / LOG / kho tệp | 01:00 hằng ngày / 15 phút / sau mỗi LOG (hoặc: ........) |
| Thư mục sao lưu trên máy SQL | ................................ |
| Nơi chép ngoài máy chủ | ................................ |
| Thời gian giữ | FULL+LOG 35 ngày; 1 FULL/tháng × 12 tháng; kho tệp vĩnh viễn |
| Lần diễn tập khôi phục gần nhất (ngày, thời gian, kết quả) | ................................ |

### 8.5. Liên hệ (VH-02)

| Vai trò | Họ tên | Điện thoại | Ghi chú |
| --- | --- | --- | --- |
| CNTT – máy chủ, mạng, sao lưu, khôi phục | ............ | ............ | |
| DBA | ............ | ............ | Khôi phục chỉ khi chủ nghiệp vụ đồng ý bằng văn bản |
| Nhóm phát triển – lỗi ứng dụng | ............ | ............ | |
| Chủ nghiệp vụ | ............ | ............ | |
| Nhóm chat trực sự cố | ............ | | Trực giờ hành chính trong UAT |

---

## 9. Xử lý sự cố

| Hiện tượng | Nguyên nhân thường gặp | Cách xử lý |
| --- | --- | --- |
| `docker compose` báo "Đặt EMS_... " | Thiếu biến trong `compose.env` | Điền đủ `EMS_SECRETS_DIR`, `EMS_FILES_DIR`, `EMS_IMAGE_TAG`, `EMS_SERVER_NAME` |
| `pull` báo `denied` / `unauthorized` | Chưa `docker login ghcr.io` hoặc token hết hạn/thiếu `read:packages` | Tạo token mới, đăng nhập lại (mục 3.7) |
| ems-api dừng ngay, log "Thiếu Auth__Oidc__Issuer" hoặc "Thiếu chứng chỉ ký/mã hóa token OIDC" | Thiếu biến hoặc tệp `.pfx` | Mục 2.6, 3.5, 3.6 |
| ems-api không đọc được `.pfx` | Sai chủ/quyền hoặc sai mật khẩu | `chown 1654`, `chmod 400`; kiểm mật khẩu = `Auth__Oidc__CertificatePassword` |
| ems-web không khởi động, `nginx -t` lỗi chứng chỉ | nginx (uid 101) không đọc được `tls.key`, hoặc thiếu tệp | `chown 101 tls.key`; kiểm `/etc/ems/certs/` |
| `/health/ready` trả 503 | API không kết nối được CSDL | Kiểm `ConnectionStrings__Ems`, tường lửa 1433, tài khoản `ems_app` |
| Lỗi kết nối SQL về chứng chỉ (vd "certificate chain ... not trusted") | Chuỗi kết nối mẫu `Encrypt=True;TrustServerCertificate=False`, chứng chỉ SQL Server do CA nội bộ cấp mà image không tin | Dùng chứng chỉ SQL do CA mà ứng dụng tin, hoặc (đánh giá rủi ro) `TrustServerCertificate=True` – theo quyết định của bệnh viện; báo nhóm phát triển nếu cần đưa CA nội bộ vào image |
| Áp `deploy/sql` báo lỗi `QUOTED_IDENTIFIER` | Chạy `sqlcmd` thiếu `-I` | Chạy lại với `-I` (script idempotent) |
| Đăng nhập báo sai địa chỉ quay về (`redirect_uri`) | `Auth__Oidc__Clients__0__RedirectUris__0` không khớp tên miền | Sửa thành `https://<EMS_SERVER_NAME>/auth/callback`, khởi động lại ems-api (client đồng bộ mỗi lần khởi động) |
| Web/app báo token không hợp lệ sau khi đổi tên miền | `Auth__Oidc__Issuer` cũ | Sửa issuer + địa chỉ client, khởi động lại; người dùng đăng nhập lại |
| Mọi người bị đăng xuất | Đã đổi chứng chỉ OIDC | Bình thường – đăng nhập lại |
| Trình duyệt/app báo lỗi chứng chỉ | Máy chưa tin CA nội bộ, hoặc chứng chỉ thiếu SAN/chuỗi trung gian | Cài CA; cấp lại chứng chỉ đúng SAN, `tls.crt` kèm chuỗi trung gian |
| App: trang đăng nhập không mở / không quay về app | Điện thoại chưa tin CA; hoặc dùng Expo Go | Cài CA; dùng bản build (Expo Go không hỗ trợ `emsnah://`) |
| App không nhận thông báo đẩy | `Push__Mode` chưa đặt; Worker không ra được `exp.host`; bản build thiếu `projectId`; Expo Go trên Android | Kiểm từng điểm; trong app vẫn xem được thông báo |
| Tải lên văn bản báo 413 | Tệp > 25 MB (giới hạn yêu cầu 30 MB) | Giảm kích thước tệp |
| Lỗi 429 ở trang đăng nhập/khảo sát | Vượt 10 yêu cầu/giây mỗi IP (nginx) | Chờ; kiểm có công cụ dò quét không |
| Xuất PDF lỗi "Không tìm thấy phông TTF có tiếng Việt" | Chạy ngoài image Docker, máy thiếu phông; image ems-worker dựng trước 2026-12-13 (chưa có phông – dựng lại) | Đặt `Documents__Pdf__SerifRegularFontPath`... (mục 4.3.9); Linux: cài `fonts-liberation` |
| Không ghi được tệp, lỗi quyền | uid 1654 (hoặc tài khoản dịch vụ Windows) không có quyền trên `EMS_FILES_DIR` / `.incoming` | Cấp quyền tạo/ghi; `.incoming` cần cả xóa |
| Máy chấm công "Mất kết nối" | Sai địa chỉ ADMS (phải HTTP cổng 80), tường lửa, IP máy không nằm trong dải được phép | Kiểm cấu hình máy, Nhật ký đồng bộ trên EMS; với tải lượt: mở TCP 4370 |
| Máy chấm công bị từ chối dù đúng IP (Windows/IIS) | ARR ghép cổng vào `X-Forwarded-For` | `includePortInXForwardedFor=False` (mục 4.3.2) |
| Giá trị bí mật trên màn Cấu hình hệ thống "mất" | `Settings__MasterKey` bị đổi/thiếu, hoặc API và Worker khác khóa | Đặt lại đúng khóa; nếu mất khóa thì nhập lại các giá trị |
| Bản đồ không hiện, bảng điều khiển có lỗi CSP hoặc lỗi khóa | Khóa Maps sai/giới hạn sai tên miền | Kiểm giới hạn referrer trên Google Cloud |
| Zalo webhook không nhận sự kiện | EMS không truy cập được từ internet bằng HTTPS công khai | Mục 5.10 |
| Worker trên Windows báo lỗi 1053 khi khởi động dịch vụ | Bản Worker cũ (trước 2026-11-28) chưa hỗ trợ Windows Service, hoặc thiếu biến môi trường/kết nối SQL | Dùng bản mới; xem Event Viewer → Application (mục 4.3.7) |
| `preflight.sh` cảnh báo còn mật khẩu khởi tạo | Chưa xóa `Bootstrap__AdminInitialPassword` | Xóa dòng, `up -d` |

Khi báo lỗi cho nhóm phát triển: gửi **mã tương quan** trong thông báo lỗi, thời điểm, tài khoản (không gửi mật khẩu), đoạn log liên quan.

---

## 10. Tham chiếu tệp trong repo

| Tệp | Nội dung |
| --- | --- |
| `deploy/README.md` | Tài liệu triển khai gốc: GHCR, đăng nhập, chạy/nâng cấp/quay lui |
| `deploy/docker-compose.prod.yml` | Compose UAT/production (3 dịch vụ) |
| `deploy/prod/compose.env.example`, `deploy/prod/ems.env.example` | Mẫu biến |
| `deploy/uat/README.md`, `deploy/uat/preflight.sh` | Thứ tự dựng UAT, kiểm tra máy chủ |
| `deploy/sql/*.sql` | Script lược đồ idempotent theo schema |
| `deploy/backup/*` | Script sao lưu, đồng bộ kho tệp, diễn tập khôi phục |
| `src/Ems.Api/Dockerfile`, `src/Ems.Worker/Dockerfile`, `web/Dockerfile` | Cách build 3 image |
| `web/nginx/default.conf.template`, `web/nginx/security-headers.conf` | Cấu hình nginx, header bảo mật |
| `tools/uat/check-remote.mjs`, `tools/uat/accounts.mjs` | Kiểm tra từ máy trạm, tạo tài khoản hàng loạt |
| `tools/RestoreCheck` | Đối soát sau khôi phục |
| `mobile/README.md`, `mobile/app.json` | App di động |
| `.github/workflows/ci.yml` | Build, kiểm thử, phát hành image |
