# NFR-DATA-002 / UAT-161: diễn tập khôi phục – khôi phục bản FULL gần nhất + các bản LOG sau đó (tới -StopAt nếu có) sang CSDL MỚI (-TargetDb),
# rồi đối soát với bản sao kho tệp bằng tools/RestoreCheck. Không đụng CSDL nguồn. Đo thời gian khôi phục (so với RTO 4 giờ).
#   .\restore-drill.ps1 -Server "(localdb)\MSSQLLocalDB" -SourceDb EMS -BackupDir D:\backup -TargetDb EMS_RestoreDrill -FilesBackup D:\backup\files [-StopAt "2026-11-15T10:30:00+07:00"]
param(
    [Parameter(Mandatory)][string]$Server,
    [Parameter(Mandatory)][string]$SourceDb,
    [Parameter(Mandatory)][string]$BackupDir,
    [Parameter(Mandatory)][string]$TargetDb,
    [Parameter(Mandatory)][string]$FilesBackup,
    [string]$StopAt,
    [string]$Report
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
function Sql([string]$query) {
    $out = & sqlcmd -S $Server -E -b -h -1 -W -Q "SET NOCOUNT ON; $query"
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
$dataPath = Sql "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))"
$files = & sqlcmd -S $Server -E -b -h -1 -W -s '|' -Q "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$($full.FullName)'"
$moves = foreach ($line in $files) {
    $cols = $line -split '\|'
    if ($cols.Count -lt 3) { continue }
    $ext = if ($cols[2] -eq 'L') { 'ldf' } else { 'mdf' }
    "MOVE N'$($cols[0])' TO N'$(Join-Path $dataPath "$($TargetDb)_$($cols[0]).$ext")'"
}
Sql "RESTORE DATABASE [$TargetDb] FROM DISK = N'$($full.FullName)' WITH $($moves -join ', '), NORECOVERY, CHECKSUM" | Out-Null
# STOPAT tính theo GIỜ ĐỊA PHƯƠNG của máy chủ SQL (không phải UTC) → đổi mốc theo độ lệch múi giờ của chính máy chủ.
$serverOffset = [int](Sql "SELECT DATEDIFF(MINUTE, SYSUTCDATETIME(), SYSDATETIME())")
$stopClause = if ($stop) { ", STOPAT = N'$($stop.ToOffset([TimeSpan]::FromMinutes($serverOffset)).ToString('yyyy-MM-ddTHH:mm:ss'))'" } else { '' }
foreach ($l in $logs) { Sql "RESTORE LOG [$TargetDb] FROM DISK = N'$($l.FullName)' WITH NORECOVERY, CHECKSUM$stopClause" | Out-Null }
Sql "RESTORE DATABASE [$TargetDb] WITH RECOVERY" | Out-Null
$restoreTime = $watch.Elapsed

"Khôi phục xong $TargetDb từ $($full.Name) + $(@($logs).Count) bản log$(if ($stop) { " tới $StopAt" }) sau $([int]$restoreTime.TotalSeconds) giây."
$conn = "Server=$Server;Database=$TargetDb;Trusted_Connection=True;TrustServerCertificate=True"
$rcArgs = @('run', '--project', (Join-Path $repo 'tools/RestoreCheck'), '--', '--connection', $conn, '--files', $FilesBackup)
if ($Report) { $rcArgs += @('--out', $Report) }
& dotnet @rcArgs
$check = $LASTEXITCODE
"Tổng thời gian (khôi phục + đối soát): $([int]$watch.Elapsed.TotalSeconds) giây. Đối soát: $(if ($check -eq 0) { 'KHỚP' } else { 'KHÔNG KHỚP' })."
exit $check
