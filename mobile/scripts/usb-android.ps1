# Chạy app EMS trên điện thoại Android cắm dây USB (khi chưa có máy chủ UAT).
# Điện thoại gọi "localhost" của chính nó → adb reverse chuyển về máy tính: 8081 (Metro / Expo) và 5080 (API Development).
#
# Chuẩn bị (một lần):
#   1. Cài Android Platform Tools (adb) từ trang chính thức của Google, thêm thư mục platform-tools vào PATH (hoặc truyền -Adb <đường dẫn adb.exe>).
#   2. Điện thoại: Cài đặt → Thông tin điện thoại → bấm "Số hiệu bản tạo" 7 lần → Tùy chọn nhà phát triển → bật "Gỡ lỗi USB".
#   3. Cài "Expo Go" từ CH Play (đúng bản hỗ trợ Expo SDK 58).
#   4. Cắm dây, trên điện thoại chọn "Cho phép gỡ lỗi USB" với máy tính này.
# Chạy (API Development phải đang chạy ở http://localhost:5080):
#   powershell -ExecutionPolicy Bypass -File mobile\scripts\usb-android.ps1
# Trong app: Địa chỉ máy chủ = http://localhost:5080 → "Đăng nhập nhanh (Dev-Token)".
param([string]$Adb = 'adb', [switch]$NoStart)

$ErrorActionPreference = 'Stop'
if (-not (Get-Command $Adb -ErrorAction SilentlyContinue)) {
  Write-Host 'Không tìm thấy adb. Cài Android Platform Tools rồi thêm vào PATH, hoặc chạy lại với -Adb <đường dẫn adb.exe>.' -ForegroundColor Red
  exit 1
}
$devices = & $Adb devices | Select-String -Pattern "`tdevice$"
if (-not $devices) {
  Write-Host 'Chưa thấy điện thoại. Kiểm tra dây cắm, bật "Gỡ lỗi USB" và bấm "Cho phép" trên điện thoại (xem: adb devices).' -ForegroundColor Red
  exit 1
}
Write-Host "Điện thoại: $($devices -join ', ')"
& $Adb reverse tcp:8081 tcp:8081 | Out-Null
& $Adb reverse tcp:5080 tcp:5080 | Out-Null
Write-Host 'Đã nối cổng 8081 (Expo) và 5080 (API) từ điện thoại về máy tính.' -ForegroundColor Green
try { Invoke-WebRequest -UseBasicParsing http://localhost:5080/health/ready -TimeoutSec 3 | Out-Null; Write-Host 'API Development: sẵn sàng.' }
catch { Write-Host 'Cảnh báo: API ở http://localhost:5080 chưa chạy – app sẽ không đăng nhập được.' -ForegroundColor Yellow }

if (-not $NoStart) {
  # --localhost: Expo Go trên điện thoại mở exp://localhost:8081 qua đường adb reverse; --android: tự mở Expo Go qua adb.
  Set-Location (Join-Path $PSScriptRoot '..')
  npx expo start --localhost --android
}
