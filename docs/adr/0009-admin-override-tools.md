# ADR-0009 · Công cụ quản trị vượt quyền 3 mức

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-28)
- **Phạm vi:** mọi phân hệ (dữ liệu nghiệp vụ), SYS (quy trình duyệt), IAM (tài khoản)

## Bối cảnh

Chủ dự án cần công cụ để quản trị hệ thống sửa dữ liệu vượt quyền, phân theo mức. Tài liệu nguồn 01–06 không có yêu cầu này. Chủ dự án đã chốt:

- **3 mức:** Tra cứu → Gỡ kẹt quy trình → Sửa dữ liệu. Mức trên bao gồm mức dưới.
- **Kiểm soát:** bắt buộc nhập **lý do** và ghi **nhật ký**. Thay đổi áp dụng ngay, không cần quản trị thứ hai duyệt.
- **Phạm vi dữ liệu:** thông tin hồ sơ, trạng thái hồ sơ, lương/tài chính/kho, tài khoản và phân quyền.
- **Không xóa cứng, không sửa nhật ký kiểm toán.**

## Quyết định

| Mức | Quyền (nhạy cảm, chỉ có tác dụng toàn công ty, không gán sẵn) | Cho phép |
| --- | --- | --- |
| 1 Tra cứu | `SYS.Override.Read` | Xem mọi bảng của công ty, chỉ đọc. Mỗi lần mở bản ghi ghi `Admin_Override.Read` kèm lý do. |
| 2 Gỡ kẹt | `SYS.Override.Workflow` | Danh sách hồ sơ kẹt (thiếu người duyệt / người được giao bị khóa / chờ quá N ngày). Giao lại bước, hủy quy trình, tính lại người duyệt. Ghi `Admin_Override.Workflow`. |
| 3 Sửa | `SYS.Override.Edit` | Sửa trường và trạng thái của mọi bản ghi; mở khóa tài khoản; cấp vai trò khẩn cấp có thời hạn. Ghi `Admin_Override.Edit` với lý do và giá trị trước/sau. |

**Cài đặt chung, không viết tay cho từng phân hệ**
- `DbContextCorrectionSource<TContext>` đọc metadata EF Core: bảng, cột, kiểu, độ dài, bắt buộc, enum. Mỗi module chỉ cần một dòng `AddDataCorrection<TContext>()`.
- Sửa qua change tracker, nên vẫn giữ các cơ chế sẵn có:
  - Audit_Log trước/sau tự ghi;
  - Row_Version chặn ghi đè, trả lỗi 412 khi phiên bản cũ;
  - bảng chỉ thêm bị chặn.
- Dòng nhật ký `Admin_Override.*` nằm trong cùng transaction với thay đổi (SQ00).
- Nhãn tiếng Việt lấy từ sổ 06: ModelGen sinh `ModelCatalog.g.cs`, gồm mục đích bảng, ý nghĩa trường, khóa ngoại, trường nhạy cảm và trường nội bộ.
- Giá trị gửi dạng chuỗi bất biến văn hóa: ngày `yyyy-MM-dd`, thời điểm ISO 8601, số dấu chấm, enum theo tên. Nguồn đổi sang đúng kiểu và kiểm độ dài, bắt buộc, giá trị enum hợp lệ.
- Khóa ngoại phải trỏ tới bản ghi có thật trong công ty, kể cả bảng của phân hệ khác.

**Giới hạn** (khai báo một chỗ trong `CorrectionPolicy`, có test)
- **Bảng ẩn hẳn:** Audit_Log, Outbox_Event, User_Credential (mật khẩu băm).
- **Cột ẩn:** trường nội bộ của sổ mở rộng, và mọi cột tên chứa Password / Token / Secret / Storage_Key / File_Key / Protected.
- **Chỉ xem:**
  - bảng chỉ thêm (AGENTS quy tắc 10);
  - bảng không có Row_Version;
  - System_Setting (sửa ở màn Cấu hình hệ thống, có mã hóa).
- **Vẫn cần quyền riêng của phân hệ** (AC12, BR-IAM-02):
  - schema Payroll → `PAY.PayrollLine.Read`;
  - schema Service (khiếu nại) → `CASE.Case.ReadRestricted`;
  - bảng sự cố RSK → `RSK.Incident.ReadRestricted`;
  - Employee_Decision → `HR.EmployeeDecision.ReadRestricted`;
  - Project_Labor_Rate → `PRJ.LaborRate.Manage`;
  - số định danh nhân viên → `HR.Employee.Identity` (thiếu quyền thì che, không sửa).
- **Tự bảo vệ:** không sửa tài khoản, vai trò, ủy quyền của chính mình, hay quyền của vai trò mình đang giữ. Không tự cấp vai trò khẩn.
- **Gỡ kẹt:** người trình vẫn không được nhận bước cuối (FR-SYS-004). Chỉ giao lại cho tài khoản đang hoạt động.
- **Không có endpoint xóa.**

**API và giao diện**
- API: `/api/v1/Admin_Override/*`.
- Giao diện: **Quản trị hệ thống → Công cụ quản trị**, gồm 4 thẻ: Tra cứu dữ liệu, Hồ sơ kẹt, Tài khoản, Nhật ký vượt quyền.

## Hệ quả

- Sửa ở mức 3 **không chạy quy tắc nghiệp vụ**: số dư kho, tổng tiền, lịch sử liên quan không tự tính lại. Giao diện cảnh báo, và đổi trạng thái phải xác nhận thêm.
- Không có bước duyệt thứ hai (theo lựa chọn của chủ dự án). Kiểm soát dựa vào lý do bắt buộc và Nhật ký vượt quyền. Nên định kỳ xem lại nhật ký.
- ADMIN không có sẵn các quyền này. Một quản trị khác phải cấp, vì quy tắc cũ không cho tự gán quyền.
- Bảng mới thêm vào DbContext tự xuất hiện trong công cụ. Cột nhạy cảm mới phải được khai báo vào `sensitiveFields` / `internalFields` của ModelGen, hoặc đặt tên theo mẫu ẩn.
