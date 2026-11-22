# Dựng môi trường UAT – từng bước cho CNTT

Đi kèm kế hoạch UAT (`EMS-Management/EMS_repo_starter/docs/plan/uat-plan-2026-11-22.md`, mục 1–2). Chi tiết từng lệnh ở `deploy/README.md`;
tệp này là thứ tự làm và cách tự kiểm tra sau mỗi bước. Không đưa mật khẩu, chuỗi kết nối, khóa vào repo hoặc vào phiếu yêu cầu.

| Bước | Ai | Việc | Kiểm tra |
| --- | --- | --- | --- |
| 1 | CNTT | Máy chủ Linux, Docker Engine + compose plugin, mở 80/443 trong mạng nội bộ; bản ghi DNS `EMS_SERVER_NAME` (vd `ems-uat.nah.local`) trỏ về máy chủ | `docker compose version`; `nslookup` từ máy trạm |
| 2 | CNTT | Chứng chỉ TLS do CA nội bộ cấp cho đúng tên miền (SAN), đặt `/etc/ems/certs/tls.crt` (kèm chuỗi trung gian) và `tls.key` | `preflight.sh` mục Chứng chỉ TLS |
| 3 | CNTT | Tạo 2 chứng chỉ token OIDC theo `deploy/README.md` mục Đăng nhập (`/etc/ems/oidc/*.pfx`, chown 1654) | `preflight.sh` mục Chứng chỉ token OIDC |
| 4 | DBA | Tạo CSDL UAT và tài khoản ứng dụng (không `db_owner`), chạy `deploy/sql/*.sql` theo thứ tự; **sao lưu đầy đủ** ngay sau đó | Nhật ký chạy script không lỗi |
| 5 | CNTT | `/etc/ems/ems.env` (từ `deploy/prod/ems.env.example`): chuỗi kết nối, `Auth__Oidc__Issuer=https://<EMS_SERVER_NAME>/`, client `ems-web` quay về `https://<EMS_SERVER_NAME>/auth/callback`, SMTP thử; `/etc/ems/compose.env` với `EMS_IMAGE_TAG=develop-<sha>` | `preflight.sh` mục compose.env, Thư mục bí mật |
| 6 | CNTT | Lần đầu thêm `Bootstrap__Enabled=true` và `Bootstrap__AdminInitialPassword=<tạm>` → `pull` + `up -d` → đăng nhập `admin` trên trình duyệt, đổi mật khẩu → **xóa dòng mật khẩu khởi tạo** → `up -d` | `preflight.sh` báo "Không còn mật khẩu khởi tạo" |
| 7 | CNTT | Chạy kiểm tra trên máy chủ | `sudo bash deploy/uat/preflight.sh /etc/ems/compose.env` → **0 lỗi** |
| 8 | CNTT | Từ một máy trạm trong mạng bệnh viện (đã cài CA nội bộ) | `node tools/uat/check-remote.mjs https://<EMS_SERVER_NAME>` → **0 lỗi** |
| 9 | Quản trị nghiệp vụ | Nhập danh mục và dữ liệu mẫu đã duyệt (màn Nhập dữ liệu), cấu hình quy trình duyệt; chủ dữ liệu đối soát | Kế hoạch UAT mục 1 dòng 3–4 |
| 10 | Quản trị | Soạn vai trò từ mẫu (màn Vai trò → **Áp dụng mẫu vai trò**), rồi tạo tài khoản người thử bằng `tools/uat/accounts.mjs` (mục dưới) | Mỗi người thử đăng nhập được và buộc đổi mật khẩu |
| 11 | CNTT | Lịch sao lưu theo `deploy/backup/` và sổ tay sao lưu – khôi phục; sao lưu trước ngày UAT đầu tiên | Bản sao lưu đầu tiên khôi phục thử được |
| 12 | CNTT | App di động: bản build nội bộ trỏ về `https://<EMS_SERVER_NAME>`, cài CA nội bộ lên điện thoại thử | Đăng nhập app thành công |

## Kiểm tra trên máy chủ – `deploy/uat/preflight.sh`

Chỉ đọc, không in giá trị bí mật. Kiểm: công cụ (docker, compose, openssl, curl); `compose.env` (tag không phải `latest`); quyền thư mục bí mật
(700) và `ems.env` (600); các biến bắt buộc của `ems.env` có giá trị, issuer và địa chỉ quay về khớp tên miền, không còn mật khẩu khởi tạo admin,
không bật tự migrate; chứng chỉ TLS còn hạn, có SAN đúng tên miền, khóa khớp và nginx (uid 101) đọc được; hai tệp `.pfx` mở được bằng mật khẩu
trong `ems.env` và ems-api (uid 1654) đọc được; thư mục tệp ghi được; `compose config`, ba container chạy, `nginx -t`, log 24 giờ không có lỗi
nghiêm trọng, Worker đã chạy job dọn token; `/health/ready`, OIDC discovery issuer, Dev-Token đã tắt (gọi qua 127.0.0.1 với đúng tên miền).
Mã thoát = số lỗi.

## Kiểm tra từ máy trạm – `tools/uat/check-remote.mjs`

Cần Node.js 20+ trên máy trạm. Chứng chỉ do CA nội bộ cấp: `NODE_EXTRA_CA_CERTS=/đường/dẫn/ca-noi-bo.pem` (máy trạm chưa tin CA thì
người dùng cũng sẽ gặp lỗi chứng chỉ – đây là kiểm tra thật, không bỏ qua). Kiểm: HTTP chuyển HTTPS, header bảo mật (HSTS, nosniff,
X-Frame-Options, Referrer-Policy, CSP), `/health/ready`, OIDC discovery (issuer, các endpoint cùng địa chỉ, PKCE S256), client `ems-web` và
`ems-mobile` nhận đúng địa chỉ quay về, trang đăng nhập có chống giả mạo, CSP của `/account/` cho phép quay về app (`emsnah:`), API từ chối khi
không có token, Dev-Token/Scalar/OpenAPI không mở.

## Tạo tài khoản người thử – `tools/uat/accounts.mjs`

1. Quản trị soạn các vai trò cần cho UAT trên màn **Vai trò** (Áp dụng mẫu vai trò → chỉnh → Lưu). Công cụ chỉ **gán** vai trò có sẵn.
2. Lập tệp CSV (UTF-8):

   ```csv
   loginName,employeeCode,roleCode,scope,departmentCode
   dd.lan,NV0012,DIEU_DUONG,Self,
   tk.noi,NV0003,TRUONG_KHOA,Department,KNOI
   kt.luong,NV0101,KE_TOAN_LUONG,Company,
   ```

   `scope` = `Company` / `Department` (kèm `departmentCode`) / `Self`; một người nhiều vai trò thì lặp dòng; `employeeCode` trống = tài khoản dịch vụ.
3. Chạy (người chạy cần quyền `IAM.User.Read`, `IAM.User.Create`, `IAM.User.ResetPassword`, `IAM.Role.Read`, `IAM.UserRole.Read`,
   `IAM.UserRole.Assign`, cùng `HR.Employee.Read` và `ORG.Department.Read` để tra mã – tài khoản `admin` kỹ thuật mặc định **không** đọc được
   hồ sơ nhân viên theo AC12, nên dùng tài khoản quản trị nghiệp vụ có đủ quyền):

   ```bash
   node tools/uat/accounts.mjs --server https://<EMS_SERVER_NAME> --csv nguoi-thu.csv --out mat-khau-tam.csv --login <tài khoản quản trị>
   ```

   Công cụ hỏi mật khẩu (gõ tay, không hiện), đăng nhập qua trang đăng nhập EMS như trình duyệt. Tài khoản quản trị phải đã đổi mật khẩu lần đầu.
   Dòng sai (không có vai trò/đơn vị/nhân viên) bị báo lỗi và **không** tạo tài khoản dở dang. Chạy lại an toàn: tài khoản/vai trò đã có thì bỏ qua;
   `--reset-password` cấp lại mật khẩu tạm cho tài khoản đã có.
4. `mat-khau-tam.csv` chứa mật khẩu tạm: trao riêng từng người (không gửi nhóm), rồi **xóa tệp**. Người thử buộc đổi mật khẩu ở lần đăng nhập đầu.

## Sau khi môi trường sẵn sàng

- Nhóm phát triển: chụp lại ảnh app di động sau đăng nhập cho chương 20 (`tools/guide-screenshots/`), chạy lại đo tải (UAT-155,
  `tools/LoadTest`, xem `docs/plan/loadtest-baseline-2026-11-15-dev.md`) trên **một CSDL riêng** ở máy chủ SQL UAT – công cụ sinh dữ liệu giả, không chạy vào CSDL UAT nghiệp vụ.
- Chủ nghiệp vụ: chạy ca theo kế hoạch UAT, ghi kết quả vào sheet UAT của sổ 06.
