# Sổ tay sao lưu và khôi phục – NFR-DATA-002 (UAT-161)

Mục tiêu (sổ 06): **RPO 15 phút, RTO 4 giờ**; sao lưu **đồng bộ** CSDL và kho tệp; khôi phục thử **có đối soát tệp và dữ liệu**.
Công cụ trong repo: `deploy/backup/` (script) và `tools/RestoreCheck` (đối soát).

## 1. Vì sao "CSDL trước, tệp sau" là đủ đồng bộ

Kho tệp (ADR-0005) **ghi một lần**: tên tệp = SHA-256 của nội dung, không ghi đè, không xóa. Vì vậy:

- Sao lưu CSDL xong rồi mới chép kho tệp ⇒ mọi khóa tệp có trong bản sao CSDL chắc chắn có tệp trong bản sao kho tệp
  (tệp thừa – thuộc giao dịch sau thời điểm sao lưu – vô hại).
- Bản sao kho tệp **chỉ thêm, không xóa** ⇒ khôi phục CSDL về bất kỳ thời điểm cũ nào vẫn tìm đủ tệp.
- Đối soát chính xác: băm lại nội dung tệp phải trùng tên tệp (`tools/RestoreCheck`).

## 2. Lịch đề xuất (DBA/vận hành xác nhận trước go-live)

| Việc | Tần suất | Script |
| --- | --- | --- |
| Chuyển CSDL sang mô hình FULL (một lần) | một lần | `01-full-recovery.sql` |
| Sao lưu FULL + kiểm checksum | hằng ngày 01:00 | `backup-full.sql` |
| Sao lưu LOG + kiểm checksum | mỗi 15 phút (RPO) | `backup-log.sql` |
| Đồng bộ kho tệp (chỉ thêm) | ngay sau mỗi lần sao lưu log | `backup-files.sh` (Linux) / `backup-files.ps1` (Windows) |
| Chép bản sao lưu ra **ngoài máy chủ** (NAS/khu khác) | sau mỗi lần trên | công cụ của bệnh viện |
| Diễn tập khôi phục + đối soát | hằng quý và trước mỗi lần nâng cấp lớn | `restore-drill.ps1` |

Đã chốt 2026-11-22 (VH-01, VH-02 trong `docs/decisions/open-decisions.md`):

- **Thời gian giữ:** bản FULL và LOG 35 ngày; mỗi tháng giữ 1 bản FULL trong 12 tháng; bản sao kho tệp giữ vĩnh viễn (tệp minh chứng không được xóa – NV-03).
- **Nơi lưu ngoài máy chủ:** NAS ở tòa nhà/phòng máy khác, đồng bộ tự động sau mỗi lần sao lưu; không dùng đám mây.
- **Người khôi phục:** DBA, chỉ khi chủ nghiệp vụ đồng ý bằng văn bản (khôi phục làm mất dữ liệu nhập sau thời điểm sao lưu). Tên và số điện
  thoại người trực do CNTT và nhóm phát triển cử, ghi vào kế hoạch UAT.

Cú pháp sqlcmd (đường dẫn Windows có dấu `:` phải đặt trong ngoặc kép bên trong giá trị):

```powershell
sqlcmd -S <máy chủ> -E -b -v Db=EMS "BackupDir=`"D:\backup\db`"" -i deploy\backup\backup-log.sql
```

```bash
sqlcmd -S <máy chủ> -U <tài khoản sao lưu> -b -v Db=EMS BackupDir=/var/opt/mssql/backup -i deploy/backup/backup-log.sql
deploy/backup/backup-files.sh /data/files /backup/ems-files
```

## 3. Khôi phục (sự cố thật hoặc diễn tập)

1. Dừng `ems-api` và `ems-worker` (tránh ghi thêm vào CSDL hỏng); xác định thời điểm cần khôi phục.
2. Khôi phục sang **CSDL mới** (không ghi đè CSDL cũ khi chưa chắc):
   `.\restore-drill.ps1 -Server <máy chủ> -SourceDb EMS -BackupDir <thư mục bản sao> -TargetDb EMS_Restore -FilesBackup <bản sao kho tệp> -StopAt <thời điểm>`
   – script tự chọn bản full gần nhất trước thời điểm + chuỗi log, khôi phục tới `StopAt` (giờ theo múi giờ máy chủ SQL), chạy đối soát.
3. Đối soát phải **KHỚP** (0 tệp thiếu, 0 sai băm). Xem mốc dữ liệu mới nhất (Audit_Log) có đúng thời điểm mong muốn.
4. Trỏ `EMS_FILES_DIR` sang bản sao kho tệp (hoặc chép lại về thư mục gốc), đổi chuỗi kết nối sang CSDL đã khôi phục (hoặc đổi tên CSDL),
   bật lại ứng dụng, kiểm `/health/ready` và đăng nhập thử.
5. Ghi biên bản: thời điểm sự cố, thời điểm khôi phục tới, thời gian thực hiện, kết quả đối soát.

## 4. Diễn tập ngày 15/11/2026 (máy dev, LocalDB)

CSDL `EMS_LoadTest` (bộ dữ liệu chuẩn medium: 1.000 nhân viên, 503.577 lượt chấm công, 5.000 văn bản…).

| Bước | Kết quả |
| --- | --- |
| Sao lưu FULL (3.312 MB) + kiểm checksum | 13 giây |
| Tạo văn bản DRILL-1 kèm tệp → sao lưu LOG → đồng bộ tệp; mốc 09:25:09; tạo DRILL-2 → sao lưu LOG → đồng bộ tệp | đạt |
| Khôi phục sang `EMS_RestoreDrill` tới 09:25:09 (full + 2 log) | **74 giây** |
| Khôi phục tới đúng thời điểm | có DRILL-1, **không** có DRILL-2; đủ 1.000 nhân viên, 503.577 lượt chấm |
| Đối soát kho tệp | **KHỚP** – 0 thiếu, 0 sai băm (12 giây) |
| Tổng (khôi phục + đối soát) | 90 giây – rất xa RTO 4 giờ |

Ước lượng production: thời gian khôi phục tỷ lệ gần tuyến tính với kích thước bản full và số bản log; với CSDL 30–50 GB trên đĩa máy chủ, ước
10–20 phút + thời gian chép bản sao từ nơi lưu ngoài máy chủ. **Nghiệm thu UAT-161 phải diễn tập lại trên hạ tầng UAT/production thật.**

Lỗi tìm ra khi diễn tập (đã sửa trong script): STOPAT của SQL Server tính theo giờ địa phương máy chủ, không theo UTC; tệp `.ps1` phải lưu UTF-8 có BOM
cho Windows PowerShell 5.

## 5. Diễn tập ngày 13/12/2026 (SQL Server 2022 trong Docker, máy thử)

CSDL `EMS` của bộ Docker (dữ liệu mẫu chuẩn), SQL Server Linux trong container – gần với cách triển khai UAT/production (máy chủ Linux).

| Bước | Kết quả |
| --- | --- |
| Mô hình phục hồi | đã là FULL (`01-full-recovery.sql` không đổi gì) |
| `backup-full.sql` + `backup-log.sql` (sqlcmd trong container, `BackupDir=/var/opt/mssql/backup`), kiểm checksum | 4 giây |
| Chép kho tệp SAU CSDL (`docker cp` volume `/data/files` → máy thử) | 17 tệp |
| `restore-drill.ps1` → `EMS_RestoreDrill` (full + 1 log) | **2 giây** |
| Đối soát kho tệp (`tools/RestoreCheck`) | **KHỚP** – 14 khóa tệp, 0 thiếu, 0 sai băm |
| So số dòng nguồn ↔ bản khôi phục (Audit_Log 2.915, Employee 18, Role 30, Workflow_Definition 42, Document_Version 12) | khớp cả 5 bảng |
| Tổng (khôi phục + đối soát) | 11 giây |

Thay đổi sau diễn tập này:

- `restore-drill.ps1` nhận `-SqlUser` (mật khẩu trong biến môi trường `SQLCMDPASSWORD`, không truyền trên dòng lệnh), `-ServerBackupDir` (đường dẫn
  như MÁY SQL thấy, vd `/var/opt/mssql/backup`; `-BackupDir` là bản chép trên máy chạy script để đọc tên tệp) và `-TrustServerCertificate`;
  đường dẫn tệp dữ liệu khi khôi phục dùng "/" nếu máy SQL là Linux.
- `tools/RestoreCheck` đọc chuỗi kết nối từ biến `RESTORECHECK_CONNECTION` khi không có `--connection` (chuỗi có mật khẩu không lộ trên dòng lệnh).
- Lưu ý: `sqlcmd` bản Windows hiểu giá trị bắt đầu bằng "/" là tham số – `-v BackupDir=/var/opt/mssql/backup` báo "Invalid argument". Chạy
  `backup-*.sql` bằng sqlcmd trên chính máy Linux (cron như mục 2, hoặc `/opt/mssql-tools18/bin/sqlcmd` trong container), không chạy từ Windows.

Sau diễn tập đã xóa `EMS_RestoreDrill` và các bản sao lưu thử; chuỗi log của `EMS` được đặt lại (SIMPLE → FULL) để CSDL thử không phình log khi
không có lịch sao lưu log. Vẫn phải diễn tập lại trên hạ tầng UAT/production thật (UAT-161).
