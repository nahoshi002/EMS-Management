# 12. Bằng cấp, chứng chỉ (CER)

> **Dành cho:** Phòng Tổ chức cán bộ / Nhân sự (khai báo, xác minh), lãnh đạo khoa và phòng Quản lý chất lượng (theo dõi năng lực), nhân viên (khai báo chứng chỉ của mình). **Menu:** Bằng cấp, chứng chỉ. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ quản lý bằng cấp, chứng chỉ hành nghề và chứng chỉ chuyên môn của nhân viên. Mỗi hồ sơ được khai báo kèm số, nơi cấp, thời hạn và văn bản bản chụp, sau đó phải được **xác minh** đối chiếu bản gốc. Bệnh viện khai báo **loại bằng cấp** và **yêu cầu theo vị trí** (chức danh nào bắt buộc có chứng chỉ gì). Từ đó **ma trận năng lực** cho biết tại một ngày ai đáp ứng, ai thiếu; danh sách **sắp hết hạn** giúp nhắc gia hạn kịp thời. Chỉ hồ sơ đã xác minh và còn hạn mới được tính là đáp ứng.

## Các màn hình

### Hồ sơ bằng cấp

![Hồ sơ bằng cấp](images/cer-credentials.jpg)

- **Đường dẫn:** Bằng cấp, chứng chỉ → Hồ sơ bằng cấp
- **Quyền:** `CER.EmployeeCredential.Read` (Xem chứng chỉ nhân viên) để xem; `CER.EmployeeCredential.Create` (Khai báo chứng chỉ – thêm, sửa, gia hạn, trình xác minh); `CER.EmployeeCredential.Verify` (Xác minh chứng chỉ).
- **Làm gì được:** thẻ **Hồ sơ bằng cấp** – lọc theo nhân viên và **Xác minh**; cột **Nhân viên**, **Loại bằng cấp**, **Số**, **Nơi cấp**, **Hiệu lực từ**, **Hiệu lực đến** (hoặc "Không thời hạn"), **Xác minh**. Thẻ **Sắp hết hạn** – nhập **Trong số ngày tới** (mặc định 60) để xem **Còn (ngày)**, **Đã gia hạn** (Có/Không) và **Khóa học mở cùng loại** để đăng ký học gia hạn.
- Cùng danh sách này cũng hiện ở thẻ **Bằng cấp** trong **Hồ sơ nhân viên** (Nhân sự → Nhân viên) và ở **Hồ sơ của tôi**.
- **Các bước khai báo:**
  1. Bấm **Thêm mới**. Chọn **Nhân viên** – để trống nếu khai cho chính mình ("Của tôi (để trống nhân viên)").
  2. Chọn **Loại bằng cấp**, nhập **Số**, **Nơi cấp**, **Hiệu lực từ**, **Hiệu lực đến** – hoặc tích **Không thời hạn** nếu loại cho phép.
  3. Chọn **Văn bản đính kèm** (bản chụp đã đưa vào phân hệ Văn bản) → OK. Hồ sơ ở trạng thái **Nháp**.
  4. Mở **Chi tiết** → **Nộp xác minh** → **Xác nhận**. Hồ sơ chuyển **Chờ xử lý** và không sửa được nữa.
- **Các bước xác minh** (người có quyền xác minh, không phải người lập hay chủ hồ sơ):
  1. Lọc **Xác minh** = **Chờ xử lý**, mở **Chi tiết**.
  2. Đối chiếu bản gốc, bấm **Xác minh** → chọn **Kết luận** (**Xác minh đạt** / **Từ chối**), ghi **Căn cứ** (bắt buộc) → OK.
  3. Mỗi lần xác minh được lưu ở bảng **Lịch sử** (kết luận, căn cứ, người dùng, thời điểm).
- **Các bước gia hạn:** mở hồ sơ đã **Đã xác minh** → **Gia hạn** → nhập số, nơi cấp, thời hạn mới → OK. Hệ thống tạo hồ sơ mới liên kết **Kỳ trước**; hồ sơ cũ giữ nguyên. Hồ sơ mới cũng phải nộp xác minh.
- **Trạng thái xác minh:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Mới khai báo, còn sửa được |
| Chờ xử lý | Đã nộp, chờ người xác minh |
| Đã xác minh | Đối chiếu đạt – được tính đáp ứng khi còn hạn |
| Từ chối | Không đạt; lập hồ sơ mới nếu cần khai lại |

### Loại bằng cấp

![Loại bằng cấp](images/cer-types.jpg)

- **Đường dẫn:** Bằng cấp, chứng chỉ → Loại bằng cấp
- **Quyền:** `CER.CredentialType.Manage` (Quản lý loại chứng chỉ) để thêm, sửa; xem được với `CER.EmployeeCredential.Read`.
- **Làm gì được:** cột **Mã**, **Tên**, **Bắt buộc có hạn** (Có/Không), **Trạng thái**.
- **Các bước:** bấm **Thêm mới** (hoặc **Sửa**) → nhập **Mã**, **Tên**; tích **Bắt buộc có hạn** nếu loại này luôn có ngày hết hạn (vd chứng chỉ hành nghề); bỏ tích **Đang hoạt động** để ngừng dùng loại → OK.
- **Trạng thái:** **Đang hoạt động** / **Ngừng sử dụng** (không khai báo hồ sơ mới cho loại đã ngừng).

### Yêu cầu theo vị trí

![Yêu cầu theo vị trí](images/cer-requirements.jpg)

- **Đường dẫn:** Bằng cấp, chứng chỉ → Yêu cầu theo vị trí
- **Quyền:** `CER.PositionRequirement.Manage` (Quản lý yêu cầu chứng chỉ theo vị trí) để tạo phiên bản; xem được với `CER.EmployeeCredential.Read`.
- **Làm gì được:** chọn **Vị trí** (chức danh) để xem các phiên bản yêu cầu: **Phiên bản**, **Hiệu lực từ**, **Hiệu lực đến**, các **Loại bằng cấp** bắt buộc.
- **Các bước tạo yêu cầu:**
  1. Chọn **Vị trí** → **Phiên bản yêu cầu mới**.
  2. Chọn một hoặc nhiều **Loại bằng cấp** bắt buộc và **Hiệu lực từ** → OK.
  3. Phiên bản mới tự kết thúc phiên bản đang áp dụng; phiên bản cũ vẫn giữ để tra cứu quá khứ.

### Ma trận năng lực

![Ma trận năng lực](images/cer-competency.jpg)

- **Đường dẫn:** Bằng cấp, chứng chỉ → Ma trận năng lực
- **Quyền:** `CER.Report.Read` (Xem báo cáo năng lực).
- **Làm gì được:** chọn **Tại ngày** và (tùy chọn) **Phòng ban**. Đầu trang hiện số **Đáp ứng** / **Chưa đáp ứng** và dòng **Căn cứ** giải thích cách tính. Mỗi dòng là một phân công còn hiệu lực: **Mã**, **Nhân viên**, **Vị trí** (ghi "(kiêm nhiệm)" nếu không phải phân công chính), **Đáp ứng** (Có/Không), và một cột cho mỗi loại bằng cấp được yêu cầu. Rê chuột vào ô để xem ngày hết hạn.
- **Ý nghĩa các ô:** ô hiển thị mã tình trạng: **Met** = đáp ứng (đã xác minh, còn hạn); **Not_Verified** = có hồ sơ còn hạn nhưng chưa xác minh; **Hết hạn** = có hồ sơ đã xác minh nhưng hết hạn tại ngày xem; **Từ chối** = hồ sơ bị từ chối; **Missing** = chưa có hồ sơ.

## Quy tắc cần nhớ

- Loại có thời hạn thì hồ sơ bắt buộc có ngày hết hạn; chỉ loại cho phép mới khai "Không thời hạn" (FR-CER-001).
- Hồ sơ đã nộp xác minh không sửa; nếu sai, người xác minh từ chối và lập hồ sơ mới (FR-CER-002).
- Không tự xác minh hồ sơ do mình lập hoặc hồ sơ của chính mình; mỗi lần xác minh ghi người kiểm tra, ngày, căn cứ, kết luận (FR-CER-003).
- Yêu cầu theo vị trí có phiên bản; phiên bản mới phải bắt đầu sau phiên bản trước và có ít nhất một loại (FR-CER-004).
- Gia hạn tạo hồ sơ mới liên kết kỳ trước, không ghi đè; chỉ gia hạn hồ sơ đã xác minh và mỗi hồ sơ chỉ gia hạn một lần (FR-CER-005).
- Chỉ hồ sơ đã xác minh và còn hiệu lực mới tính đáp ứng; chứng chỉ ghi nhận từ khóa đào tạo cũng phải xác minh, không tự đạt (BR-CER-01, AC06).
- Người kiêm nhiệm được đánh giá riêng theo từng vị trí và tại ngày tham chiếu; vị trí chưa có yêu cầu được coi là đáp ứng (SQ09).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Loại chứng chỉ có thời hạn: bắt buộc ngày hết hạn… (FR-CER-001) | Bỏ trống Hiệu lực đến hoặc tích Không thời hạn | Nhập ngày hết hạn |
| Hồ sơ không thời hạn thì không ghi ngày hết hạn. | Vừa tích Không thời hạn vừa nhập ngày | Bỏ một trong hai |
| Hồ sơ đã nộp xác minh: không sửa… | Sửa hồ sơ Chờ xử lý | Nhờ người xác minh từ chối, lập hồ sơ mới |
| Không tự xác minh hồ sơ do mình lập hoặc hồ sơ của chính mình (FR-CER-003). | Tự xác minh | Nhờ người khác có quyền xác minh |
| Hồ sơ chưa nộp xác minh. | Xác minh hồ sơ còn Nháp | Chủ hồ sơ bấm **Nộp xác minh** trước |
| Chỉ gia hạn hồ sơ đã xác minh. / Hồ sơ đã có bản gia hạn (FR-CER-005). | Gia hạn sai hồ sơ | Gia hạn từ bản mới nhất đã xác minh |
| Loại chứng chỉ đã ngừng sử dụng. | Chọn loại đã ngừng | Chọn loại khác hoặc kích hoạt lại |
| Phiên bản yêu cầu mới phải bắt đầu sau ngày bắt đầu của phiên bản trước (FR-CER-004). | Ngày hiệu lực lùi | Chọn ngày sau |
| Phiên bản yêu cầu cần ít nhất một loại chứng chỉ. | Không chọn loại | Chọn ít nhất một loại |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại | Bấm **Tải lại**, mở lại hồ sơ và sửa |
