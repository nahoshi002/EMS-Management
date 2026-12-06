# 13. Đào tạo (TRN)

> **Dành cho:** phòng Tổ chức cán bộ / bộ phận đào tạo, trưởng khoa phòng (đề xuất nhu cầu), lãnh đạo duyệt cử đi học. **Menu:** Đào tạo. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Đào tạo quản lý toàn bộ vòng đào tạo của nhân viên: **đề xuất nhu cầu đào tạo**, lập **khóa học** (lịch, dự toán, giảng viên, chứng chỉ cấp), **ghi danh** và trình duyệt cử đi học, ghi **kết quả** (tham gia, hoàn thành, đạt) và **ghi nhận chứng chỉ** sang phân hệ Bằng cấp, chứng chỉ. Với người được cử đi học có cam kết phục vụ, phân hệ quản lý **cam kết đào tạo** và **khoản hoàn trả (bồi hoàn)** khi nghỉ việc trước hạn. Báo cáo tổng hợp số học viên và chi phí theo kỳ.

Menu gồm 4 mục: **Khóa học**, **Nhu cầu đào tạo**, **Cam kết đào tạo**, **Báo cáo đào tạo**.

## Các màn hình

### Khóa học

![Danh sách khóa học](images/trn-courses.jpg)

- **Đường dẫn:** Đào tạo → Khóa học
- **Quyền:** `TRN.TrainingCourse.Read` (Xem khóa đào tạo) để xem; `TRN.TrainingCourse.Manage` (Quản lý khóa đào tạo) để tạo, sửa, bắt đầu, hoàn thành, hủy; `TRN.TrainingCourse.Submit` (Trình duyệt đào tạo) để trình khóa học và danh sách cử đi học; `TRN.TrainingEnrollment.Manage` (Quản lý học viên) để ghi danh, rút tên, ghi kết quả và chứng chỉ.
- **Làm gì được:** xem danh sách với cột **Mã**, **Tên**, **Bắt đầu**, **Kết thúc**, **Dự toán**, **Trạng thái**; lọc theo trạng thái; bấm **Chi tiết** để mở khóa học. Trong chi tiết có thẻ **Học viên** và **Nhu cầu đào tạo** (các đề nghị đã gắn vào khóa).

**Các bước – Tạo và trình duyệt khóa học**

1. Bấm **Thêm mới**.
2. Nhập **Mã** (không đổi được sau khi lưu), **Tên**, khoảng **Bắt đầu – Kết thúc** (ngày giờ; kết thúc phải sau bắt đầu).
3. Nhập **Dự toán** và **Tiền tệ** (mã 3 chữ cái, mặc định VND), **Giảng viên**, **Địa điểm**, chọn **Chứng chỉ cấp** nếu khóa cấp chứng chỉ → **Lưu**.
4. Mở **Chi tiết**, ở thẻ **Học viên** bấm **Ghi danh** để thêm từng nhân viên (xem bên dưới).
5. Bấm **Trình duyệt** → xác nhận. Khóa học và danh sách học viên được chuyển vào quy trình duyệt; người duyệt thấy trong **Việc cần duyệt**. Khóa chuyển **Chờ duyệt**.
6. Khi được duyệt, khóa chuyển **Đã duyệt**, các học viên được duyệt cử đi học.

**Các bước – Tổ chức và kết thúc khóa**

1. Đến ngày học, mở khóa **Đã duyệt** và bấm **Bắt đầu** → **Đang thực hiện**.
2. Ghi kết quả cho từng học viên (xem bên dưới).
3. Bấm **Hoàn thành**, nhập **Chi phí thực tế** → khóa chuyển **Hoàn tất**.
4. Muốn hủy khóa chưa kết thúc: bấm **Hủy** và nhập lý do.

> Sửa khóa học được khi khóa ở **Nháp** hoặc **Đã duyệt**. Với khóa đã duyệt, nếu **tăng dự toán quá ngưỡng** thì khóa quay về **Nháp** và phải trình duyệt lại (FR-TRN-002).

**Các bước – Ghi danh học viên**

1. Trong thẻ **Học viên**, bấm **Ghi danh**, chọn nhân viên → **Lưu**.
2. Nếu nhân viên trùng giờ với khóa khác, hệ thống vẫn lưu nhưng hiện **Cảnh báo** (vd "Trùng lịch với khóa …"). Một nhân viên không ghi danh hai lần vào cùng khóa.
3. Học viên thêm **sau khi** khóa đã duyệt có **Trạng thái ghi danh** "Chờ xử lý": bấm **Trình duyệt** trên dòng đó để duyệt cử đi học.
4. Muốn bỏ một học viên: bấm **Rút tên** và nhập lý do (không xóa dữ liệu).

**Các bước – Ghi kết quả và chứng chỉ**

1. Khi khóa **Đang thực hiện** hoặc **Hoàn tất**, bấm **Ghi kết quả** trên dòng học viên.
2. Chọn **Tham gia** (Có mặt / Một phần / Vắng), **Hoàn thành** (Hoàn thành / Chưa hoàn thành), **Đánh giá** (Đạt / Không đạt) và **Ghi chú đánh giá** → **Lưu**.
3. Với học viên **Đạt** của khóa có chứng chỉ cấp, bấm **Ghi nhận chứng chỉ**, nhập **Số**, **Nơi cấp**, **Hiệu lực từ**, **Hiệu lực đến** (hoặc tích **Không thời hạn**), chọn **Văn bản đính kèm** nếu có → **Lưu**.
4. Hồ sơ chứng chỉ được tạo ở phân hệ Bằng cấp, chứng chỉ ở trạng thái **chờ xác minh** – hoàn thành khóa không tự thành chứng chỉ hợp lệ (AC06).

- **Trạng thái khóa học:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Đang lập kế hoạch; sửa và ghi danh được. |
| **Chờ duyệt** | Đã trình, đang trong quy trình duyệt; không sửa. |
| **Đã duyệt** | Được phép tổ chức; có thể sửa (tăng dự toán quá ngưỡng phải duyệt lại), bắt đầu. |
| **Đang thực hiện** | Đang học; ghi kết quả. |
| **Hoàn tất** | Đã kết thúc, có chi phí thực tế. |
| **Đã hủy** | Không tổ chức nữa. |

- **Trạng thái ghi danh:** **Chờ xử lý** (chưa duyệt cử đi học), **Đã duyệt** (được cử đi học), **Đã rút** (rút tên hoặc không được duyệt – lý do hiện dưới trạng thái, vd "Không được duyệt cử đi học").

### Nhu cầu đào tạo

![Nhu cầu đào tạo](images/trn-needs.jpg)

- **Đường dẫn:** Đào tạo → Nhu cầu đào tạo
- **Quyền:** `TRN.TrainingNeed.Read` (Xem nhu cầu đào tạo) để xem; `TRN.TrainingNeed.Create` (Đề xuất nhu cầu đào tạo) để lập đề nghị; `TRN.TrainingNeed.Manage` (Xử lý nhu cầu đào tạo) để gắn khóa học, đóng, từ chối.
- **Làm gì được:** xem cột **Mục tiêu**, **Đối tượng**, **Lý do**, **Khóa học**, **Trạng thái**, **Tạo lúc**; lọc theo trạng thái.

**Các bước – Lập đề nghị đào tạo**

1. Bấm **Đề nghị đào tạo**.
2. Nhập **Mục tiêu** và **Lý do** (bắt buộc).
3. Chọn **đúng một đối tượng**: một **nhân viên** hoặc một **chức danh/vị trí**; có thể chọn thêm loại chứng chỉ cần đạt → **Lưu**.

**Các bước – Xử lý đề nghị** (người có quyền xử lý)

1. Với đề nghị **Mở** hoặc **Đã lên kế hoạch**, bấm **Gắn khóa học** và chọn khóa đáp ứng → đề nghị chuyển **Đã lên kế hoạch**.
2. Hoặc bấm **Đóng** (đã đáp ứng xong) hay **Từ chối**, nhập lý do.

- **Trạng thái:** **Mở**, **Đã lên kế hoạch**, **Đã đóng**, **Từ chối**.

### Cam kết đào tạo

![Cam kết đào tạo](images/trn-commitments.jpg)

- **Đường dẫn:** Đào tạo → Cam kết đào tạo
- **Quyền:** `TRN.TrainingCommitment.Read` (Xem cam kết đào tạo) để xem; `TRN.TrainingCommitment.Manage` (Quản lý cam kết đào tạo) để lập, cho hiệu lực, miễn; điều chỉnh, trình, thu hoặc miễn khoản hoàn trả.
- **Làm gì được:** xem cột **Nhân viên**, **Khóa học**, **Số tháng phục vụ**, **Số tiền cam kết**, **Thời gian nghĩa vụ**, **Trạng thái**; lọc theo trạng thái và nhân viên. Dòng có khoản hoàn trả hiển thị thêm khung **Khoản hoàn trả**.

**Các bước – Lập và cho hiệu lực cam kết**

1. Bấm **Lập cam kết**.
2. Chọn **Khóa học**, rồi chọn **Học viên** (chỉ học viên đã được duyệt cử đi học).
3. Hệ thống hiện **Gợi ý** số tiền (chi phí thực tế ÷ số học viên tham gia) và ngày bắt đầu nghĩa vụ. Gợi ý **không tự áp**: bấm **Dùng gợi ý** nếu muốn lấy.
4. Nhập **Số tháng phục vụ** (1–240), **Số tiền cam kết**, **Tiền tệ**, **Ngày bắt đầu nghĩa vụ**, chọn **Văn bản cam kết đã ký** (bắt buộc khi cho hiệu lực) → **Lưu**.
5. Bấm **Cho hiệu lực** → cam kết chuyển **Đang hoạt động**.

**Các bước – Khi nhân viên nghỉ việc trước hạn**

1. Khi quyết định nghỉ việc được duyệt, hệ thống tự chuyển cam kết sang **Vi phạm** và lập **Khoản hoàn trả** nháp theo tỷ lệ thời gian còn lại (**Ngày nghỉ việc (căn cứ)**, **Số tính theo tỷ lệ**).
2. Nhân sự kiểm tra; nếu cần bấm **Điều chỉnh** để sửa **Số phải hoàn trả** – nếu khác số tính theo tỷ lệ thì bắt buộc nhập **Lý do điều chỉnh**.
3. Bấm **Trình duyệt** khoản hoàn trả; người duyệt xử lý trong **Việc cần duyệt**. Chỉ khoản **Đã duyệt** mới là khoản phải thu.
4. Khi đã thu tiền: bấm **Ghi nhận đã thu**, nhập **Ngày thu** (không sau hôm nay) và chọn **Chứng từ thu** (văn bản trong phân hệ Văn bản).
5. Nếu được miễn: bấm **Miễn hoàn trả** (khoản bị hủy, cam kết chuyển **Được miễn**).

- **Trạng thái cam kết:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Đang lập; sửa được. |
| **Đang hoạt động** | Đã có văn bản ký, đang trong thời gian nghĩa vụ. |
| **Đã hoàn thành nghĩa vụ** | Hết thời gian cam kết, hệ thống tự cập nhật. |
| **Vi phạm** | Nghỉ việc trước hạn; có khoản hoàn trả. |
| **Được miễn** | Được miễn cam kết hoặc miễn hoàn trả (có lý do). |

- **Trạng thái khoản hoàn trả:** **Nháp**, **Chờ duyệt**, **Đã duyệt**, **Đã thu**, **Đã hủy**.
- Nút **Miễn cam kết** dùng được cho cam kết **Nháp**, **Đang hoạt động**, hoặc **Vi phạm** còn khoản hoàn trả nháp (khoản nháp sẽ bị hủy cùng lý do).

### Báo cáo đào tạo

![Báo cáo đào tạo](images/trn-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Đào tạo
- **Quyền:** `TRN.Report.Read` (Xem báo cáo đào tạo).
- **Làm gì được:** chọn **Khoảng thời gian**, xem các chỉ số **Ghi danh**, **Tham gia**, **Hoàn thành**, **Đạt**, **Chứng chỉ ghi nhận**, **Nhu cầu đang mở**; bảng khóa học theo trạng thái; bảng **Chi phí theo tiền tệ** (Dự toán, Chi phí thực tế).
- Báo cáo tính các khóa **bắt đầu trong kỳ**, không tính ghi danh đã rút tên. Chi phí tính riêng từng tiền tệ, không quy đổi, không gồm khóa đã hủy. Chứng chỉ ghi nhận vẫn còn phải xác minh ở phân hệ Bằng cấp, chứng chỉ.

## Quy tắc cần nhớ

- Tham gia, hoàn thành, đạt và có chứng chỉ hợp lệ là **các kết quả riêng**: chỉ ghi hoàn thành khi đã tham gia; chỉ đánh giá đạt/không đạt khi đã hoàn thành (BR-CER-01, CL02).
- Hoàn thành khóa học **không tự** tạo chứng chỉ hợp lệ; hồ sơ chứng chỉ phải được xác minh ở CER (AC06, FR-TRN-005).
- Chỉ ghi nhận chứng chỉ cho học viên **Đạt** và khóa có **Chứng chỉ cấp** (FR-TRN-005).
- Một nhân viên chỉ ghi danh một lần trong cùng khóa; trùng giờ với khóa khác chỉ cảnh báo (FR-TRN-003).
- Khóa học và danh sách cử đi học phải qua quy trình duyệt; tăng dự toán quá ngưỡng sau khi duyệt phải duyệt lại (FR-TRN-002, BR-WF-01).
- Đề nghị đào tạo có đúng một đối tượng: nhân viên hoặc vị trí (FR-TRN-001).
- Cam kết chỉ lập cho ghi danh đã được duyệt; muốn hiệu lực phải có văn bản cam kết đã ký. Mỗi ghi danh một cam kết (FR-TRN-006).
- Khoản hoàn trả do hệ thống lập là **nháp**; chỉ khoản đã duyệt mới là khoản phải thu; ghi nhận đã thu phải có chứng từ (FR-TRN-006, chốt 2026-11-13).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Nhân viên đã ghi danh khóa học này (FR-TRN-003). | Ghi danh trùng. | Kiểm tra danh sách học viên. |
| Khóa học đã kết thúc hoặc đã hủy: không ghi danh. | Ghi danh vào khóa đã đóng. | Chọn khóa khác. |
| Khóa học đang chờ duyệt, đang diễn ra hoặc đã kết thúc: không sửa kế hoạch. | Sửa khóa không ở Nháp/Đã duyệt. | Chờ kết quả duyệt; khóa đã chạy thì không sửa. |
| Thời điểm kết thúc phải sau thời điểm bắt đầu. | Chọn sai lịch. | Sửa lại khoảng thời gian. |
| Dự toán/chi phí phải kèm mã tiền tệ 3 chữ cái. | Bỏ trống/nhập sai tiền tệ. | Nhập VND, USD… |
| Chỉ ghi hoàn thành khi học viên đã tham gia… / Chỉ đánh giá đạt/không đạt khi học viên đã hoàn thành… | Ghi kết quả không đúng thứ tự. | Ghi **Tham gia** trước, rồi **Hoàn thành**, rồi **Đánh giá**. |
| Chỉ ghi nhận chứng chỉ cho học viên đạt yêu cầu (FR-TRN-005). | Học viên chưa Đạt. | Ghi kết quả Đạt trước. |
| Khóa học không cấp loại chứng chỉ nào. | Khóa chưa chọn **Chứng chỉ cấp**. | Sửa khóa (nếu còn sửa được) hoặc lập hồ sơ chứng chỉ trực tiếp ở CER. |
| Ghi danh không ở trạng thái chờ duyệt. / Ghi danh đã rút tên. | Trình/rút tên lại một ghi danh đã xử lý. | Tải lại danh sách. |
| Đề nghị có đúng một đối tượng: nhân viên hoặc vị trí (FR-TRN-001). | Chọn cả hai hoặc không chọn. | Chỉ chọn nhân viên **hoặc** vị trí. |
| Đề nghị đã đóng. | Xử lý đề nghị đã đóng/từ chối. | Lập đề nghị mới nếu cần. |
| Chỉ lập cam kết cho ghi danh đã được duyệt cử đi học. / Ghi danh đã có cam kết. | Học viên chưa duyệt hoặc đã có cam kết. | Duyệt cử đi học trước; mở cam kết sẵn có. |
| Cam kết hiệu lực cần văn bản cam kết đã ký (DOC). | Chưa chọn văn bản ký. | Sửa cam kết, chọn **Văn bản cam kết đã ký**. |
| Số tiền khác số tính theo tỷ lệ: ghi lý do điều chỉnh. | Điều chỉnh không có lý do. | Nhập **Lý do điều chỉnh**. |
| Ghi nhận đã thu cần chứng từ (DOC). / Ngày thu không được sau hôm nay. | Thiếu chứng từ hoặc ngày sai. | Chọn chứng từ, sửa ngày thu. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại. | Bấm **Tải lại**, kiểm tra rồi thao tác lại. |
