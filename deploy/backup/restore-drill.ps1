# NFR-DATA-002 / UAT-161: diễn tập khôi phục – khôi phục bản FULL gần nhất + các bản LOG sau đó (tới -StopAt nếu có) sang CSDL MỚI (-TargetDb),
# rồi đối soát với bản sao kho tệp bằng tools/RestoreCheck. Không đụng CSDL nguồn. Đo thời gian khôi phục (so với RTO 4 giờ).
#   .\restore-drill.ps1 -Server "(localdb)\MSSQLLocalDB" -SourceDb EMS -BackupDir D:\backup -TargetDb EMS_RestoreDrill -FilesBackup D:\backup\files [-StopAt "2026-11-15T10:30:00+07:00"]
# SQL Server trong Docker/Linux (2026-12-13): đăng nhập SQL (-SqlUser, mật khẩu trong biến môi trường SQLCMDPASSWORD – không truyền trên dòng lệnh)
# và đường dẫn bản sao lưu như MÁY SQL thấy (-ServerBackupDir, vd /var/opt/mssql/backup); -BackupDir là bản chép trên máy chạy script để đọc tên tệp.
#   $env:SQLCMDPASSWORD = '<mật khẩu>'; .\restore-drill.ps1 -Server "localhost,1433" -SqlUser sa -TrustServerCertificate -SourceDb EMS `
#     -BackupDir D:\drill\db -ServerBackupDir /var/opt/mssql/backup -TargetDb EMS_RestoreDrill -FilesBackup D:\drill\files
param(
    [Parameter(Mandatory)][string]$Server,
    [Parameter(Mandatory)][string]$SourceDb,
    [Parameter(Mandatory)][string]$BackupDir,
    [Parameter(Mandatory)][string]$TargetDb,
    [Parameter(Mandatory)][string]$FilesBackup,
    [string]$StopAt,
    [string]$Report,
    [string]$SqlUser,
    [string]$ServerBackupDir,
    [switch]$TrustServerCertificate
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$auth = @(if ($SqlUser) { '-U', $SqlUser } else { '-E' }) + @(if ($TrustServerCertificate) { '-C' })
if ($SqlUser -and -not $env:SQLCMDPASSWORD) { throw 'Đặt mật khẩu của -SqlUser trong biến môi trường SQLCMDPASSWORD.' }
# Đường dẫn như máy SQL thấy: Linux dùng "/", Windows dùng "\".
function ServerPath([string]$dir, [string]$name) { $sep = if ($dir.Contains('/')) { '/' } else { '\' }; $dir.TrimEnd('/', '\') + $sep + $name }
function Sql([string]$query) {
    $out = & sqlcmd -S $Server @auth -b -h -1 -W -Q "SET NOCOUNT ON; $query"
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd lỗi: $out" }
    $out
}
if ((Sql "SELECT COUNT(*) FROM sys.databases WHERE name = N'$TargetDb'") -ne '0') { throw "CSDL đích $TargetDb đã tồn tại – chọn tên khác hoặc xóa trước (không ghi đè)." }

$stop = if ($StopAt) { [DateTimeOffset]::Parse($StopAt) } else { $null }
$stamp = { param($f) [DateTimeOffset]::ParseExact(($f.BaseName -split '_')[-2] + ($f.BaseName -split '_')[-1], 'yyyyMMddHHmmss', $null, 'AssumeUniversal') }
$fulls = Get-ChildItem $BackupDir -Filter "$($SourceDb)_FULL_*.bak" | Sort-Object Name
if ($stop) { $fulls = $fulls | Where-Object { (& $stamp $_) -le $stop } }
$full = $fulls | Select-Object -Last 1
if (-not $full) { throw "Không có bản FULL phù hợp trong $BackupDir" }
$logs = Get-ChildItem $BackupDir -Filter "$($SourceDb)_LOG_*.trn" | Sort-Object Name | Where-Object { (& $stamp $_) -gt (& $stamp $full) }
if ($stop) {
    # Lấy các bản log tới bản đầu tiên chứa thời điểm dừng.
    $keep = @(); foreach ($l in $logs) { $keep += $l; if ((& $stamp $l) -ge $stop) { break } }; $logs = $keep
}

$watch = [Diagnostics.Stopwatch]::StartNew()
$serverDir = if ($ServerBackupDir) { $ServerBackupDir } else { $BackupDir }
$fullOnServer = ServerPath $serverDir $full.Name
$dataPath = Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))"
$files = & sqlcmd -S $Server @auth -b -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$fullOnServer'"
$moves = foreach ($line in $files) {
    $cols = $line -split '\|'
    if ($cols.Count -lt 3) { continue }
    $ext = if ($cols[2] -eq 'L') { 'ldf' } else { 'mdf' }
    "MOVE N'$($cols[0])' TO N'$(ServerPath $dataPath "$($TargetDb)_$($cols[0]).$ext")'"
}
Sql "RESTORE DATABASE [$TargetDb] FROM DISK = N'$fullOnServer' WITH $($moves -join ', '), NORECOVERY, CHECKSUM" | Out-Null
# STOPAT tính theo GIỜ ĐỊA PHƯƠNG của máy chủ SQL (không phải UTC) → đổi mốc theo độ lệch múi giờ của chính máy chủ.
$serverOffset = [int](Sql "SELECT DATEDIFF(MINUTE, SYSUTCDATETIME(), SYSDATETIME())")
$stopClause = if ($stop) { ", STOPAT = N'$($stop.ToOffset([TimeSpan]::FromMinutes($serverOffset)).ToString('yyyy-MM-ddTHH:mm:ss'))'" } else { '' }
foreach ($l in $logs) { Sql "RESTORE LOG [$TargetDb] FROM DISK = N'$(ServerPath $serverDir $l.Name)' WITH NORECOVERY, CHECKSUM$stopClause" | Out-Null }
Sql "RESTORE DATABASE [$TargetDb] WITH RECOVERY" | Out-Null
$restoreTime = $watch.Elapsed

"Khôi phục xong $TargetDb từ $($full.Name) + $(@($logs).Count) bản log$(if ($stop) { " tới $StopAt" }) sau $([int]$restoreTime.TotalSeconds) giây."
# Chuỗi kết nối qua biến môi trường (có mật khẩu khi đăng nhập SQL) – không lộ trên dòng lệnh.
$env:RESTORECHECK_CONNECTION = if ($SqlUser) { "Server=$Server;Database=$TargetDb;User Id=$SqlUser;Password=$env:SQLCMDPASSWORD;TrustServerCertificate=True" } else { "Server=$Server;Database=$TargetDb;Trusted_Connection=True;TrustServerCertificate=True" }
$rcArgs = @('run', '--project', (Join-Path $repo 'tools/RestoreCheck'), '--', '--files', $FilesBackup)
if ($Report) { $rcArgs += @('--out', $Report) }
& dotnet @rcArgs
$check = $LASTEXITCODE
Remove-Item Env:RESTORECHECK_CONNECTION -ErrorAction SilentlyContinue
"Tổng thời gian (khôi phục + đối soát): $([int]$watch.Elapsed.TotalSeconds) giây. Đối soát: $(if ($check -eq 0) { 'KHỚP' } else { 'KHÔNG KHỚP' })."
exit $check
