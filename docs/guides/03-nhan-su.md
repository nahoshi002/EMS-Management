# 03. Nhân sự (HR)

> **Dành cho:** Phòng Tổ chức cán bộ / Nhân sự, trưởng khoa (người đánh giá, người hướng dẫn), mọi nhân viên (Hồ sơ của tôi). **Menu:** Nhân sự; "Hồ sơ của tôi" ở menu tài khoản góc trên bên phải. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Nhân sự giữ hồ sơ của từng nhân viên: thông tin cá nhân, phân công công tác (khoa/phòng, chức danh, chính hay kiêm nhiệm), hợp đồng, quyết định, bằng cấp và việc bàn giao khi nghỉ việc. Hồ sơ mới lập ở dạng nháp và chỉ phát hành sau khi được duyệt. Phân hệ còn quản lý **đánh giá nhân sự** theo kỳ, **thử việc** kèm danh sách việc tiếp nhận, và **đề nghị sửa thông tin** do chính nhân viên gửi. Mỗi nhân viên tự xem hồ sơ của mình và đổi ảnh đại diện ở **Hồ sơ của tôi**.

## Các màn hình

### Nhân viên

![Danh sách nhân viên](images/hr-employees.jpg)

- **Đường dẫn:** Nhân sự → Nhân viên
- **Quyền:** `HR.Employee.Read` (Xem hồ sơ nhân viên) để xem; `HR.Employee.Create` (Tạo hồ sơ nhân viên); `HR.Employee.Update` (Sửa hồ sơ nhân viên – sửa, đổi trạng thái, thay/gỡ ảnh); `HR.Employee.Submit` (Trình duyệt hồ sơ nhân viên); `HR.Employee.Identity` (Xem số định danh nhân viên – nhạy cảm); `HR.EmployeeAssignment.Manage` (Quản lý phân công công tác).
- **Làm gì được:** tìm theo mã/tên, lọc **Trạng thái** và **Đơn vị**; cột **Mã**, **Tên**, **Ngày sinh**, **Email**, **Điện thoại**, **Ngày vào làm**, **Trạng thái**. Nút **Hồ sơ nhân viên** mở chi tiết.
- **Các bước tạo nhân viên mới:**
  1. Bấm **Thêm mới**, nhập **Mã**, **Tên**, **Ngày sinh**, **Ngày vào làm**, **Email**, **Điện thoại**. Ô **Số định danh** chỉ hiện khi bạn có quyền xem số định danh.
  2. Bấm **Lưu** – hồ sơ ở trạng thái **Nháp**.
  3. Bấm **Hồ sơ nhân viên** → thẻ **Phân công công tác** → **Thêm phân công**: chọn **Đơn vị**, **Chức danh**, tích **Chính** cho phân công chính, chọn **Hiệu lực từ** (và **Hiệu lực đến** nếu có) → OK.
  4. Quay lại danh sách, bấm **Trình duyệt** → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**; duyệt xong hồ sơ chuyển **Đang hoạt động**.
- **Hồ sơ nhân viên** (cửa sổ chi tiết) gồm ảnh đại diện và các thẻ hiện theo quyền:
  - **Phân công công tác** – thêm phân công; **Kết thúc phân công** bằng cách nhập **Ngày kết thúc**.
  - **Hợp đồng** (`HR.EmployeeContract.Read/Manage/Submit`) – **Thêm hợp đồng / phụ lục**: chọn **Hợp đồng gốc** nếu là phụ lục/gia hạn, nhập **Số**, **Loại hợp đồng**, ngày hiệu lực, **Văn bản đính kèm** (bắt buộc văn bản đã ký trước khi trình) → **Trình duyệt**. Hợp đồng đang hiệu lực có nút **Chấm dứt** (cần lý do).
  - **Quyết định** (`HR.EmployeeDecision.Read/Manage/Submit`) – **Thêm quyết định**: **Loại quyết định**, **Số**, **Ngày hiệu lực**, văn bản → **Trình duyệt**; **Hủy** cần lý do. Nhãn **Hạn chế** = khen thưởng/kỷ luật (chỉ người có quyền `HR.EmployeeDecision.ReadRestricted` – Xem quyết định khen thưởng / kỷ luật – mới thấy); nhãn **Nghỉ việc** = quyết định nghỉ việc.
  - **Bằng cấp** – xem chương 12.
  - **Bàn giao nghỉ việc** (`HR.OffboardingTask.Read/Manage`) – tóm tắt **Checklist đã hoàn tất**, **Tài khoản còn hoạt động**, **Thiết bị còn giữ**, **Tạm ứng chưa quyết toán**; **Thêm việc bàn giao**, **Hoàn thành** (cần **Văn bản bằng chứng**) hoặc **Miễn** (cần lý do).
- **Ảnh đại diện:** trong Hồ sơ nhân viên, người có quyền sửa hồ sơ bấm **Tải ảnh lên** / **Đổi ảnh** / **Gỡ ảnh** (gỡ phải nhập lý do).
- **Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Hồ sơ mới, chưa phát hành |
| Đang hoạt động | Đã duyệt, đang làm việc |
| Ngừng sử dụng | Đã nghỉ / ngừng hồ sơ |

Hợp đồng, quyết định: **Nháp** → **Đã duyệt** / **Đang hoạt động**; **Đã chấm dứt**, **Hết hạn**, **Đã hủy**.

### Đánh giá nhân sự

![Đánh giá nhân sự](images/hr-evaluations.jpg)

- **Đường dẫn:** Nhân sự → Đánh giá nhân sự
- **Quyền:** `HR.EmployeeEvaluation.Read` (Xem và ghi đánh giá nhân viên) để xem, ghi và trình kết quả được giao; `HR.EmployeeEvaluation.Manage` (Quản lý đợt đánh giá) để mở và hủy.
- **Làm gì được:** tích **Việc tôi được giao đánh giá** để chỉ xem phần của mình; lọc theo nhân viên; bấm dấu "+" ở đầu dòng để xem **Mục tiêu** và **Kết quả**.
- **Các bước (Nhân sự mở kỳ):** bấm **Mở kỳ đánh giá** → chọn nhân viên, nhập **Kỳ đánh giá** (vd 2026, 2026-H1, 2026-Q4), chọn **Người đánh giá** theo nhân viên → OK.
- **Các bước (người đánh giá):**
  1. Ở dòng được giao, bấm **Ghi kết quả**, nhập **Mục tiêu** và **Kết quả** → OK.
  2. Bấm **Trình duyệt** → **Xác nhận**. Việc duyệt chuyển tới **Việc cần duyệt**.
- **Trạng thái:** **Đã giao** (đang chờ ghi), **Chờ duyệt**, **Đã duyệt** (kết quả bị khóa), **Từ chối**, **Đã hủy**.

### Thử việc

![Thử việc](images/hr-probations.jpg)

- **Đường dẫn:** Nhân sự → Thử việc
- **Quyền:** `HR.EmployeeProbation.Read` (Xem thử việc – xem và hoàn thành việc tiếp nhận được giao); `HR.EmployeeProbation.Manage` (Quản lý thử việc – mở, sửa, gia hạn, kết luận, hủy, miễn việc).
- **Làm gì được:** lọc **Trạng thái** (mặc định Đang thử việc), **Sắp hết hạn (ngày)**, tích **Tôi hướng dẫn**. Cột **Còn (ngày)** báo đỏ "Quá hạn" khi đã qua ngày dự kiến; **Việc còn mở**; **Kết luận**.
- **Các bước mở thử việc:** bấm **Mở thử việc** → chọn **Nhân viên**, **Người hướng dẫn**, **Bắt đầu**, **Dự kiến kết thúc** (mặc định 60 ngày) → OK. Hệ thống tạo danh sách **Việc tiếp nhận** theo mẫu cấu hình.
- **Trong Chi tiết:**
  - **Đánh dấu xong** một việc tiếp nhận (người phụ trách việc hoặc Nhân sự) – cần chọn văn bản bằng chứng; **Miễn** cần lý do.
  - **Đổi người hướng dẫn / gia hạn** – đổi ngày kết thúc phải ghi lý do.
  - **Ghi kết luận** – chọn **Quyết định kết luận** ĐÃ DUYỆT (loại chuyển chính thức → Đạt; loại nghỉ việc → Không đạt) và **Đánh giá thử việc** đã duyệt (bắt buộc khi Đạt). Việc tiếp nhận còn mở chỉ được cảnh báo, không chặn.
  - **Hủy đợt thử việc** – cần lý do.
- **Trạng thái:** **Đang thử việc**, **Đạt**, **Không đạt**, **Đã hủy**. Sau khi ghi kết luận, cột Kết luận hiện "Đạt/Không đạt · Chờ ngày hiệu lực …"; trạng thái chỉ đổi khi tới ngày hiệu lực của quyết định.

### Đề nghị sửa thông tin

![Đề nghị sửa thông tin](images/hr-change-requests.jpg)

- **Đường dẫn:** Nhân sự → Đề nghị sửa thông tin
- **Quyền:** `HR.Employee.Read` (Xem hồ sơ nhân viên) – xem đề nghị của nhân viên trong phạm vi. Việc duyệt làm ở **Việc cần duyệt**.
- **Làm gì được:** lọc **Trạng thái** (mặc định Chờ duyệt); xem **Nhân viên**, các trường đổi dạng "giá trị cũ → giá trị mới", **Lý do**, **Chứng từ** (bấm tên tệp để tải), **Lập lúc**. Màn hình này chỉ để theo dõi, không sửa.
- **Đề nghị kèm xác thực CCCD:** bấm **Xem xác thực CCCD** để đối chiếu:
  - nguồn dữ liệu (**Quét QR trên app**, **Đọc QR từ ảnh**, **Không đọc được QR**) và thông tin đọc từ QR;
  - bảng **Khác với hồ sơ** (số CCCD, họ tên, ngày sinh);
  - ảnh mặt trước và mặt sau thẻ.

  Cần quyền `HR.Employee.Identity` mới thấy số CCCD/địa chỉ đầy đủ và ảnh thẻ; mỗi lần xem ảnh được ghi nhật ký.
  Trong hộp **Quyết định duyệt** cũng có nút này.
- **Trạng thái:** **Nháp**, **Chờ duyệt**, **Đã duyệt** (đã áp vào hồ sơ gốc), **Đã hủy**.

### Hồ sơ của tôi

![Hồ sơ của tôi](images/me-profile.jpg)

- **Đường dẫn:** bấm tên mình ở góc trên bên phải → **Hồ sơ của tôi** (chỉ hiện khi tài khoản đã gắn nhân viên).
- **Quyền:** không cần quyền HR – mọi nhân viên có tài khoản gắn hồ sơ đều dùng được.
- **Làm gì được:** xem **Thông tin cá nhân**; các thẻ **Đề nghị sửa thông tin**, **Phân công**, **Hợp đồng**, **Quyết định**, **Bằng cấp, chứng chỉ**, **Thử việc** (hợp đồng/quyết định chỉ hiện bản đã hiệu lực/đã duyệt).
- **Đổi ảnh đại diện:** bấm **Tải ảnh lên** / **Đổi ảnh** (JPEG, PNG, WebP; ảnh được cắt vuông, thu nhỏ và hiện ngay, không cần duyệt). **Gỡ ảnh** để bỏ ảnh; ảnh cũ vẫn lưu trong lịch sử.
- **Các bước đề nghị sửa thông tin:**
  1. Bấm **Đề nghị sửa thông tin** (nút ẩn khi đã có một đề nghị nháp hoặc chờ duyệt).
  2. Sửa các ô cần đổi (**Họ tên**, **Ngày sinh**, **Email**, **Điện thoại**, **Số CCCD**), nhập **Lý do** → OK. Đề nghị ở trạng thái **Nháp**.
  3. Nếu sửa họ tên, ngày sinh hoặc CCCD (cột Chứng từ hiện **Cần chứng từ**): bấm **Tải chứng từ** (PDF, PNG, JPG).
  4. Bấm **Trình duyệt**. Hồ sơ gốc chỉ thay đổi sau khi được duyệt; nếu bị trả lại, đề nghị quay về Nháp để sửa.
  5. Khi còn Nháp có thể **Sửa** hoặc **Hủy**.
- **Xác thực CCCD** (2026-12-06):
  1. Bấm **Xác thực CCCD**.
  2. Chọn ảnh **Mặt trước** và **Mặt sau** thẻ (JPEG/PNG, tối đa 6 MB mỗi ảnh; chụp rõ, không lóa, đủ 4 góc).
  3. Giữ tích **Đề nghị sửa hồ sơ theo thẻ nếu khác** nếu muốn hồ sơ được sửa theo thẻ. Bỏ tích thì chỉ xác thực thẻ, không đổi hồ sơ.
  4. Bấm **Gửi ảnh**. Hệ thống đọc mã QR trên thẻ, so với hồ sơ và lập một đề nghị **Nháp**:
     - các trường thẻ khác hồ sơ được đưa vào đề nghị;
     - ảnh ghép hai mặt là chứng từ.

     Không đọc được QR thì đề nghị vẫn được lập để Nhân sự đối chiếu trên ảnh.
  5. Bấm **Trình duyệt** ở bảng đề nghị. Khi được duyệt, hồ sơ được sửa theo thẻ (nếu có) và lần xác thực chuyển **Đã xác minh**.

  Đề nghị CCCD không có nút Sửa/Tải chứng từ; muốn làm lại thì **Hủy** rồi gửi ảnh mới.
  Trên app điện thoại có thể quét QR trực tiếp (xem hướng dẫn 20).

### Tài khoản nhận lương

- **Nhân viên** (Hồ sơ của tôi → thẻ **Tài khoản nhận lương**):
  1. Bấm **Khai tài khoản nhận lương**: chọn ngân hàng (Agribank, VietinBank, BIDV, Vietcombank), **Số tài khoản** (6–19 chữ số), **Tên chủ tài khoản** → OK.
     - Nếu ngân hàng đã kết nối API, hệ thống tra tên chủ tài khoản. Tên khác họ tên nhân viên hoặc ngân hàng báo không khớp **chỉ là cảnh báo**, không chặn.
  2. Ở bảng đề nghị: **Tải chứng từ** có tên chủ tài khoản (ảnh thẻ ngân hàng/sao kê) → **Trình duyệt**.
  3. Duyệt xong: tài khoản mới **Đang dùng**, tài khoản cũ **Ngừng dùng** (giữ lịch sử, không xóa).
- **Nhân sự / người duyệt:** bấm **Xem tài khoản nhận lương** ở bảng đề nghị hoặc trong hộp **Quyết định duyệt** để xem ngân hàng, số tài khoản, kết quả tra tên.
  Hồ sơ nhân viên có thẻ **Tài khoản nhận lương**.
- **Quyền:** `HR.Employee.BankAccount` (Xem số tài khoản nhận lương – nhạy cảm) mới thấy đủ số; không có quyền chỉ thấy 4 số cuối. Chủ tài khoản luôn thấy số của mình.

### Báo cáo nhân sự

![Báo cáo nhân sự](images/hr-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Nhân sự.
- **Quyền:** `HR.Employee.Report` (Xem báo cáo nhân sự).
- **Làm gì được:** xem số liệu chính, biểu đồ nhân sự theo đơn vị (phân công chính), vào/ra theo đơn vị và bảng hồ sơ thiếu thông tin;
  **Tải CSV**. Đơn vị hiện kèm mã để phân biệt đơn vị trùng tên.


> **Số điện thoại** (chốt 2026-12-10): số nhập mới hoặc sửa phải đúng dạng Việt Nam `0xxxxxxxxx` hoặc `+84xxxxxxxxx` (10–11 chữ số); khoảng trắng, dấu chấm,
> gạch ngang được bỏ khi lưu (`0909 000 111` → `0909000111`). Số cũ đã lưu giữ nguyên, sửa trường khác vẫn lưu được.

## Quy tắc cần nhớ

- Mã nhân viên duy nhất trong công ty; hồ sơ nháp chỉ phát hành sau khi duyệt (FR-HR-001, AC01).
- Muốn trình hồ sơ, nhân viên phải có phân công chính đang hoặc sắp có hiệu lực (AC01).
- Mỗi thời điểm chỉ có một phân công chính; kiêm nhiệm ghi thành phân công không chính (BR-HR-01).
- Số định danh bị che nếu không có quyền `HR.Employee.Identity` (FR-IAM-005).
- Hợp đồng đã trình/hiệu lực không sửa – thay đổi bằng phụ lục; trình cần văn bản đã ký (FR-HR-003). Quyết định đã trình/duyệt không sửa (FR-HR-006).
- Quyết định nghỉ việc đã duyệt: tới ngày hiệu lực hệ thống khóa tài khoản và ngừng hồ sơ; tạo checklist bàn giao (SQ02, FR-HR-007). Việc bàn giao "xong" cần bằng chứng, "miễn" cần lý do.
- Đánh giá: người đánh giá khác chính nhân viên; mỗi nhân viên một đánh giá mỗi kỳ; chỉ người được giao mới ghi; duyệt xong kết quả bị khóa (FR-HR-005).
- Thử việc: mỗi nhân viên chỉ một đợt đang mở; Đạt cần đánh giá đã duyệt + quyết định chuyển chính thức đã duyệt; trạng thái đổi khi tới ngày hiệu lực (FR-HR-002, UAT-017, chốt 2026-11-13).
- Đề nghị sửa thông tin: chỉ họ tên, ngày sinh, email, điện thoại, CCCD; sửa giấy tờ cần chứng từ, email/điện thoại chỉ cần lý do; hồ sơ gốc đổi sau duyệt (FR-HR-008, UAT-024).
- Ảnh đại diện tối đa 2 MB, đổi là hiện ngay (chốt 2026-11-14).
- Xác thực CCCD (chốt 2026-12-06):
  - QR đọc trên máy chủ EMS, ảnh không gửi ra ngoài;
  - hồ sơ chỉ đổi sau khi duyệt (FR-HR-008);
  - số CCCD, địa chỉ và ảnh thẻ là dữ liệu hạn chế (FR-IAM-005); người khác chủ thẻ xem ảnh đều được ghi nhật ký.

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Hồ sơ cần có phân công chính còn hoặc sắp có hiệu lực trước khi trình duyệt (AC01). | Chưa thêm phân công chính | Thêm phân công có tích **Chính** rồi trình lại |
| Nhân viên đã có phân công chính trong khoảng thời gian này… (BR-HR-01) | Trùng phân công chính | Kết thúc phân công cũ hoặc bỏ tích Chính |
| Bạn không có quyền xem hoặc sửa số định danh cá nhân (FR-IAM-005). | Thiếu quyền định danh | Nhờ người có quyền |
| Trình hợp đồng cần văn bản đã ký (DOC) (FR-HR-003). | Chưa chọn văn bản | Chọn **Văn bản đính kèm** rồi trình |
| Nhân viên đã có đánh giá cho kỳ này. | Mở trùng kỳ | Dùng đánh giá đã có |
| Chỉ người được phân công đánh giá mới cập nhật (FR-HR-005). | Không phải người đánh giá | Người được giao tự ghi |
| Nhân viên đang có đợt thử việc chưa kết thúc. | Mở đợt thứ hai | Kết luận/hủy đợt cũ |
| Kết luận đạt cần đánh giá thử việc đã duyệt… | Chưa có đánh giá đã duyệt | Hoàn tất đánh giá trước |
| Đã có đề nghị sửa thông tin chưa hoàn tất (nháp hoặc chờ duyệt). | Đề nghị cũ chưa xong | Sửa/trình/hủy đề nghị cũ |
| Sửa họ tên, ngày sinh, số CCCD hoặc tài khoản nhận lương cần chứng từ đính kèm (UAT-024). | Chưa tải chứng từ | Bấm **Tải chứng từ** rồi trình |
| Ảnh tối đa 2 MB. / Chỉ nhận ảnh JPEG, PNG hoặc WebP. | Ảnh không hợp lệ | Chọn ảnh khác |
| Số tài khoản chỉ gồm chữ số, dài 6–19 số. | Nhập sai số tài khoản | Nhập lại đúng số |
| Cần ảnh cả mặt trước và mặt sau CCCD (ảnh JPEG/PNG ≤ 6 MB). | Thiếu một mặt, ảnh quá lớn hoặc không phải JPEG/PNG | Chọn đủ hai ảnh hợp lệ |
| Mã QR không đúng định dạng CCCD… / Số CCCD trong mã QR phải gồm 12 chữ số. | App quét nhầm mã khác | Chụp lại, để riêng mã QR của thẻ trong khung |
| Tài khoản chưa gắn hồ sơ nhân viên. | Tài khoản chưa nối hồ sơ | Báo quản trị gắn nhân viên cho tài khoản |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại | **Lấy bản mới vào biểu mẫu** rồi nhập lại |
