# NFR-DATA-002: bản Windows của backup-files.sh – chép tệp mới của kho tệp sang nơi sao lưu, không xóa, bỏ thư mục tạm .incoming.
# Dùng: .\backup-files.ps1 -Source D:\EMS\files -Destination \nas\backup\ems-files
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Destination)
robocopy $Source $Destination /E /XC /XN /XO /XD .incoming /R:2 /W:5 /NFL /NDL /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy lỗi (mã $LASTEXITCODE)" }
"Đã đồng bộ kho tệp: $((Get-ChildItem $Destination -Recurse -File).Count) tệp ở $Destination"
exit 0
