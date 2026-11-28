# XÓA TRẮNG DB dev (chốt 2026-11-28) rồi để API Development tự tạo lại bảng + bootstrap; sau đó chạy seed-dev.ps1.
# CHỈ cho LocalDB EMS_NAH_Management – từ chối mọi máy chủ/CSDL khác. Không sao lưu (theo yêu cầu chủ dự án). Không dùng cho UAT/production.
param([switch]$Yes)

$server = '(localdb)\MSSQLLocalDB'
$database = 'EMS_NAH_Management'
if (-not $Yes) { throw "Lệnh này XÓA TRẮNG $database trên $server, không hoàn tác được. Chạy lại với -Yes nếu chắc chắn." }

Get-Process Ems.Api, Ems.Worker -ErrorAction SilentlyContinue | Stop-Process -Force
$sql = "IF DB_ID(N'$database') IS NOT NULL BEGIN ALTER DATABASE [$database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$database]; END"
sqlcmd -S $server -d master -b -Q $sql
if ($LASTEXITCODE -ne 0) { throw 'Không xóa được CSDL.' }
"Đã xóa $database. Bước tiếp: chạy Ems.Api + Ems.Worker (Development) để tạo lại bảng, rồi: powershell -File tools/dev-seed/seed-dev.ps1"
