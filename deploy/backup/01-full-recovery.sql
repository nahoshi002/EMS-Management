-- NFR-DATA-002 (RPO 15 phút): CSDL EMS phải ở mô hình FULL để sao lưu log 15 phút và khôi phục tới một thời điểm.
-- Chạy MỘT lần bởi DBA, rồi sao lưu full ngay (chuỗi log bắt đầu từ bản full đầu tiên).
--   sqlcmd -S <máy chủ> -E -v "Db=EMS" -i 01-full-recovery.sql
IF (SELECT recovery_model_desc FROM sys.databases WHERE name = N'$(Db)') <> N'FULL'
    ALTER DATABASE [$(Db)] SET RECOVERY FULL;
SELECT name, recovery_model_desc FROM sys.databases WHERE name = N'$(Db)';
