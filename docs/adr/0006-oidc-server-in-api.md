# 0006 · Máy chủ đăng nhập OIDC ngay trong Ems.Api (OpenIddict), tài khoản riêng của EMS

- **Trạng thái:** Đã chấp nhận
- **Ngày:** 2026-11-22
- **Người quyết định:** chủ dự án (KT-01)
- **Liên quan:** KT-01, FR-IAM-001, FR-IAM-007, FR-SYS-007, NFR-SEC-001, NFR-SEC-003

## Bối cảnh

Trước quyết định này, ngoài Development không có cách đăng nhập nào: Dev-Token chỉ bật ở Development, còn compose production đòi
`Auth__Jwt__Authority` của một máy chủ OIDC chưa có. Bệnh viện muốn dùng tài khoản riêng của EMS trước, nối AD (SSO) sau khi CNTT sẵn sàng.
Web, cổng khách hàng và app di động cần cùng một cách đăng nhập. Hệ thống chạy trên máy chủ nội bộ, ít người vận hành.

## Các phương án

1. **Máy chủ định danh riêng (Keycloak…)** – đủ tính năng, nối AD sẵn; thêm một dịch vụ cần vận hành, sao lưu, nâng cấp, và chính sách
   khóa tăng dần của KT-01 phải cấu hình/viết plugin ngoài EMS.
2. **ASP.NET Core Identity + cookie** – đơn giản cho web; app di động và cổng khách hàng phải tự làm token, không theo chuẩn OIDC.
3. **OpenIddict trong Ems.Api, tài khoản EMS** – chuẩn OIDC (mã ủy quyền + PKCE, refresh token), không thêm dịch vụ; tự viết trang đăng nhập
   và quy tắc mật khẩu/khóa trong module Security; nối AD sau bằng OpenIddict Client.

## Quyết định

Chọn phương án 3.

- Gói `OpenIddict.AspNetCore` và `OpenIddict.EntityFrameworkCore` 7.9 (EF Core được nâng lên bản vá 10.0.15 theo yêu cầu của OpenIddict).
- Endpoint `/connect/authorize`, `/connect/token`, `/connect/endsession`, `/.well-known/openid-configuration`; trang `/account/login`,
  `/account/change-password` do API trả về (HTML thuần, chống giả mạo yêu cầu, cookie đăng nhập `.ems.login` 8 giờ).
- Client công khai cấu hình bằng `Auth:Oidc:Clients` (`ems-web` gồm cả cổng khách hàng; `ems-mobile` với scheme `emsnah`), đồng bộ mỗi lần khởi động.
- Mật khẩu: bảng mở rộng `Security.User_Credential` (1–1 với `User`), băm PBKDF2 của ASP.NET Core; chính sách và thang khóa nằm trong entity.
- Access token mã hóa (JWE) mang các claim `sub`, `company_id`, `login`, `iat` như trước; API kiểm bằng OpenIddict Validation, rồi kiểm
  phiên/khóa (`ValidateSessionAsync`) ở mỗi yêu cầu và ở mỗi lần làm mới token → khóa tài khoản có hiệu lực ngay.
- Dev-Token (JWT HMAC) giữ cho Development và bộ kiểm thử; một policy scheme chọn cách kiểm theo dạng token.

## Hệ quả

- **Bảng kỹ thuật ngoài sổ 06:** `Security.OIDC_Application`, `OIDC_Authorization`, `OIDC_Scope`, `OIDC_Token` (DbContext riêng
  `AuthDbContext`, lịch sử migration `__EFMigrationsHistory_Auth`, script `deploy/sql/03b_SecurityAuth.sql`). Không phải dữ liệu nghiệp vụ,
  không qua ModelGen.
- **Dọn token (chốt 2026-11-22):** job Worker `SEC.OidcTokenPrune` chạy mỗi 24 giờ, gọi `PruneAsync` của OpenIddict cho token và ủy quyền:
  xóa cứng dòng **tạo trước 30 ngày và đã hết hạn/thu hồi/không còn hiệu lực**; dòng còn hiệu lực hoặc mới hơn được giữ. Mốc luôn ≥ hạn refresh
  token + 1 ngày (nâng tự động nếu cấu hình ngắn hơn) để không ảnh hưởng phiên đang dùng và việc phát hiện refresh token bị dùng lại.
  Đây là bảng kỹ thuật của OpenIddict, không phải dữ liệu nghiệp vụ: lịch sử đăng nhập nằm ở nhật ký kiểm toán (`Login_Succeeded`,
  `Login_Failed`, `Login_Rejected_Locked`, `Password_Changed`), thu hồi phiên ở `Security.Session_Revocation` – nên không thuộc quy tắc
  "không xóa cứng" của hồ sơ nghiệp vụ. Cấu hình `Auth:Oidc:Pruning` (`Enabled`, `RetentionDays`, `IntervalHours`) của Worker.
- **Bí mật mới:** hai chứng chỉ ký/mã hóa token (.pfx) trong `EMS_SECRETS_DIR/oidc`; đổi chứng chỉ làm mọi token cũ mất hiệu lực.
  Thiếu `Auth__Oidc__Issuer` hoặc chứng chỉ ngoài Development → API dừng khi khởi động.
- **nginx:** chuyển `/connect/`, `/account/`, `/.well-known/` tới API; CSP `form-action` của `/account/` thêm `emsnah:` vì chuỗi chuyển hướng
  sau khi gửi form kết thúc ở app di động.
- **Đã gặp khi làm:** handler minimal API dạng `(HttpContext) => Task<IResult>` bị coi là `RequestDelegate` (kết quả bị bỏ qua); mô tả lỗi
  của OpenIddict Validation đi vào header `WWW-Authenticate` nên phải là ASCII. Cả hai có kiểm thử tích hợp.
- **Việc sau:** "Đăng nhập bằng tài khoản bệnh viện" (AD) qua OpenIddict Client – nút trên trang đăng nhập, ánh xạ vào `User.IdentitySubject`.
  Chưa có "quên mật khẩu" tự phục vụ (tài liệu nguồn không nêu); quản trị cấp mật khẩu tạm.
