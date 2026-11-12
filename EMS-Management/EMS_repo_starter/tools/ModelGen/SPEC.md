# ModelGen · đặc tả bộ sinh mã từ mô hình

Mục tiêu: sinh phần lặp lại của 105 thực thể từ `docs/model/`, để người và AI chỉ viết quy tắc nghiệp vụ.
Viết trong GĐ 0 dưới dạng console app .NET (`tools/ModelGen`), chạy lại được nhiều lần, kết quả ổn định (cùng đầu vào → cùng tệp).

## Đầu vào

- `docs/model/Model_Data_Excerpt.json`
  - `entities[]`: `module`, `schema`, `name`, `purpose`
  - `fields[]`: `entity`, `name`, `type`, `required`, `key` (`PK` | `FK` | `UK theo phạm vi` | `Concurrency` | rỗng), `reference`, `meaning`
- `docs/model/Quan_he_khoa_ngoai.csv`: thực thể con, trường FK, thực thể cha, trường PK cha, bắt buộc, bội số, phạm vi (`Nghiệp vụ` | `Công ty` | `Audit`)
- Tùy chọn: `docs/model/status-values.json` (danh sách giá trị trạng thái lấy từ sổ 06, do người bổ sung)

## Đầu ra (mọi tệp trong thư mục `Generated/`, có dòng đầu “auto-generated, do not edit”)

| Tệp | Thư mục |
| --- | --- |
| `partial class <Entity>` (thuộc tính, chú thích XML) | `src/Ems.Domain/<Schema>/Generated/` |
| `IEntityTypeConfiguration<Entity>` | `src/Ems.Infrastructure/Persistence/<Schema>/Generated/` |
| DTO đọc/ghi cơ bản | `src/Ems.Contracts/<Schema>/Generated/` |
| Enum trạng thái (nếu có `status-values.json`) | `src/Ems.Domain/<Schema>/Generated/` |
| Báo cáo khác biệt so với lần sinh trước | `tools/ModelGen/out/diff.md` |

Phần hành vi viết trong `partial class` cùng tên ở thư mục ngoài `Generated/`.

## Quy tắc đặt tên

1. Lớp: bỏ dấu `_` của tên thực thể (`Equipment_Certificate` → `EquipmentCertificate`).
2. Thuộc tính: nếu tên trường bắt đầu bằng `<Entity>_`, bỏ tiền tố; nếu phần còn lại bắt đầu lại bằng hậu tố của tên thực thể (vd `Version_Version_Number`) thì gộp; rồi bỏ `_` (`Valid_Until_At` → `ValidUntilAt`).
3. Trường `_ID` không có tiền tố: `Equipment_ID` → `EquipmentId`, `Previous_Certificate_ID` → `PreviousCertificateId`.
4. Bảng: `ToTable("<Entity>", "<Schema>")`; cột: `HasColumnName("<tên gốc>")`.
5. Nếu hai trường cho ra cùng tên thuộc tính, dừng và báo lỗi.

## Quy đổi kiểu

`uniqueidentifier` → `Guid`; `nvarchar(n)`/`char(n)` → `string` + `HasMaxLength(n)` (`max` không giới hạn);
`datetimeoffset(p)` → `DateTimeOffset`; `date` → `DateOnly`; `time` → `TimeOnly`; `decimal(p,s)` → `decimal` + `HasPrecision(p,s)`;
`int` → `int`; `bigint` → `long`; `bit` → `bool`; `rowversion` → `byte[]` + `IsRowVersion()`.
`required = false` → kiểu nullable.

## Khóa và ràng buộc

- `PK` → `HasKey`, giá trị sinh bởi EF Core (ADR-0003).
- `FK` phạm vi `Nghiệp vụ` → quan hệ có `OnDelete(DeleteBehavior.NoAction)`; thêm alternate key `(Company_ID, <PK>)` ở cha và FK ghép `(Company_ID, <FK>)` ở con.
- `FK` phạm vi `Công ty` → FK tới `Company`, `NoAction`.
- `FK` phạm vi `Audit` → FK tùy chọn tới `User`, `NoAction`.
- `UK theo phạm vi` → unique index `(Company_ID, <trường>)`; nếu thực thể có cả mã và số phiên bản thì gộp `(Company_ID, <mã hoặc cha>, <Version_Number>)`. Ghi chú TODO khi phạm vi chưa rõ (NV-01).
- Trường kết thúc bằng `_Source_Type/_Source_ID` hoặc `_Resource_Type/_Resource_ID`: không FK, index ghép.
- `*_Deduplication_Key`: unique index lọc `IS NOT NULL`.
- 12 thực thể không có `rowversion`: đánh dấu `[AppendOnly]` để kiểm thử kiến trúc chặn API sửa/xóa.

## Kiểm tra khi sinh

- 105 thực thể, 1.302 trường, 465 FK khớp với `docs/model/Kiem_tra_mo_hinh.json`.
- Mọi FK trỏ tới thực thể có thật; mọi thực thể trừ `Company` có `Company_ID`.
- In cảnh báo cho tên bảng trùng từ khóa T-SQL (`User`, `Case`).
