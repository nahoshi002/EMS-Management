# ADR-0010 · Bật/tắt trình duyệt, trình ký và rút gọn luồng

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-28)
- **Phạm vi:** SYS (quy trình duyệt dùng chung, mọi loại hồ sơ), DOC (luồng văn bản)

## Bối cảnh

Chủ dự án cần cấu hình để bật hoặc tắt trình duyệt, trình ký và các cấp duyệt. Khi tắt, luồng nghiệp vụ (văn bản…) được rút gọn tương ứng.

Các điểm đã chốt:
- Cấu hình **theo loại hồ sơ + số cấp**, kèm **một công tắc chung**.
- Tắt duyệt thì bấm Trình là **duyệt ngay, có ghi nhật ký**.
- Văn bản **rút gọn theo công tắc**.

## Quyết định

| Phần | Cách làm |
| --- | --- |
| Chế độ theo loại hồ sơ | Bảng mở rộng `Platform.Workflow_Policy` (Resource_Type duy nhất, Mode `Workflow`/`Off`, Max_Levels 1–3 hoặc trống). Migration `WorkflowPolicy`, script `deploy/sql/06_Platform.sql`. Sửa ở **Quy trình duyệt → Chế độ duyệt theo loại hồ sơ** (quyền `SYS.WorkflowDefinition.Manage`). |
| Công tắc chung | Cấu hình `Workflow:GlobalMode` = `On`/`Off` (Cấu hình hệ thống → Trình duyệt & trình ký). `Off` thắng mọi chế độ theo loại. |
| Tắt duyệt | Bấm Trình vẫn chạy kiểm tra nghiệp vụ của phân hệ (ảnh chụp hồ sơ: nháp, có tệp, quota phép, giữ ngân sách…). Sau đó quy trình chuyển Submitted → In_Review → **Approved** ngay, không giao bước nào. Ghi Audit_Log `Auto_Approve` (lý do, loại hồ sơ, người bấm). Kết quả đi Outbox như duyệt thường, nên trạng thái hồ sơ đổi sau vài giây. **Riêng văn bản** chuyển Đã duyệt ngay trong cùng thao tác. Vẫn cần một quy trình đang hoạt động cho loại hồ sơ, vì Workflow_Instance bắt buộc có phiên bản. |
| Tối đa N cấp | Chỉ lấy N nhóm bước đầu (theo `order`) của quy trình, cả lúc trình lẫn lúc tính lại người duyệt. |
| Không hồi tố | Chế độ chỉ đọc lúc trình. Hồ sơ đang duyệt giữ quy trình cũ (FR-SYS-002). |
| Trình ký văn bản | Cấu hình `Document:SigningMode`: **Optional** (mặc định, như cũ); **Required** (phát hành từ Đã duyệt khi chưa ký → 409 `DOC_SIGNATURE_REQUIRED`); **Off** (Ghi nhận đã ký / Ký số → 409 `DOC_SIGNING_DISABLED`, giao diện ẩn nút). |
| Phát hành một bước | Tắt duyệt văn bản và ký không bắt buộc: `POST /Document/{id}/Publish_Direct` (quyền Trình + Phát hành, If-Match). Lệnh này kiểm số văn bản đi trước, ghi quy trình tự duyệt, rồi chuyển Nháp → Đã duyệt → Đã phát hành. Giao diện hiện một nút **Phát hành** khi tắt cả duyệt lẫn ký. |
| Giao diện | `GET /Workflow_Policy/Effective` cho người đã đăng nhập, để đổi nút **Trình duyệt → Xác nhận** (mọi loại hồ sơ) và ẩn bước ký. |

## Hệ quả

- Trạng thái và quy tắc phiên bản văn bản không đổi; chỉ bỏ bớt bước theo cấu hình. 11 ca kiểm thử trong kế hoạch có test (`WorkflowPolicyTests`).
- Tắt duyệt **không tắt kiểm tra nghiệp vụ** và không xóa dấu vết: vẫn có quy trình Approved và nhật ký `Auto_Approve`.
- Mọi màn có nút trình dùng chung `SubmitButton` / `useSubmitLabel` (web/src/shared/SubmitButton.tsx): loại hồ sơ tắt duyệt thì nhãn là **Xác nhận** (bổ sung 2026-11-28).

## Bổ sung 2026-12-10 (TN-12): chế độ duyệt theo loại văn bản

- Mỗi loại văn bản có **Duyệt**: Theo cấu hình chung / Luôn duyệt / Không duyệt. `IWorkflowModuleApi.SubmitAsync(type, id, approvalOverride)` nhận giá trị ghi đè của hồ sơ; công tắc tắt duyệt toàn hệ thống vẫn thắng.
- Văn bản tạo từ nơi đính kèm được hệ thống tự trình; không cần duyệt → Đã duyệt rồi phát hành ngay (nhật ký `Auto_Approve` + `Auto_Publish`), trình ký bắt buộc → dừng ở Đã duyệt; cần duyệt → bộ áp kết quả quy trình tự phát hành sau khi duyệt.
- Số văn bản loại **Tự động theo mẫu** cấp lúc phát hành dưới khóa `sp_getapplock` theo sổ (công ty × đơn vị ban hành × năm, chung mọi loại và hướng; đơn vị ban hành trống = bệnh viện), cùng transaction với việc phát hành. Chỉ mục duy nhất `(Company_ID, Issuer_Department_ID, Book_Year, Sequence)` là lưới an toàn. Ký hiệu cơ quan của bệnh viện dùng lại cấu hình `Reports:OrganizationAbbreviation`.
