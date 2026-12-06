# ADR-0016 · Tài khoản nhận lương, tệp chi lương và lệnh chi qua API ngân hàng

- **Trạng thái:** Đã chốt (chủ dự án, 2026-12-06)
- **Phạm vi:** HR (tài khoản nhận lương), PAY (mẫu tệp, tệp chi lương, lệnh chi), BuildingBlocks (khung kết nối ngân hàng), Worker, web, app
- **Liên quan:** NV-05 (kết nối ngân hàng), quy tắc 6, 8 của AGENTS.md, ADR-0004 (Outbox)

## Bối cảnh

Trước bước này EMS chỉ xuất danh sách chi CSV chung và ghi kết quả chi bằng tay. Chủ dự án yêu cầu:

- tài khoản nhận lương của nhân viên;
- tệp chi lương cho Agribank, VietinBank, BIDV, Vietcombank;
- tích hợp theo API của từng ngân hàng "hoặc qua luồng API uy tín".

Bệnh viện **chưa có** hợp đồng, tài liệu và môi trường thử API với ngân hàng nào; API doanh nghiệp của các ngân hàng không công khai.

## Quyết định (chủ dự án chọn ngày 2026-12-06)

| Chủ đề | Đã chốt |
| --- | --- |
| Mức tích hợp | Tra tên chủ tài khoản + **đẩy lệnh chi ở trạng thái chờ**; người có thẩm quyền duyệt OTP/token trên cổng ngân hàng; EMS đối soát kết quả. **Không** chi tự động khi duyệt trong EMS |
| Đường kết nối | Cả hai: API trực tiếp của ngân hàng hoặc qua nhà cung cấp trung gian – chọn theo từng ngân hàng |
| Hai người | Người gửi lệnh chi phải khác người lập lô chi |
| Phương án dự phòng | Giữ tệp chi lương theo mẫu, tải lên cổng ngân hàng như thường lệ |

**1. Tài khoản nhận lương (HR)**

- Bảng `Employee_Bank_Account`. Nhân viên khai qua đề nghị sửa thông tin (FR-HR-008), luôn cần chứng từ có tên chủ tài khoản.
- Tra tên qua ngân hàng (nếu đã kết nối) **trước** khi ghi CSDL; khác tên chỉ cảnh báo.
- Duyệt → tài khoản mới `Active`, tài khoản cũ `Inactive` (không xóa).
- Quyền `HR.Employee.BankAccount` (nhạy cảm) mới thấy đủ số; người khác thấy 4 số cuối.

**2. Khung kết nối (`IBankGateway` / `IBankConnector`)**

- Cấu hình trên màn hình: `Banking:<VBA|CTG|BIDV|VCB>:Mode` = `Off` / `Direct` / `Aggregator` / `Simulator`, kèm `Provider`, `BaseUrl`, `ClientId`, `ClientSecret` (mã hóa), `DebitAccount`, `TimeoutSeconds`.
- Bộ kết nối thật là một lớp cài `IBankConnector` (`Direct` + mã ngân hàng, hoặc `Aggregator` + tên nhà cung cấp). Chưa có lớp nào – chờ tài liệu.
- `Simulator` (giả lập, không chuyển tiền) bị chặn khi máy chủ chạy Production.
- Lỗi mạng khi gửi lệnh → `Unknown`; khi hỏi trạng thái/tra tên → `Unavailable`.

**3. Tệp chi lương (PAY)**

- `Bank_File_Template`: cột (tiêu đề + trường), nội dung chuyển khoản, định dạng xlsx/csv, số dòng tối đa (vượt thì tách tệp).
- Mẫu khởi tạo theo cột phổ biến – **không phải mẫu chính thức**, phải đối chiếu cổng ngân hàng trước khi dùng.
- `Payment_Batch_File` lưu khóa tệp, SHA-256, số dòng, tổng tiền. Người thiếu tài khoản/khác ngân hàng liệt kê riêng: tổng lô = tổng tệp + tổng không đưa vào.

**4. Lệnh chi qua API (PAY)**

- `Bank_Transfer_Order` + `Bank_Transfer_Line`. Lập lệnh ghi lệnh + `Audit_Log` + `Outbox_Event` trong một transaction (quy tắc 8).
- Worker nhận sự kiện, đánh dấu "Đang gửi" (Row_Version chặn gửi trùng), gọi ngân hàng **ngoài transaction** với mã tham chiếu chống nhận trùng.
- Trạng thái: `Prepared` → `Sending` → `Pending_Bank_Approval` → `Completed` / `Rejected`; mất phản hồi → `Unknown` (chờ đối soát, **không tự gửi lại**); ngân hàng báo không có lệnh → `Not_Received` (mới được gửi lệnh mới).
- Tác vụ định kỳ 5 phút chỉ **hỏi** trạng thái. Ngân hàng báo hoàn tất nhưng thiếu kết quả dòng → giữ nguyên, không đoán.
- Người đã được chi ở lệnh hoàn tất của cùng kỳ không vào lệnh sau (chống chi trùng).
- "Ghi kết quả theo ngân hàng" đối soát lô: người chưa nhận = dòng lỗi + người không có trong lệnh. Kỳ lương và lô chi không bị sửa (quy tắc 6).
- Quyền: `PAY.BankFile.Manage`, `PAY.BankFile.Export`, `PAY.BankTransfer.Send` (chỉ phạm vi toàn công ty).

## Hệ quả

- Không thêm thư viện mới.
- Khi bệnh viện ký hợp đồng API với một ngân hàng: lấy tài liệu + sandbox + khóa, viết một lớp `IBankConnector`, nhập cấu hình trên màn hình, thử với sandbox trước khi bật trên Production.
- Rủi ro: mẫu tệp khởi tạo có thể sai cột so với ngân hàng; dữ liệu lương/tài khoản qua nhà cung cấp trung gian cần hợp đồng xử lý dữ liệu (Nghị định 13/2023).
- Ca kiểm thử: B1–B10, G1–G12 (`BankAccountTests`, `BankPaymentTests`, `BankGatewayTests`, `BankPaymentApiTests`).
