# Quy ước mã, dữ liệu và API

## Đặt tên

| Đối tượng | Quy ước | Ví dụ |
| --- | --- | --- |
| Schema SQL | Theo sổ 06 | `Asset`, `Security`, `Human_Resource` |
| Bảng, cột SQL | Giữ nguyên sổ 06 | `[Asset].[Equipment_Certificate]`, `Equipment_Certificate_Valid_Until_At` |
| Lớp C# | Bỏ dấu gạch dưới | `EquipmentCertificate` |
| Thuộc tính C# | Bỏ tiền tố tên thực thể, PascalCase | `ValidUntilAt`; `Equipment_ID` → `EquipmentId` |
| Tên lặp | Gộp | `Document_Version_Version_Number` → `VersionNumber` |
| JSON API | camelCase | `validUntilAt` |
| Thư mục phân hệ | Tên schema | `src/Ems.Application/Asset/` |

Quy ước rút gọn tên C# là đề xuất KT-03; nếu quyết định giữ nguyên tên sổ 06 thì chỉ đổi cấu hình ModelGen.

## Kiểu dữ liệu

| SQL Server | C# | TypeScript |
| --- | --- | --- |
| uniqueidentifier | `Guid` | `string` |
| nvarchar(n), char(n) | `string` (MaxLength n) | `string` |
| datetimeoffset | `DateTimeOffset` | `string` ISO 8601 |
| date | `DateOnly` | `string` `YYYY-MM-DD` |
| time | `TimeOnly` | `string` `HH:mm:ss` |
| decimal(p,s) | `decimal` | `string` hoặc `number` theo độ chính xác |
| int, bigint | `int`, `long` | `number` |
| bit | `bool` | `boolean` |
| rowversion | `byte[]` | `ETag` (header) |

## API

- Route `/api/{phan-he}/{tai-nguyen}`, ví dụ `/api/asset/equipment-certificates/{id}`.
- Mã trạng thái: `200` đọc/cập nhật, `201` tạo, `202` đã nhận việc nền (SQ00), `400` dữ liệu sai, `403` không có quyền, `404` không thấy trong phạm vi, `409` xung đột phiên bản hoặc trạng thái, `422` vi phạm quy tắc nghiệp vụ.
- Lỗi theo `ProblemDetails` (RFC 9457) có thêm `code` nghiệp vụ ổn định và `traceId`.
- Phân trang `?page=&pageSize=` (tối đa 200), sắp xếp `?sort=field,-field2`.
- `ETag`/`If-Match` cho mọi bản ghi có `Row_Version`.
- Không trả về trường mà người gọi không có quyền xem; ẩn ở API chứ không ở giao diện.

## Definition of Done

- [ ] Mô tả PR ghi mã FR, BR và mã sơ đồ.
- [ ] Mỗi nhánh alt/else và mỗi hình thoi của sơ đồ liên quan có ít nhất một test.
- [ ] Endpoint kiểm tra quyền và `Company_ID`; có test bị từ chối.
- [ ] Thao tác thay đổi ghi `Audit_Log`; việc nền ghi `Outbox_Event` cùng transaction.
- [ ] Xung đột `Row_Version` trả 409; giao diện giữ bản nháp.
- [ ] Migration có script `--idempotent` đã được đọc.
- [ ] `docs/modules` được sinh lại nếu mô hình đổi; ADR mới nếu có quyết định kiến trúc.
- [ ] Build, test, kiểm thử kiến trúc và quét phụ thuộc trên CI đều xanh.
