---
applyTo: "src/Ems.Infrastructure/**,**/Migrations/**,**/*.sql"
description: "Quy ước SQL Server, cấu hình EF Core và migration của EMS"
---

# Quy ước CSDL

- Tên schema, bảng, cột giữ nguyên sổ dữ liệu 06 (Pascal_Snake_Case). Không đổi tên cột để “cho đẹp”.
- Bảng trùng từ khóa T-SQL luôn viết đủ: `[Security].[User]`, `[Service].[Case]`.
- Khóa chính `uniqueidentifier`, giá trị sinh tuần tự (mặc định EF Core cho SQL Server hoặc `NEWSEQUENTIALID()`).
- FK: `ON DELETE NO ACTION` cho mọi quan hệ. Không cascade.
- Cùng công ty: với FK nghiệp vụ, bảng cha có `UNIQUE (Company_ID, <Khóa>)`, bảng con dùng FK ghép `(Company_ID, <Khóa_FK>)`.
- `UK theo phạm vi`: unique index bắt đầu bằng `Company_ID`; phạm vi đầy đủ lấy từ sổ 06.
- Ràng buộc “chỉ một bản ghi đang hoạt động” dùng filtered unique index, ví dụ:
  `CREATE UNIQUE INDEX UX_User_Employee_Active ON [Security].[User](Employee_ID) WHERE Employee_ID IS NOT NULL AND User_Status = N'Active';`
  (giá trị trạng thái thật lấy từ sổ 06).
- Liên kết đa loại `*_Type + *_ID`: index ghép (Type, ID), không FK.
- `Outbox_Event_Deduplication_Key`: unique index có lọc `IS NOT NULL`.
- Migration: một migration cho một thay đổi có nghĩa; tên mô tả (`AddRiskIncidentLink`). Luôn sinh script `dotnet ef migrations script --idempotent` để duyệt trước khi áp lên UAT/production.
- Không viết migration xóa cột hay bảng có dữ liệu khi chưa có bước sao lưu và chuyển dữ liệu.
- Truy vấn báo cáo nặng đặt trong view hoặc stored procedure có test, không viết SQL nối chuỗi.
