-- NFR-DATA-002 (RPO 15 phút): sao lưu LOG mỗi 15 phút (SQL Agent / cron). Sau mỗi lần, đồng bộ kho tệp (backup-files.sh / .ps1) –
-- kho tệp ghi một lần nên sao lưu CSDL TRƯỚC, tệp SAU bảo đảm mọi khóa tệp trong bản sao CSDL đều có tệp.
--   sqlcmd -S <máy chủ> -E -b -v "Db=EMS" "BackupDir=/var/opt/mssql/backup" -i backup-log.sql
SET NOCOUNT ON;
DECLARE @file nvarchar(400) = N'$(BackupDir)' + N'/' + N'$(Db)' + N'_LOG_' + FORMAT(SYSUTCDATETIME(), 'yyyyMMdd_HHmmss') + N'.trn';
BACKUP LOG [$(Db)] TO DISK = @file WITH CHECKSUM, INIT;
RESTORE VERIFYONLY FROM DISK = @file WITH CHECKSUM;
SELECT @file AS backup_file;
