# Tạo deploy/.env cho máy thử (docker-compose.dev.yml + docker-compose.app.yml) với mật khẩu/khóa NGẪU NHIÊN – chạy trên máy sẽ chạy Docker.
# Tệp .env bị .gitignore chặn (không lên GitHub) nên mỗi máy tự tạo. KHÔNG dùng cho UAT/production (xem deploy/prod/*.env.example).
#   powershell -ExecutionPolicy Bypass -File deploy/new-env.ps1                       # thử trên chính máy này (localhost)
#   powershell -ExecutionPolicy Bypass -File deploy/new-env.ps1 -TestHost 192.168.1.20  # cho máy khác trong LAN cùng thử
#   thêm -Force để tạo lại (mật khẩu SQL mới KHÔNG áp cho CSDL đã tạo – khi đó xóa dữ liệu thử: docker compose … down -v)
param(
    [string]$TestHost = 'localhost',
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '.env'
if ((Test-Path $path) -and -not $Force) { throw "Đã có $path. Thêm -Force để tạo lại." }

$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
function New-Bytes([int]$n) { $b = New-Object byte[] $n; $rng.GetBytes($b); $b }
# Mật khẩu: chữ + số ngẫu nhiên, thêm đủ nhóm ký tự theo chính sách SQL Server và KT-01. Không dùng ; = ' " $ # (chuỗi kết nối, compose).
function New-Password([int]$length) {
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $body = -join ((New-Bytes $length) | ForEach-Object { $chars[$_ % $chars.Length] })
    "$body" + 'Aa7!'
}
$base64 = { param($n) [Convert]::ToBase64String((New-Bytes $n)) }

$text = @"
# Tạo bởi deploy/new-env.ps1 lúc $(Get-Date -Format 'yyyy-MM-dd HH:mm') – CHỈ cho máy thử, không commit, không dùng cho UAT/production.
# Giải thích từng biến: deploy/.env.example. Chạy hệ thống:
#   docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d --build

MSSQL_SA_PASSWORD=$(New-Password 20)
EMS_JWT_SIGNING_KEY=$(& $base64 48)
EMS_IMAGE_TAG=local

EMS_TEST_HOST=$TestHost
# Đăng nhập "Đăng nhập bằng tài khoản EMS": admin + mật khẩu này (buộc đổi ở lần đầu). Đăng nhập nhanh Dev-Token vẫn dùng được.
EMS_ADMIN_INITIAL_PASSWORD=$(New-Password 12)
EMS_SETTINGS_MASTER_KEY=$(& $base64 32)

EMS_API_PORT=5080
EMS_WEB_HTTP_PORT=8080
EMS_WEB_HTTPS_PORT=8443
"@
# UTF-8 không BOM, xuống dòng LF – docker compose đọc chuẩn trên mọi hệ điều hành.
[System.IO.File]::WriteAllText($path, ($text -replace "`r`n", "`n"), (New-Object System.Text.UTF8Encoding $false))
"Đã tạo $path (EMS_TEST_HOST=$TestHost). Mật khẩu admin ban đầu nằm ở dòng EMS_ADMIN_INITIAL_PASSWORD."

# Tham số nghiệp vụ/tích hợp đầy đủ (tùy chọn): bản sao mẫu production – compose máy thử tự ghi đè phần không hợp máy thử. Không ghi đè bản đã có.
$appEnv = Join-Path $PSScriptRoot 'ems.env'
if (-not (Test-Path $appEnv)) {
    Copy-Item (Join-Path $PSScriptRoot 'prod/ems.env.example') $appEnv
    "Đã tạo $appEnv từ mẫu deploy/prod/ems.env.example (điền dần các tham số khi có dữ liệu)."
}
