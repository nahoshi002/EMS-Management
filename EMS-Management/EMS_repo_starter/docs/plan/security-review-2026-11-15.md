# Rà soát bảo mật GĐ 7 – 2026-11-15

Phạm vi: NFR-SEC-001 (bảo vệ truy cập), NFR-SEC-002 (thu hồi phiên), NFR-SEC-003 (mã hóa và bí mật) trên mã nguồn `develop` và API dev (LocalDB).
Phương pháp: đọc mã các điểm rủi ro cao + kiểm tra tự động trên API thật. Kết quả nghiệm thu UAT-157/158/159 vẫn cần chạy lại trên môi trường UAT.

## Kết quả kiểm tra

| # | Hạng mục | Kết quả | Bằng chứng |
| --- | --- | --- | --- |
| 1 | Mọi API khi **không có token** | Đạt – 645/645 thao tác trả 401 (trừ `/api/v1/Public/*` có chủ đích) | `web/e2e/security.e2e.ts` |
| 2 | Tài khoản **không có vai trò nào** gọi mọi API | Đạt – 601 trả 403; 2xx chỉ ở 8 API "của tôi" (Me, trang chủ cá nhân, thông báo, việc/văn bản của tôi, ảnh của tôi, tên công ty); 0 lỗi 5xx | `web/e2e/security.e2e.ts` |
| 3 | **Đổi ID** đọc/sửa dữ liệu người khác với phạm vi Self (hồ sơ, danh sách nhân viên, lịch ca, đơn nghỉ, bảng công, lượt chấm gốc, ảnh, sửa/hủy đơn của người khác) | Đạt – 18/18 bị chặn (404/403 hoặc danh sách rỗng) | smoke IDOR (scratchpad) + unit test phạm vi ở 13 phân hệ |
| 4 | Token giả mạo chữ ký / hết hạn | Đạt – 401 | `web/e2e/security.e2e.ts` |
| 5 | Đăng nhập Dev-Token | Đạt – chỉ ánh xạ khi `ASPNETCORE_ENVIRONMENT=Development` (`Program.cs`) | đọc mã |
| 6 | Mặc định bắt buộc đăng nhập | Đạt – fallback policy RequireAuthenticatedUser; quyền chi tiết ở pipeline use case | `AuthenticationSetup.cs`, kiểm thử kiến trúc |
| 7 | Thu hồi phiên / khóa tài khoản (NFR-SEC-002 ≤ 5 phút) | Đạt – kiểm trạng thái tài khoản và Session_Revocation ở **mỗi yêu cầu** (hiệu lực tức thì) | `ValidateSessionAsync` |
| 8 | Lỗi 500 không lộ chi tiết | Đạt – thông điệp chung + mã tương quan; chi tiết chỉ ghi log | `GlobalExceptionHandler` |
| 9 | Token khảo sát công khai | Đạt – 256 bit ngẫu nhiên (RandomNumberGenerator) | `SurveyUseCases.cs` |
| 10 | Thư viện có lỗ hổng | Đạt – .NET 79/79 project không có gói lỗ hổng (gồm phụ thuộc gián tiếp); web 0; mobile chỉ mức trung bình trong công cụ build/test | `dotnet list package --vulnerable`, `npm audit` |
| 11 | Bí mật trong repo | Đạt – không thấy mật khẩu/khóa trong tệp đã commit; khóa ký JWT ≥ 32 ký tự, lấy từ biến môi trường | quét mẫu + `JwtOptions` |
| 12 | Log | Đạt – production `Microsoft.AspNetCore: Warning` (không ghi đường dẫn yêu cầu); không ghi token | `appsettings.json` |
| 13 | HTTPS, header bảo mật | Đạt sau khi sửa – HSTS, nosniff, X-Frame-Options, Referrer-Policy, **thêm CSP và Permissions-Policy**; HTTP chuyển HTTPS (trừ /iclock trong LAN) | `web/nginx/*`; CSP kiểm trên 15 trang, 0 vi phạm |
| 14 | Token trên app di động | Đạt – Keychain/Keystore (expo-secure-store); tệp văn bản tải về xóa khi đăng xuất | `mobile/src/lib/secureStorage.ts` |
| 15 | Số tự sinh khi đồng thời | Đã sửa (c384bd3) – trước đây trùng số → 409 | kiểm thử tải, integration test |

## Đã sửa trong đợt này

- **CSP + Permissions-Policy** ở nginx: chỉ cho tài nguyên cùng nguồn; script không inline/eval; style inline cho Ant Design; ảnh `data:`/`blob:`.
- **Giới hạn tần suất** API công khai `/api/v1/Public/*` ở nginx: 10 yêu cầu/giây mỗi IP (dư 20), vượt → 429.
- **Thông điệp trùng khóa** không còn tên bảng/ràng buộc CSDL (trước: "… (Document.Document)"); tên ràng buộc chỉ ghi log.
- **Kiểm thử bảo mật tự động** đưa vào repo: `web/e2e/security.e2e.ts`.

## Còn mở – cần quyết định hoặc làm trước go-live

| Mức | Hạng mục | Ghi chú |
| --- | --- | --- |
| ~~Cao – chặn go-live~~ **Đã xong 2026-11-22** | KT-01: máy chủ OIDC (OpenIddict) trong API, web và app đăng nhập qua `/connect/*` (ADR-0006); Dev-Token chỉ còn ở Development. Còn lại phần 2 (SSO bằng tài khoản bệnh viện) chờ CNTT cho biết Entra ID hay ADFS. | – |
| Trung bình → **Giảm 2026-11-23** | Máy chấm công `/iclock` nhận diện bằng số serial; nếu không khai IP/CIDR được phép, ai biết serial trong mạng có thể gửi lượt giả | Chủ dự án chốt: EMS **chủ động kết nối máy qua IP tĩnh** (mặc định) – lượt do EMS tải về, không qua `/iclock`, và EMS đối chiếu số serial của máy mỗi lần tải. Chỉ máy để "Máy tự đẩy (ADMS)" còn rủi ro này – với các máy đó vẫn nên khai `Allowed_Address` |
| ~~Thấp~~ **Đã xong 2026-11-23** | Một số endpoint kiểm định dạng (vd mã trạng thái) trước khi kiểm quyền → người không quyền nhận 400 thay vì 403 | `RequirePermissionOf<TLệnh>()` kiểm quyền của lệnh ở tầng phân quyền (trước khi đọc body/tệp) cho 16 endpoint thiết bị, kiểm định, mẫu email, đối soát thư và tải tệp; vẫn ghi nhật ký truy cập bị từ chối. Còn 415 khi sai kiểu nội dung (multipart) – do định tuyến ASP.NET từ chối trước mọi kiểm tra, không lộ dữ liệu; `web/e2e/security.e2e.ts` khẳng định |
| ~~Thấp~~ **Đã xong 2026-11-22** | Nhật ký truy cập nginx ghi đường dẫn chứa token khảo sát | `/api/v1/Public/` và `/survey/` ghi nhật ký bằng định dạng `ems_redacted` (giữ IP, thời điểm, mã trạng thái; không ghi đường dẫn/token) |
| Thông tin | Chưa có kiểm thử xâm nhập độc lập | Đề xuất thuê đơn vị độc lập kiểm thử trên UAT trước go-live |
