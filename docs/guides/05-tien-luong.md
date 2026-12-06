# 05. Tiền lương (PAY)

> **Dành cho:** Bộ phận tiền lương, kế toán chi trả, người duyệt bảng lương; mọi nhân viên (Phiếu lương của tôi). **Menu:** Tiền lương. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Tiền lương tính lương hằng tháng từ **kỳ công đã khóa** (phân hệ Chấm công) và **chính sách lương** đang áp dụng. Chính sách lương là công thức khai báo có phiên bản, phải chạy thử đạt rồi mới được trình kích hoạt. Mỗi **bảng lương** (kỳ lương) đi qua các bước: tạo – nhập khoản phát sinh – tính – rà soát chênh lệch – trình duyệt – lập lô đề nghị chi – ghi kết quả chi – khóa kỳ. Bảng lương đã duyệt không sửa trực tiếp; sai sót xử lý bằng **điều chỉnh** tính vào kỳ sau. Nhân viên xem **phiếu lương của tôi** cho các kỳ đã duyệt.

## Các màn hình

### Bảng lương

![Danh sách bảng lương](images/pay-periods.jpg)

- **Đường dẫn:** Tiền lương → Bảng lương
- **Quyền:** `PAY.PayrollPeriod.Read` (Xem bảng lương – không gồm số tiền từng người) để xem; `PAY.PayrollLine.Read` (Xem bảng lương chi tiết – nhạy cảm) để thấy số tiền từng người; `PAY.PayrollPeriod.Manage` (Tính lương – nhạy cảm, chỉ phạm vi toàn công ty); `PAY.PayrollPeriod.Submit` (Trình duyệt kỳ lương); `PAY.PaymentBatch.Manage` (Quản lý lô chi lương – nhạy cảm, toàn công ty); `PAY.PayrollPeriod.Close` (Đóng kỳ lương); `PAY.PayrollPeriod.Report` (Xem báo cáo lương – nhạy cảm) để **Tải CSV**; `PAY.PayrollAdjustment.Create` (Lập điều chỉnh lương – nhạy cảm), `PAY.PayrollAdjustment.Submit` (Trình điều chỉnh lương).
- **Làm gì được:** lọc **Trạng thái**; cột **Mã**, **Phiên bản**, **Trạng thái**, **Cập nhật lúc**. Bấm **Chi tiết** mở bảng lương với tổng **Dòng lương**, **Tổng thu nhập**, **Khấu trừ**, **Thực lĩnh**, số dòng **Lỗi** và các thẻ **Dòng lương**, **Rà soát chênh lệch**, **Khoản phát sinh** (khi còn nháp), **Lô chi**, **Điều chỉnh sau duyệt**.
- **Các bước lập và tính bảng lương:**
  1. Bấm **Thêm mới**: nhập **Mã** (vd 2026-11), **Mã kỳ công (đã khóa)**, **Mã chính sách (đang áp dụng)** → OK. Kỳ ở trạng thái **Nháp**.
  2. Mở **Chi tiết** → thẻ **Khoản phát sinh**: bấm **Thêm khoản**, chọn nhân viên, **Mã khoản**, **Số tiền** (số âm = khấu trừ), **Ghi chú** → **Lưu**. Lưu ý: danh sách này *thay toàn bộ* khoản phát sinh của những nhân viên có trong danh sách.
  3. Bấm **Tính lương**. Hệ thống báo "Đã tính x dòng, y dòng có lỗi." Xem cột **Lỗi** ở thẻ Dòng lương; mở dấu "+" một dòng để xem **Vị trí**, **Lương cơ bản**, **Ngày công hưởng lương**, làm thêm, kỳ công và chính sách đã dùng, cùng bảng **Thành phần**.
  4. Thẻ **Rà soát chênh lệch**: so **Thực lĩnh** với **Kỳ trước**, cột **Chênh lệch** và **Cảnh báo** bất thường.
  5. Nếu sai chính sách: **Đổi chính sách** (nhập mã khác) rồi **Tính lương** lại.
  6. Bấm **Trình duyệt** → **Xác nhận**. Người lập không được tự duyệt cuối; người duyệt xử lý ở **Việc cần duyệt**.
- **Các bước chi trả (sau khi Đã duyệt):**
  1. Thẻ **Lô chi** → **Lập lô đề nghị chi**, nhập **Số lô** → OK.
  2. Chọn **một trong ba cách chi**:
     - **Danh sách chi (CSV)**: tải danh sách chung (mã, họ tên, thực lĩnh).
     - **Tệp ngân hàng**: chọn mẫu tệp của ngân hàng rồi bấm OK.
       - Hệ thống xuất tệp theo mẫu (xlsx/csv, tự tách nhiều tệp nếu vượt **Số dòng tối đa**) và lưu SHA-256.
       - Người **chưa có tài khoản nhận lương** hoặc có tài khoản **ở ngân hàng khác** được liệt kê riêng, không vào tệp. Tổng lô = tổng trong tệp + tổng không đưa vào.
       - Tải tệp lên cổng ngân hàng doanh nghiệp như thường lệ.
     - **Gửi lệnh ngân hàng** (khi ngân hàng đã bật kết nối API – xem mục Mẫu tệp ngân hàng): chọn ngân hàng → OK.
       - Người gửi phải **khác người lập lô**.
       - EMS gửi lệnh sang ngân hàng ở trạng thái chờ duyệt. Người có thẩm quyền của bệnh viện **duyệt bằng OTP/token trên cổng ngân hàng** – EMS không tự chuyển tiền.
       - Theo dõi ở **Lệnh ngân hàng**: trạng thái lệnh, từng dòng **Đã chi**/**Lỗi** (số tài khoản chỉ hiện 4 số cuối). EMS tự đối soát mỗi 5 phút; bấm **Đối soát** để hỏi ngay.
       - **Không rõ**: mất phản hồi khi gửi – EMS **không tự gửi lại**, chỉ đối soát. Ngân hàng báo không có lệnh → **Ngân hàng không nhận**, khi đó mới gửi lệnh mới.
       - Người đã được chi ở lệnh trước của kỳ không được đưa vào lệnh sau (chống chi trùng).
  3. Khi có kết quả: **Ghi kết quả chi** → chọn **Người chưa nhận được tiền** (để trống = chi đủ cho tất cả), **Ghi chú** → OK. Lô chưa có kết quả có thể **Hủy**.
     Nếu đã chi qua **Gửi lệnh ngân hàng**: bấm **Ghi kết quả theo ngân hàng** (khi mọi lệnh đã có kết quả cuối) – người chưa nhận = dòng lỗi + người không có trong lệnh nào.
  4. Khi kỳ ở **Đã chi đủ**: bấm **Khóa bảng lương** → **Xác nhận**.
- **Điều chỉnh sau duyệt:** thẻ **Điều chỉnh sau duyệt** → **Lập điều chỉnh**: chọn nhân viên, **Số tiền** (dương = truy lĩnh, âm = khấu trừ), **Lý do** → OK → **Trình duyệt**. Duyệt xong khoản này được tính vào kỳ lương kế tiếp.
- **Trạng thái bảng lương:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Đang tính, sửa được, chưa trình |
| Chờ duyệt | Đã trình, đang chờ duyệt; vẫn tính lại được nhưng duyệt gắn phiên bản lúc trình (BR-WF-01) |
| Đã duyệt | Bảng lương đã chốt, không sửa trực tiếp |
| Đã đề nghị chi | Đã lập lô đề nghị chi |
| Chi một phần | Có người chưa nhận được tiền |
| Đã chi đủ | Mọi người đã nhận tiền – có thể khóa |
| Đã đóng | Bảng lương đã khóa |

Lô chi: **Đã đề nghị chi**, **Chi một phần**, **Đã chi đủ**, **Đã hủy**. Điều chỉnh: **Nháp**, **Chờ duyệt**, **Đã duyệt**, **Từ chối**, **Đã tính vào kỳ**.

### Mẫu tệp ngân hàng

![Mẫu tệp ngân hàng](images/pay-bank-templates.jpg)

- **Đường dẫn:** Tiền lương → Mẫu tệp ngân hàng.
- **Quyền:** `PAY.BankFile.Manage` (Quản lý mẫu tệp ngân hàng); `PAY.BankFile.Export` (Xuất tệp chi lương – nhạy cảm); `PAY.BankTransfer.Send` (Gửi lệnh chi lương qua ngân hàng – nhạy cảm). Cả ba chỉ phạm vi toàn công ty.
- **Làm gì được:**
  - **Tạo mẫu khởi tạo** cho Agribank, VietinBank, BIDV, Vietcombank. **Mẫu khởi tạo KHÔNG phải mẫu chính thức của ngân hàng**: kế toán phải đối chiếu mẫu tải từ cổng ngân hàng doanh nghiệp và sửa cột trước khi chi thật.
  - **Thêm mới / Sửa**: ngân hàng, định dạng (xlsx/csv), các cột (tiêu đề + trường: số thứ tự, số tài khoản, tên chủ tài khoản, số tiền, nội dung, mã/tên ngân hàng, mã BIN, mã/họ tên nhân viên), **Nội dung chuyển khoản** (dùng {MM}, {yyyy}, {EmployeeCode}, {EmployeeName}, {BatchNumber}; tự bỏ dấu, in hoa), **Số dòng tối đa**, **Đang dùng**, **Ghi chú**.
  - Xem tình trạng **kết nối API** của từng ngân hàng (Chỉ tệp / API trực tiếp / Qua trung gian / Giả lập).
- **Kết nối API ngân hàng** đặt ở **Cấu hình hệ thống → Ngân hàng (chi lương)**: kênh kết nối, nhà cung cấp trung gian, địa chỉ API, mã khách hàng, khóa bí mật (mã hóa), tài khoản nguồn chi lương, thời gian chờ.
  - Bộ kết nối thật của từng ngân hàng cần hợp đồng, tài liệu và môi trường thử do ngân hàng cấp (NV-05 còn mở phần này); khi chưa có, chỉ dùng tệp chi lương.
  - **Giả lập** chỉ để thử quy trình (không chuyển tiền) và bị chặn trên máy chủ Production.

### Chính sách lương

![Chính sách lương](images/pay-policies.jpg)

- **Đường dẫn:** Tiền lương → Chính sách lương
- **Quyền:** `PAY.SalaryPolicy.Read` (Xem chính sách lương); `PAY.SalaryPolicy.Manage` (Quản lý chính sách lương – tạo, sửa, chạy thử); `PAY.SalaryPolicy.Submit` (Trình duyệt chính sách lương).
- **Làm gì được:** tìm theo **Mã**; cột **Mã**, **Phiên bản**, **Hiệu lực từ**, **Hiệu lực đến**, **Trạng thái**.
- **Các bước tạo chính sách:**
  1. Bấm **Thêm mới**: nhập **Mã**, **Hiệu lực từ** rồi điền phần **Công thức lương**: **Ngày công chuẩn / tháng**, **Giờ chuẩn / ngày**, **Hệ số giờ làm thêm**, **Ngưỡng chênh lệch bất thường (%)**; chọn **Loại nghỉ vẫn hưởng lương**; bảng **Lương cơ bản theo vị trí** (chọn mã vị trí, nhập số tiền – cần ít nhất một dòng); bảng **Phụ cấp cố định** (mã, số tiền, vị trí áp dụng – để trống = mọi vị trí, đánh dấu **Chia theo ngày công** nếu phụ cấp tính theo ngày công); bảng **Khấu trừ theo tỷ lệ** (mã, tỷ lệ %, **Tính trên** lương cơ bản hoặc tổng thu nhập – để trống = lương cơ bản). Khung chi tiết chính sách hiện công thức dạng bảng.

     ![Biểu mẫu chính sách lương](images/pay-policy-form.jpg)

  2. Mở **Chi tiết** → **Chạy thử**: mỗi dòng là một **Ca thử** với **Mã vị trí**, **Ngày đi làm**, **Nghỉ hưởng lương**, **Nghỉ không lương**, làm thêm, **Khoản phát sinh** (vd {"THUONG": 500000}); bấm **Thêm ca thử** để thêm dòng → **Chạy thử**.
  3. Kết quả **Đạt** → chính sách chuyển **Đã chạy thử**; **Có lỗi** → sửa công thức và chạy lại.
  4. Bấm **Trình duyệt**. Duyệt xong chính sách chuyển **Đang hoạt động**.
  5. Thay đổi cho kỳ sau: ở chính sách đang hoạt động bấm **Phiên bản mới**, nhập ngày hiệu lực mới, chạy thử, trình duyệt như trên.
- **Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn công thức |
| Đã chạy thử | Chạy thử đạt, được trình kích hoạt |
| Đang hoạt động | Đã duyệt, dùng để tính lương |
| Ngừng dùng | Đã được phiên bản mới thay thế |

### Phiếu lương của tôi

![Phiếu lương của tôi](images/pay-payslips.jpg)

- **Đường dẫn:** Tiền lương → Phiếu lương của tôi
- **Quyền:** `PAY.Payslip.Read` (Xem phiếu lương của tôi) – chỉ xem phiếu của chính mình.
- **Làm gì được:** mỗi bảng lương đã duyệt là một thẻ ghi **Tổng thu nhập**, **Khấu trừ**, **Thực lĩnh**, **Ngày công hưởng lương** và bảng **Thành phần** (**Thu nhập** / **Khấu trừ**, **Số tiền**). Mỗi lần xem được ghi nhật ký.

## Quy tắc cần nhớ

- Chỉ tính lương từ kỳ công đã khóa (FR-PAY-003, FR-TIME-008); bảng lương giữ phiên bản kỳ công và công thức đã dùng (CL03).
- Chính sách theo ngày hiệu lực, không hồi tố; đã kích hoạt thì không sửa – tạo phiên bản mới (FR-PAY-001). Sửa công thức đưa chính sách về Nháp.
- Công thức phải chạy thử đạt trước khi trình kích hoạt (FR-PAY-002).
- Trình bảng lương khi đã tính, không còn dòng lỗi và đầu vào chưa đổi sau lần tính; người lập không tự duyệt cuối (FR-PAY-004, API-PAY-05).
- Bảng lương đã duyệt giữ nguyên; sai sót xử lý bằng điều chỉnh liên kết kỳ gốc, hạch toán vào kỳ kế tiếp (BR-PAY-01, FR-PAY-005).
- Tính lương và lô chi gồm thu nhập toàn công ty nên cần quyền phạm vi toàn công ty.
- Chỉ lập lô mới khi các lô trước đã có kết quả; chỉ khóa kỳ khi đã chi đủ và không còn điều chỉnh chờ duyệt (FR-PAY-007, API-PAY-07).
- Giờ ngoài ca không tự thành làm thêm được trả lương (AC02).
- Chi lương qua ngân hàng (chốt 2026-12-06):
  - tệp/lệnh chỉ lập từ lô chưa có kết quả của kỳ đã duyệt; không sửa kỳ lương hay lô chi;
  - người gửi lệnh khác người lập lô; người có thẩm quyền duyệt OTP/token trên cổng ngân hàng;
  - mất phản hồi → **Không rõ**, đối soát trước, không tự gửi lại;
  - tệp xuất giữ tiếng Việt (ADR-0013).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Kỳ công chưa khóa: tính lương chỉ dùng công đã chốt (FR-PAY-003, FR-TIME-008). | Kỳ công còn Mở | Khóa kỳ công trước |
| Không có phiên bản chính sách đang hiệu lực cho ngày bắt đầu kỳ công. | Mã chính sách sai hoặc chưa kích hoạt | Kiểm tra Chính sách lương |
| Tính bảng lương và lô chi trả gồm thu nhập của toàn công ty: cần quyền phạm vi toàn công ty. | Vai trò gán theo đơn vị | Nhờ quản trị gán phạm vi Toàn công ty |
| Bảng lương chưa tính, có dòng lỗi hoặc đầu vào đã đổi sau lần tính: tính lại trước khi trình. | Chưa tính lại | Sửa lỗi, **Tính lương** rồi trình |
| Bảng lương đã duyệt giữ nguyên: sai sót xử lý bằng điều chỉnh… | Sửa kỳ đã duyệt | Dùng **Lập điều chỉnh** |
| Công thức chưa được chạy thử thành công trên dữ liệu kiểm thử (FR-PAY-002). | Trình khi chưa đạt | **Chạy thử** đến khi Đạt |
| Công thức lương không hợp lệ: … | Thiếu bậc lương, tỷ lệ khấu trừ ngoài 0–100 %, mã phụ cấp/khấu trừ trùng | Sửa theo gợi ý |
| Chính sách đã kích hoạt: không sửa – tạo phiên bản mới… | Sửa bản đang hoạt động | Bấm **Phiên bản mới** |
| Phiên bản mới phải hiệu lực sau ngày bắt đầu của phiên bản đang dùng… | Ngày hiệu lực lùi về trước | Chọn ngày sau |
| Còn lô chi chưa có kết quả: ghi kết quả trước khi lập lô mới. | Lô cũ chưa xong | **Ghi kết quả chi** hoặc **Hủy** lô cũ |
| Người gửi lệnh chi phải khác người lập lô chi lương. | Người lập lô tự gửi | Nhờ người khác có quyền gửi lệnh |
| Lô đã có lệnh chi đang chờ ở ngân hàng này – đối soát xong mới gửi lệnh mới. | Lệnh trước chưa có kết quả | Mở **Lệnh ngân hàng** → **Đối soát** |
| Chưa bật kết nối API cho ngân hàng này… / Chưa có bộ kết nối API trực tiếp… | Ngân hàng chưa kết nối | Dùng **Tệp ngân hàng**; quản trị cấu hình kết nối khi có hợp đồng API |
| Còn lệnh chi chưa có kết quả cuối – đối soát với ngân hàng trước khi ghi kết quả lô. | Lệnh còn chờ/không rõ | **Đối soát** đến khi lệnh hoàn tất/bị từ chối |
| Chỉ khóa kỳ khi đã chi đủ và không còn điều chỉnh chờ duyệt (API-PAY-07). | Khóa sớm | Hoàn tất chi trả, xử lý điều chỉnh |
| Số tiền điều chỉnh khác 0… | Nhập 0 | Nhập số dương hoặc âm |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại | Đóng, mở lại Chi tiết và làm lại |
