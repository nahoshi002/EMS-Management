# 06. Tài chính (FIN)

> **Dành cho:** kế toán, thủ quỹ, kế toán trưởng, cán bộ lập đề nghị thu chi/tạm ứng ở các khoa, phòng. **Menu:** Tài chính. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Tài chính quản lý dòng tiền của bệnh viện từ lúc có kế hoạch đến lúc tiền thực sự chuyển đi hoặc thu về. Bạn lập **ngân sách** theo kỳ, theo đơn vị (hoặc dự án) và theo khoản mục; lập **đề nghị thu chi** (đề nghị chi, đề nghị thu, tạm ứng, quyết toán tạm ứng) và trình duyệt. Sau khi đề nghị được duyệt, thủ quỹ/kế toán **ghi thanh toán** thực tế, đối soát với sao kê ngân hàng và **xuất chứng từ** sang phần mềm kế toán. Các khoản phải thu/phải trả với đối tác được theo dõi ở mục **Công nợ**, kèm bảng tuổi nợ và dòng tiền.

Lưu ý quan trọng: **được duyệt chưa phải là đã chuyển tiền**. Tiền chỉ được tính là đã chi/đã thu khi có thanh toán được ghi ở mục Thanh toán (FR-FIN-003).

## Các màn hình

### Đề nghị thu chi

![Danh sách đề nghị thu chi](images/fin-requests.jpg)

- **Đường dẫn:** Tài chính → Đề nghị thu chi
- **Quyền:** `FIN.FinanceRequest.Read` (Xem đề nghị thu chi) để xem; `FIN.FinanceRequest.Create` (Lập đề nghị thu chi) để thêm, sửa, hủy; `FIN.FinanceRequest.Submit` (Trình duyệt đề nghị thu chi) để trình duyệt; `FIN.Payment.Manage` (Ghi nhận thu chi) để ghi thanh toán từ đề nghị; `FIN.Duplicate.Override` (Vượt cảnh báo trùng chứng từ) để vẫn ghi khi hệ thống nghi trùng.
- **Làm gì được:**
  - Lọc danh sách theo **Loại đề nghị** và **Trạng thái**, tìm theo mã/tên.
  - Các cột: Loại đề nghị, Nhân viên / Đối tác, Số tiền, Hạn thanh toán, Trạng thái, Tạo lúc.
  - Bấm **Chi tiết** để mở hồ sơ: xem Số tiền, **Đã thanh toán**, **Còn lại**, **Giữ ngân sách** và danh sách các lần thanh toán.
  - Thẻ **Số dư tạm ứng**: chọn một nhân viên để xem tổng tạm ứng đã chi, tổng quyết toán tạm ứng đã duyệt, **Số dư**, **Vị thế** và số khoản tạm ứng quá hạn hoàn (cột **Quá hạn (ngày)** hiện màu đỏ).

**Loại đề nghị:**

| Nhãn | Dùng khi | Ghi chú |
| --- | --- | --- |
| Đề nghị chi | Chi tiền cho đối tác hoặc nhân viên | Có thể chọn khoản mục ngân sách để giữ ngân sách |
| Đề nghị thu | Thu tiền từ đối tác hoặc nhân viên | Không giữ ngân sách |
| Tạm ứng | Ứng tiền trước cho nhân viên | Bắt buộc chọn **Nhân viên** và **Hạn thanh toán** (hạn hoàn); có thể giữ ngân sách |
| Quyết toán tạm ứng | Nhân viên quyết toán khoản đã ứng | Chỉ ghi chi phí có chứng từ, **không** phát sinh thanh toán |

**Các bước lập đề nghị:**

1. Bấm **Thêm mới**.
2. Chọn **Loại đề nghị** (không đổi được sau khi lưu).
3. Chọn **đúng một** đối tượng: **Nhân viên** hoặc **Đối tác**. Với Tạm ứng/Quyết toán tạm ứng phải chọn Nhân viên.
4. Nhập **Số tiền** (lớn hơn 0), **Tiền tệ** (3 chữ cái, mặc định `VND`) và **Hạn thanh toán**.
5. (Đề nghị chi, Tạm ứng) Chọn **Khoản mục ngân sách**: chọn ngân sách đang dùng rồi chọn khoản mục; số khả dụng hiện kèm để tham khảo.
6. Bấm **Lưu**. Hồ sơ ở trạng thái **Nháp** và mở ngay trong khung chi tiết.
7. Nếu hệ thống báo **Nghi trùng…**: kiểm tra lại. Nếu đúng là chứng từ khác và bạn có quyền `FIN.Duplicate.Override`, nhập **Lý do vượt cảnh báo trùng** rồi lưu lại.

**Trình duyệt:**

1. Mở **Chi tiết** đề nghị đang **Nháp**.
2. Bấm **Trình duyệt** → **Xác nhận**. Thông báo "Đã trình duyệt. Hồ sơ sẽ đổi trạng thái khi quy trình duyệt hoàn tất." xuất hiện.
3. Người duyệt nhận việc ở **Việc cần duyệt**. Khi duyệt xong, đề nghị chuyển **Đã duyệt** (hoặc **Từ chối**).

**Ghi thanh toán từ đề nghị** (thủ quỹ/kế toán):

1. Mở đề nghị **Đã duyệt** hoặc **Chi một phần**. Màn hình nhắc: "Duyệt chưa phải đã chuyển tiền – ghi thanh toán thực tế ở mục Thanh toán."
2. Bấm **Ghi thanh toán**.
3. Nhập **Mã tham chiếu** (số giao dịch ngân hàng/phiếu chi), **Số tiền** (mặc định bằng số còn lại), **Tiền tệ**, **Thời điểm**.
4. Bấm **Lưu**. Trạng thái đề nghị tự cập nhật thành **Chi một phần** hoặc **Đã chi đủ**.

**Hủy đề nghị:** mở chi tiết → **Hủy** → **Xác nhận**. Chỉ hủy được đề nghị **Nháp** hoặc **Đã duyệt** mà chưa có thanh toán.

**Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn hoặc đã trình và chờ quy trình duyệt hoàn tất; sửa được khi chưa trình |
| Đã duyệt | Được phép chi/thu, **chưa** có tiền chuyển |
| Từ chối | Không được duyệt; ngân sách đã giữ được giải phóng |
| Chi một phần | Đã ghi thanh toán một phần (đề nghị thu hiện **Thu một phần**) |
| Đã chi đủ | Tổng thanh toán bằng số tiền đề nghị (đề nghị thu hiện **Đã thu đủ**) |
| Đã hủy | Đã hủy, ngân sách đã giữ được giải phóng |

### Thanh toán

![Danh sách thanh toán](images/fin-payments.jpg)

- **Đường dẫn:** Tài chính → Thanh toán
- **Quyền:** `FIN.Payment.Read` (Xem chứng từ thu chi) để xem; `FIN.Payment.Manage` (Ghi nhận thu chi) để đối soát, hủy; `FIN.Payment.Export` (Xuất dữ liệu kế toán) để xuất tệp cho kế toán.
- **Làm gì được:**
  - Xem các khoản đã thu/đã chi: Mã tham chiếu, Số tiền, Thời điểm, Trạng thái; lọc theo trạng thái.
  - **Chi tiết** cho biết **Chiều** (thu/chi), Đối tác, Thời điểm và bảng **Phân bổ** vào công nợ.
  - Thanh toán mới được ghi từ màn hình **Đề nghị thu chi** (nút **Ghi thanh toán**), không có nút thêm trực tiếp ở màn hình này.

**Đối soát sao kê:**

1. Mở **Chi tiết** thanh toán **Đã ghi**.
2. So với sao kê ngân hàng; nếu khớp bấm **Đối soát sao kê** → **Xác nhận**. Trạng thái chuyển **Đã đối soát**.

**Hủy thanh toán ghi nhầm:**

1. Mở thanh toán **Đã ghi** → bấm **Hủy**.
2. Nhập **Lý do** (bắt buộc) → **Lưu**. Số đã thanh toán của đề nghị và số dư công nợ được tính lại.

**Xuất cho kế toán:**

1. Bấm **Xuất cho kế toán** (góc phải trên).
2. Hệ thống tải tệp `chung-tu-ke-toan.csv` gồm các thanh toán **đã đối soát** chưa xuất, và báo "Đã xuất N dòng, bỏ qua M (đã xuất trước)."
3. Nhập tệp vào phần mềm kế toán. Thanh toán đã xuất sẽ không bị xuất lần hai (FR-FIN-007).

**Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Đã ghi | Đã ghi nhận, chưa đối soát; còn hủy được |
| Đã đối soát | Đã khớp sao kê; được đưa vào tệp xuất kế toán; không hủy được |
| Đã hủy | Đã hủy kèm lý do; không còn tính vào số đã chi |

### Ngân sách

![Danh sách ngân sách](images/fin-budgets.jpg)

- **Đường dẫn:** Tài chính → Ngân sách
- **Quyền:** `FIN.Budget.Read` (Xem ngân sách) để xem; `FIN.Budget.Manage` (Quản lý ngân sách) để thêm, sửa, lập phiên bản điều chỉnh, đóng; `FIN.Budget.Submit` (Trình duyệt ngân sách) để trình duyệt; `FIN.Budget.Report` (Xem báo cáo ngân sách) để tải CSV.
- **Làm gì được:**
  - Danh sách: Mã, Phiên bản, Đơn vị, Từ ngày, Đến ngày, Tiền tệ, Trạng thái.
  - Khung chi tiết cho từng khoản mục: **Được duyệt**, **Điều chỉnh**, **Tổng**, **Cam kết**, **Đã chi**, **Khả dụng** (số âm hiện màu đỏ), cùng dòng tổng.
  - **Tải CSV** báo cáo ngân sách so với thực hiện.

**Các bước lập ngân sách:**

1. Bấm **Thêm mới**.
2. Nhập **Mã**, chọn **Đơn vị** (nếu ngân sách của khoa/phòng) hoặc chọn **Dự án** (gõ mã hoặc tên để tìm rồi chọn; nếu ngân sách dự án), chọn **Từ ngày – đến ngày (gồm hai đầu)**, **Tiền tệ**.
3. Mỗi khoản mục nhập **Khoản mục**, **Được duyệt**, **Điều chỉnh**. Bấm **Thêm dòng** để thêm khoản mục; mã khoản mục không được trùng.
4. Bấm **Lưu** (trạng thái **Nháp**), kiểm tra lại, rồi **Trình duyệt** → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**.

**Điều chỉnh ngân sách đang dùng:**

1. Mở ngân sách **Đang hoạt động** → **Lập phiên bản điều chỉnh** → **Xác nhận**.
2. Hệ thống tạo bản nháp phiên bản mới (v2, v3…) và mở ngay. Bấm **Sửa**: chỉ được đổi cột **Điều chỉnh** của từng khoản mục ("Bản điều chỉnh chỉ đổi số điều chỉnh của từng khoản mục (FR-FIN-001).").
3. **Lưu** → **Trình duyệt**. Khi được duyệt, bản mới thành **Đang hoạt động**, bản cũ thành **Đã thay thế**, các cam kết chuyển sang bản mới.

**Đóng ngân sách:** mở ngân sách **Đang hoạt động** → **Đóng ngân sách** → **Xác nhận**. Chỉ đóng được khi không còn cam kết mở.

**Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn hoặc chờ duyệt; sửa được |
| Đang hoạt động | Đã duyệt, dùng để giữ ngân sách cho đề nghị chi/đơn mua |
| Đã thay thế | Bị phiên bản điều chỉnh mới hơn thay thế |
| Đã đóng | Kết thúc sử dụng |

### Ngân sách – thực chi

![Ngân sách so với thực chi](images/fin-budget-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Ngân sách – thực chi.
- **Quyền:** `FIN.Budget.Report` (Xem báo cáo ngân sách).
- **Làm gì được:** mỗi khoản mục một thanh "đã chi + đã cam kết / tổng ngân sách", báo khi vượt; bảng chi tiết có cột **Còn khả dụng**
  (số âm tô đỏ); **Tải CSV**.

### Công nợ

![Danh sách công nợ](images/fin-debts.jpg)

- **Đường dẫn:** Tài chính → Công nợ
- **Quyền:** `FIN.Debt.Read` (Xem công nợ) để xem danh sách; `FIN.Report.Read` (Xem báo cáo tài chính) để xem **Tuổi nợ** và **Dòng tiền**.
- **Làm gì được:**
  - Lọc theo **Loại công nợ** (Phải thu / Phải trả), **Trạng thái**, **Đối tác**.
  - Các cột: Loại công nợ, Đối tác, Chứng từ nguồn, Số tiền, **Số dư**, Hạn thanh toán, **Quá hạn (ngày)** (màu đỏ), Trạng thái. Bấm dấu mở rộng ở đầu dòng để xem các lần thanh toán đã phân bổ.
  - Thẻ **Tuổi nợ** (chỉ hiện khi có `FIN.Report.Read`): chọn **Tại ngày**, xem số dư theo nhóm Chưa đến hạn, 1–30, 31–60, 61–90, > 90 ngày và Tổng, tách theo loại và tiền tệ.
  - Thẻ **Dòng tiền**: chọn khoảng thời gian, xem **Thu**, **Chi**, **Ròng** theo tháng và bảng **Dự kiến** (đề nghị đã duyệt còn phải chi/thu).
- Công nợ không nhập tay: khi một đề nghị chi/thu gắn **đối tác** được duyệt, hệ thống tự lập khoản phải trả/phải thu; ghi thanh toán sẽ giảm số dư (FR-FIN-005).

**Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Mở | Chưa thanh toán đồng nào |
| Tất toán một phần | Đã thanh toán một phần, còn số dư |
| Đã tất toán | Số dư bằng 0 |
| Đã hủy | Không còn hiệu lực |

## Quy tắc cần nhớ

- Duyệt đề nghị **không** có nghĩa là đã chuyển tiền; chỉ thanh toán được ghi mới tính là đã chi/đã thu (FR-FIN-003).
- Đề nghị thu/chi gắn **đúng một** đối tượng: nhân viên hoặc đối tác. Tạm ứng và quyết toán tạm ứng gắn nhân viên và tạm ứng bắt buộc có hạn hoàn (FR-FIN-004).
- Chỉ **Đề nghị chi** và **Tạm ứng** mới giữ ngân sách. Không được giữ vượt số khả dụng = được duyệt + điều chỉnh − cam kết mở − đã chi (BR-FIN-01, FR-FIN-002).
- Ghi thanh toán giải phóng phần cam kết tương ứng; hủy/từ chối đề nghị giải phóng toàn bộ phần còn giữ (BR-FIN-01).
- Tổng thanh toán không vượt số tiền đề nghị; tổng phân bổ không vượt số dư công nợ (BR-FIN-02).
- Nhiều loại tiền tệ được giữ riêng, **không quy đổi**; không giữ/phân bổ chéo tiền tệ, báo cáo cộng theo từng mã tiền (BR-FIN-02, chốt 2026-11-11).
- Ngân sách đã duyệt không sửa trực tiếp; điều chỉnh bằng phiên bản mới, chỉ đổi số điều chỉnh; bản cũ thành **Đã thay thế** khi bản mới được duyệt (FR-FIN-001, chốt 2026-11-11).
- Người lập không tự duyệt cuối hồ sơ của mình (BR-WF-01).
- Hệ thống cảnh báo chứng từ nghi trùng (cùng loại, cùng đối tượng, cùng số tiền và tiền tệ; với thanh toán là cùng mã tham chiếu, số tiền, tiền tệ). Chỉ người có quyền `FIN.Duplicate.Override` mới ghi tiếp, kèm lý do (FR-FIN-006).
- Đề nghị chi được lập tự động từ hóa đơn nhà cung cấp đã đối chiếu (phân hệ Mua sắm) không sửa/hủy ở Tài chính; nếu sai, **từ chối** trong quy trình duyệt để hóa đơn trả về Mua sắm (BR-PUR-01, chốt 2026-11-12).
- Thanh toán đã đối soát không hủy được; chỉ thanh toán đã đối soát mới được xuất sang kế toán và mỗi thanh toán chỉ xuất một lần (FR-FIN-007, BR-INT-01).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Đề nghị thu/chi gắn đúng một đối tượng: đối tác hoặc nhân viên. | Chọn cả hai hoặc không chọn ai | Chỉ giữ lại Nhân viên **hoặc** Đối tác |
| Tạm ứng và quyết toán tạm ứng gắn nhân viên nhận, không gắn đối tác (FR-FIN-004). | Chọn đối tác cho tạm ứng | Xóa đối tác, chọn nhân viên |
| Tạm ứng phải có hạn hoàn (FR-FIN-004). | Bỏ trống Hạn thanh toán | Nhập hạn hoàn tạm ứng |
| Chỉ đề nghị chi và tạm ứng mới giữ ngân sách. | Chọn khoản mục ngân sách cho đề nghị thu/quyết toán | Bỏ trống Khoản mục ngân sách |
| Vượt ngân sách khả dụng (duyệt + điều chỉnh − cam kết mở − đã chi) – BR-FIN-01, FR-FIN-002. | Khoản mục không đủ tiền | Giảm số tiền, chọn khoản mục khác hoặc đề nghị điều chỉnh ngân sách |
| Khoản mục không thuộc ngân sách đang dùng, ngoài kỳ ngân sách hoặc khác tiền tệ. | Ngân sách hết kỳ/khác tiền tệ | Chọn đúng ngân sách đang dùng, cùng tiền tệ |
| Khoản mục ngân sách vừa được giao dịch khác giữ/giải phóng… | Hai người cùng giữ một khoản mục cùng lúc | Kiểm tra số khả dụng rồi thử lại |
| Nghi trùng đề nghị/thanh toán: … | Đã có chứng từ giống hệt | Kiểm tra chứng từ cũ; nếu khác thật, người có quyền nhập lý do vượt cảnh báo trùng |
| Đề nghị đã trình/xử lý: không sửa. | Sửa đề nghị không còn Nháp | Không sửa được; hủy (nếu được) và lập đề nghị mới |
| Chỉ hủy đề nghị nháp hoặc đã duyệt mà chưa có thanh toán. | Đề nghị đã có thanh toán | Hủy thanh toán (khi chưa đối soát) trước |
| Đề nghị chưa được duyệt, đã hủy/từ chối hoặc là quyết toán tạm ứng (không nhận thanh toán). | Ghi thanh toán sai đề nghị | Chỉ ghi thanh toán cho đề nghị Đã duyệt/Chi một phần |
| Tổng thanh toán vượt số tiền hợp lệ của đề nghị (BR-FIN-02). | Số tiền lớn hơn phần còn lại | Nhập số tiền ≤ **Còn lại** |
| Thanh toán đã đối soát hoặc đã hủy. | Đối soát/hủy lại thanh toán đã xử lý | Không cần thao tác thêm |
| Ngân sách đã duyệt không sửa trực tiếp: điều chỉnh bằng phiên bản mới (FR-FIN-001). | Sửa ngân sách đang dùng | Dùng **Lập phiên bản điều chỉnh** |
| Đã có phiên bản điều chỉnh nháp của ngân sách này. | Đã có bản điều chỉnh chưa duyệt | Mở bản nháp đó để sửa/trình |
| Ngân sách sau điều chỉnh thấp hơn phần đã cam kết và đã chi của khoản mục (BR-FIN-01). | Điều chỉnh giảm quá mức | Giảm ít hơn hoặc giải phóng cam kết trước |
| Còn cam kết mở trên ngân sách: hủy hoặc thực hiện chứng từ trước khi đóng. | Đóng ngân sách còn cam kết | Xử lý hết đề nghị/đơn mua đang giữ ngân sách |
| Dự án chưa được duyệt kế hoạch hoặc đã đóng: không lập ngân sách cho dự án (FR-PRJ-001). | Dự án chưa duyệt | Chờ dự án được duyệt |
| Mã tiền tệ gồm 3 chữ cái (vd VND, USD). | Nhập sai tiền tệ | Nhập 3 chữ cái |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
