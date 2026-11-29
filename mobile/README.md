# EMS NAH – app di động

App cho nhân viên (KT-05, chốt 2026-11-14). Expo SDK 58 + React Native + TypeScript.

| Tab / màn hình | Chức năng | Quyền máy chủ |
| --- | --- | --- |
| Trang chủ | Thao tác nhanh, ô "Việc của tôi" từ trang tổng quan | theo từng ô |
| Chấm công | Chấm công GPS một chạm, lượt 7 ngày, lịch ca 14 ngày | `TIME.MobilePunch.Use`, `TIME.ShiftAssignment.Read` |
| Đơn nghỉ | Quỹ phép, tạo và trình đơn, đơn của tôi | `TIME.LeaveRequest.*` |
| Việc của tôi | Duyệt hồ sơ SYS; văn bản cần xác nhận đọc (mở tệp rồi xác nhận); văn bản được giao (mở tệp mới nhất, báo kết quả) | `SYS.WorkflowTask.Decide`, `DOC.*` |
| Thiết bị | Lịch đặt của tôi (bắt đầu có kiểm tra điều kiện, kết thúc, hủy), đặt lịch, báo hỏng | `AST.EquipmentBooking.Create`, `AST.MaintenanceRequest.Create` |
| Thông báo | Thông báo của tôi, đánh dấu đã đọc; số chưa đọc trên tab và biểu tượng app | đăng nhập |
| Cá nhân | Hồ sơ, phiếu lương, đăng xuất | `PAY.Payslip.Read` |

## Quy tắc chấm công GPS (chốt 2026-11-14)

- Quản lý khai báo **vùng chấm công** trên web (`/time/geofences`): toạ độ tâm, bán kính (mặc định 200 m).
- Trong bất kỳ vùng đang dùng nào → lượt **được nhận ngay** (thành lượt chấm công gốc, nguồn `Mobile`).
- Ngoài vùng, điện thoại báo **vị trí giả lập**, hoặc **không có vị trí** → lượt **vẫn được ghi** nhưng **chờ duyệt** (`/time/mobile-punches`).
  Người chấm không tự duyệt lượt của mình (BR-WF-01).
- Thời điểm tính công = lúc máy chủ nhận (không theo giờ điện thoại). Mất mạng: app giữ lượt và gửi lại đúng mã, máy chủ không tạo lượt thứ hai.
- Không gắn tài khoản với một điện thoại.

## Mở tệp văn bản

App tải phiên bản qua `GET /Document_Version/{id}/Download` (máy chủ kiểm quyền và ghi nhật ký tải như web) vào thư mục tạm của app, rồi mở bằng
trình xem của hệ điều hành (Quick Look trên iOS, ứng dụng xem tệp trên Android); máy không xem được loại tệp thì hiện bảng chọn ứng dụng.
Mỗi lần mở đều tải lại; tệp tạm bị xóa khi đăng xuất.

## Thông báo đẩy

Expo Push. Máy chủ (Worker, `Push:Mode=Expo`) chỉ đẩy câu chung "Bạn có N thông báo mới". Nội dung chi tiết chỉ xem trong app theo quyền.
Đẩy từ xa cần **bản build** (development build hoặc bản phát hành) có `extra.eas.projectId`. Trong Expo Go trên Android không nhận được thông báo đẩy,
các chức năng khác vẫn chạy.

## Chạy thử

```sh
npm ci
npx expo start            # quét QR bằng Expo Go (không có thông báo đẩy)
npm run typecheck
npm test
npm run gen:api           # khi API chạy ở http://localhost:5080 (dùng openapi-typescript của web)
```

Màn hình đăng nhập hỏi **địa chỉ máy chủ** (mặc định `http://10.0.2.2:5080` – API trên máy tính khi chạy bằng Android Emulator) rồi bấm
**Đăng nhập**: trang đăng nhập EMS mở trong trình duyệt hệ thống (KT-01 – OIDC mã ủy quyền + PKCE, `expo-auth-session`; client
`ems-mobile`, redirect `emsnah://auth/callback`). Mật khẩu chỉ nhập ở trang của máy chủ. Refresh token giữ trong kho khóa (mỗi token
một khóa), tự làm mới access token; **Đăng xuất** đăng xuất luôn khỏi máy chủ (`/connect/endsession`) để máy dùng chung không tự
đăng nhập lại. Redirect `emsnah://` cần bản build phát triển/phát hành (Expo Go dùng `exp://` – chưa khai báo ở máy chủ).
Bản phát triển (`__DEV__`) có thêm **Đăng nhập nhanh (Dev-Token)** bằng mã công ty + tên đăng nhập.

### Chạy trên điện thoại Android cắm dây USB (khi chưa có UAT)

Điện thoại không cần chung mạng Wi-Fi: `adb reverse` chuyển `localhost:8081` (Expo) và `localhost:5080` (API Development) của điện thoại
về máy tính qua dây.

1. Một lần: cài **Android Platform Tools** (adb) từ trang của Google; trên điện thoại bật **Tùy chọn nhà phát triển → Gỡ lỗi USB**; cài
   **Expo Go** từ CH Play.
2. Chạy API Development (cổng 5080), cắm dây, chấp nhận "Cho phép gỡ lỗi USB" trên điện thoại.
3. `powershell -ExecutionPolicy Bypass -File mobile\scripts\usb-android.ps1` – script kiểm tra điện thoại, nối cổng, rồi chạy
   `npx expo start --localhost --android` (Expo Go tự mở app).
4. Trong app: **Địa chỉ máy chủ** `http://localhost:5080` → **Đăng nhập nhanh (Dev-Token)**.

Giới hạn của Expo Go: **không có thông báo đẩy** (Expo Go trên Android không nhận push từ SDK 53) và **không đăng nhập OIDC** (Expo Go
dùng `exp://`, máy chủ chỉ khai báo `emsnah://`) – dùng Dev-Token. Chấm công GPS, mở tệp văn bản, chọn ngày/giờ chạy như bản thật.
Muốn thử push/OIDC: tạo bản build phát triển (`npx expo run:android`, cần Android SDK) hoặc EAS Build.
### Chạy trên iPhone (máy tính Windows)

Expo Go trên iPhone không chạy qua dây USB, và bản build iOS cần máy Mac (Xcode) hoặc EAS Build kèm tài khoản Apple Developer. Cách thử
được ngay: iPhone dùng **Wi-Fi cùng mạng** với máy tính.

1. iPhone: cài **Expo Go** từ App Store; kết nối Wi-Fi cùng router với máy tính (vd máy tính `192.168.1.8`).
2. API Development nghe trên mạng nội bộ: đặt `ASPNETCORE_URLS=http://0.0.0.0:5080` khi chạy `src/Ems.Api` (chỉ dùng ở mạng nội bộ – bản
   Development có Dev-Token).
3. Expo: `npx expo start` (mặc định mạng LAN, cổng 8081) → quét QR bằng Camera iPhone hoặc trong Expo Go nhập `exp://<IP máy tính>:8081`.
4. Tường lửa Windows phải cho vào cổng 8081 và 5080 trên mạng **Private** – người quản trị máy chạy (PowerShell quyền Administrator):
   `New-NetFirewallRule -DisplayName "EMS dev (Expo 8081, API 5080)" -Direction Inbound -Protocol TCP -LocalPort 8081,5080 -Action Allow -Profile Private`
   (gỡ khi xong: `Remove-NetFirewallRule -DisplayName "EMS dev (Expo 8081, API 5080)"`).
5. Trong app: **Địa chỉ máy chủ** `http://<IP máy tính>:5080` → **Đăng nhập nhanh (Dev-Token)**.

Giới hạn của Expo Go giống Android (không push, không OIDC). Trên iPhone, Safari mở `http://<IP>:5080/health/ready` ra "Healthy" là thông mạng.

### Xem thử app trên Chrome (khi chưa có UAT / điện thoại)

```sh
npx expo start --web --port 8081   # mở http://localhost:8081 (thu cửa sổ hoặc bật chế độ thiết bị di động trong DevTools: F12 → Ctrl+Shift+M)
```

- API Development ở `http://localhost:5080`; ô **Địa chỉ máy chủ** nhập `http://localhost:5080`. API cho phép origin `http://localhost:8081`
  qua `Cors:AllowedOrigins` (chỉ cấu hình ở `appsettings.Development.json`; production không bật CORS).
- Đăng nhập: **Đăng nhập nhanh (Dev-Token)** với tên đăng nhập thử, hoặc **Đăng nhập** (OIDC – client `ems-mobile` đã khai báo redirect
  `http://localhost:8081/auth/callback` ở Development).
- Trên web không có GPS thật cho chấm công (trình duyệt hỏi quyền vị trí) và không có thông báo đẩy; còn lại giống app.
- `public/index.html` khai báo `lang="vi"` để Chrome không tự "dịch" giao diện.

Bản phát hành: `npx eas-cli@latest build` (cần tài khoản Expo của bệnh viện và `projectId`). Chưa cấu hình trong repo.
