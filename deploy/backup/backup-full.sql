-- NFR-DATA-002: sao lưu FULL hằng ngày (đề xuất 01:00), có CHECKSUM và kiểm lại ngay bản sao lưu.
--   sqlcmd -S <máy chủ> -E -b -v "Db=EMS" "BackupDir=/var/opt/mssql/backup" -i backup-full.sql
-- Thêm COMPRESSION nếu bản SQL Server hỗ trợ (Standard trở lên; Express/LocalDB không có).
SET NOCOUNT ON;
DECLARE @file nvarchar(400) = N'$(BackupDir)' + N'/' + N'$(Db)' + N'_FULL_' + FORMAT(SYSUTCDATETIME(), 'yyyyMMdd_HHmmss') + N'.bak';
BACKUP DATABASE [$(Db)] TO DISK = @file WITH CHECKSUM, INIT, STATS = 25;
RESTORE VERIFYONLY FROM DISK = @file WITH CHECKSUM;
SELECT @file AS backup_file;
