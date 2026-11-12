---
description: "Thêm hoặc cập nhật thực thể EMS từ docs/model, đúng quy ước ModelGen"
---

Thực thể: **${input:entity:Tên thực thể đúng sổ 06, ví dụ Equipment_Certificate}**

1. Tìm thực thể trong `docs/model/Model_Data_Excerpt.json` (mảng `entities` và `fields`) và các FK của nó trong `docs/model/Quan_he_khoa_ngoai.csv`.
2. Nếu ModelGen đã có, chạy ModelGen thay vì viết tay. Nếu chưa, viết theo `tools/ModelGen/SPEC.md`:
   - entity trong `src/Ems.Domain/<Schema>/`, cấu hình EF trong `src/Ems.Infrastructure/Persistence/<Schema>/`;
   - tên bảng/cột giữ nguyên, thuộc tính C# rút gọn, chú thích XML ghi tên cột gốc và ý nghĩa;
   - FK nghiệp vụ kèm ràng buộc cùng `Company_ID`; FK dấu vết (Created_By/Updated_By) cho phép null;
   - trường `*_Type/_ID` đa loại: không FK, có index ghép.
3. Liệt kê trường trạng thái và hỏi danh sách giá trị nếu sổ 06 chưa có trong `docs/source/`.
4. Tạo migration, sinh script `--idempotent`, đưa nội dung script vào mô tả PR.
5. Thêm integration test: chèn bản ghi hợp lệ, vi phạm unique theo phạm vi, tham chiếu khác công ty bị chặn.
