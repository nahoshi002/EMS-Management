---
description: "Rà soát thay đổi hiện tại theo quy tắc bắt buộc của EMS"
---

Rà soát thay đổi đang mở (diff hiện tại hoặc các tệp được chọn) theo `AGENTS.md` mục 6 và Definition of Done trong `docs/architecture/conventions.md`.

Trả kết quả dạng bảng: mức (Chặn / Nên sửa / Gợi ý) · tệp:dòng · vấn đề · quy tắc bị vi phạm (số mục trong AGENTS.md hoặc mã BR).

Kiểm tra tối thiểu:

- Quyền và `Company_ID` được kiểm tra ở use case/API, có test bị từ chối.
- Ghi nghiệp vụ, `Audit_Log`, `Outbox_Event` cùng transaction; không gọi ra ngoài trong transaction.
- `Row_Version`/`If-Match` cho thao tác sửa; 409 khi xung đột.
- Không xóa cứng, không cascade, không sửa bảng chỉ thêm.
- Dùng `TimeProvider`, không `DateTime.Now`.
- Mỗi nhánh của sơ đồ liên quan có test; tên test có mã sơ đồ/BR.
- Không có quy tắc nghiệp vụ nào thiếu căn cứ FR/BR/sơ đồ.
- Không có secret, không có thư viện mới chưa giải thích.

Không tự sửa mã trong lượt rà soát này.
