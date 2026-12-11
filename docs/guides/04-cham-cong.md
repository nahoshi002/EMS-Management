# 04. Chấm công (TIME)

> **Dành cho:** Nhân viên (đơn nghỉ, đổi ca), trưởng khoa / điều dưỡng trưởng (phân ca, duyệt), bộ phận chấm công – tiền lương, quản trị thiết bị chấm công. **Menu:** Chấm công. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Chấm công ghi nhận ai làm ca nào và thực tế có mặt bao nhiêu giờ. Dữ liệu đầu vào là **ca làm việc**, **lịch phân ca** (lập tay hoặc qua **bảng phân ca** tháng của khoa), và **lượt chấm công gốc** từ máy chấm công trong mạng LAN, app điện thoại có GPS hoặc tệp nhập. Hệ thống ghép lượt với ca để tính **bảng công** ngày; sai lệch được sửa bằng **giải trình** có duyệt. Nhân viên lập **đơn nghỉ** theo quỹ phép và đề nghị **đổi ca / nhờ làm thay**. Cuối tháng, **kỳ công** được tính lại và khóa để chuyển sang Tiền lương.

## Các màn hình

### Bảng công

![Bảng công](images/time-attendance.jpg)

- **Đường dẫn:** Chấm công → Bảng công
- **Quyền:** `TIME.Attendance.Read` (Xem bảng công) để xem; `TIME.Attendance.Create` (Ghi công thủ công); `TIME.Attendance.Update` (Sửa công thủ công); `TIME.Attendance.Submit` (Trình duyệt công thủ công); `TIME.AttendanceAdjustment.Create` (Đề nghị điều chỉnh công); `TIME.AttendanceAdjustment.Submit` (Trình điều chỉnh công).
- **Làm gì được:** lọc theo **Kỳ công**, nhân viên, khoảng ngày, **Trạng thái**; cột **Ngày công**, **Nhân viên**, **Ca**, **Giờ vào**, **Giờ ra**
  (biểu tượng cho biết nguồn: máy chấm công / app / nhập tệp; chữ đỏ khi đi muộn / về sớm; **Thiếu** khi không có lượt; lượt sang ngày sau hiện kèm ngày),
  **Muộn / sớm** (số phút), **Giờ công**, **Làm thêm đã duyệt**, **Kỳ công**, **Nguồn số liệu**, **Trạng thái**. Bấm **Chi tiết** để xem **Bộ quy tắc**, **Ngoài ca (phút)**, **Đi muộn (phút)**, **Về sớm (phút)**, lượt chấm và danh sách **Giải trình**.
- **Lưới theo kỳ** (2026-12-11): bấm **Lưới theo kỳ** ở đầu trang (trình duyệt nhớ lựa chọn), chọn **Kỳ công** (mặc định kỳ đầu danh sách), lọc
  **Khoa / phòng** (nhân viên có đơn vị công tác chính là khoa đó vào ngày đầu hoặc ngày cuối kỳ – trưởng khoa xem nhanh cả khoa), tìm theo mã/tên nhân viên. Mỗi dòng một nhân viên (sắp theo mã), mỗi cột một ngày của kỳ (thứ bảy, chủ nhật tô nền nhạt). Ô ghi ký hiệu:

| Ký hiệu | Ý nghĩa |
| --- | --- |
| ✓ | Đủ công |
| M | Muộn / về sớm |
| T | Thiếu lượt |
| V | Vắng |
| P | Nghỉ phép |
| NT | Công nhập tay |

  Rê chuột vào ô để xem ca, giờ vào → giờ ra, giờ công, số phút muộn/sớm; ô có viền nét đứt là công đang chờ duyệt; bấm ô để mở **Chi tiết** ngày công.
  Cuối dòng là tổng **Giờ công**, **Làm thêm** đã duyệt và số ngày theo từng ký hiệu. Ô trống = ngày không có ca.
  Nút **Tải Excel** / **Tải PDF** tải đúng lưới đang xem (cùng kỳ, khoa/phòng, từ khóa; lấy đủ mọi trang): mỗi dòng một nhân viên, mỗi cột một ngày,
  cuối dòng tổng giờ và số ngày theo ký hiệu; PDF theo thể thức báo cáo (khổ ngang, khối ký). Trong tệp, ngày đủ công ghi **X** (phông chữ văn bản
  hành chính không có dấu ✓), các ký hiệu khác giữ nguyên. Mỗi lần tải được ghi nhật ký truy cập. Bệnh viện có mẫu bảng công riêng thì gửi để chỉnh.
- **Số liệu lấy từ đâu** (2026-12-10). Lượt chấm có thể đến từ nhiều nguồn; màn hình ghi rõ từng nguồn:

| Nguồn số liệu (cột trong danh sách) | Ý nghĩa |
| --- | --- |
| Tính từ lượt chấm | Hệ thống tự tính từ các lượt chấm gốc ghép vào ca |
| Nhập tay | Công nhập tay, không có lượt chấm, cần trình xác nhận |
| Lượt chấm + giải trình | Tính từ lượt chấm, rồi áp giải trình đã duyệt |

  Trong **Chi tiết**:
  - **Ca làm**: mã, tên ca, giờ vào – ra theo ca, phút nghỉ và **khoảng nhận lượt chấm** (lượt ngoài khoảng này không được xét cho ngày đó).
  - **Lượt chấm của ngày công**: mọi lượt gốc trong khoảng nhận lượt, mỗi lượt ghi **Loại nguồn** – **Máy chấm công** (tên máy và số serial), **App điện thoại**, **Nhập tệp / tích hợp** (mã nguồn khi nhập) – và **Được tính** hoặc **Không tính (thuộc ca khác)** khi lượt đó gần một ca khác hơn. Cột **Vai trò** chỉ lượt dùng làm **Giờ vào** (lượt được tính sớm nhất) và **Giờ ra** (muộn nhất); lượt giữa ca chỉ để đối chiếu.
  - **Lượt chấm trên app chưa được tính** (khung vàng): lượt chấm bằng điện thoại đang **chờ duyệt** (ngoài vùng, không khớp khuôn mặt…) hoặc **đã loại**. Lượt chờ duyệt chỉ được tính sau khi được chấp nhận ở **Chấm công điện thoại**, rồi tính lại kỳ công.
- **Các bước ghi công nhập tay** (ngày không có lượt máy, vd đi công tác):
  1. Bấm **Công nhập tay**, chọn nhân viên, **Ngày công**, nhập **Phút công** (0–1440) → OK. Bản ghi ở trạng thái **Nháp**.
  2. Mở **Chi tiết** → **Trình duyệt**. Duyệt ở **Việc cần duyệt**.
- **Các bước giải trình / đề nghị điều chỉnh:**
  1. Mở **Chi tiết** ngày công → **Giải trình / đề nghị điều chỉnh**.
  2. Nhập **Lý do** (bắt buộc) và ít nhất một giá trị đề nghị: **Phút công**, **Làm thêm đã duyệt (phút)** hoặc **Trạng thái đề nghị** → OK.
  3. Ở bảng Giải trình, bấm **Trình duyệt**. Công chỉ đổi sau khi được duyệt.
- **Trạng thái ngày công:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Công nhập tay chưa trình xác nhận |
| Chờ duyệt | Công nhập tay đã trình, đang chờ xác nhận |
| Đủ công | Có đủ lượt vào/ra đúng ca |
| Muộn/sớm | Đi muộn hoặc về sớm |
| Thiếu lượt | Thiếu lượt vào hoặc ra |
| Vắng | Có ca nhưng không có lượt |
| Nghỉ phép | Ngày nghỉ theo đơn đã duyệt |

Giải trình: **Nháp**, **Chờ duyệt**, **Đã duyệt**, **Từ chối**, **Đã hủy**. Hồ sơ đã trình vẫn là Nháp trên máy chủ cho tới khi duyệt xong; màn hình hiện **Chờ duyệt** và ẩn nút **Trình duyệt** (không trình lại được khi quy trình đang chạy). Vẫn sửa được – nhưng duyệt gắn với phiên bản lúc trình, nên sửa sau khi trình thì kết quả duyệt không còn áp dụng (BR-WF-01).

### Đơn nghỉ

![Đơn nghỉ](images/time-leaves.jpg)

- **Đường dẫn:** Chấm công → Đơn nghỉ
- **Quyền:** `TIME.LeaveRequest.Read` (Xem đơn nghỉ phép); `TIME.LeaveRequest.Create` (Lập đơn nghỉ phép); `TIME.LeaveRequest.Submit` (Trình đơn nghỉ phép); `TIME.LeaveRequest.Cancel` (Hủy đơn nghỉ phép).
- **Làm gì được:** thẻ **Đơn nghỉ** (lọc nhân viên, **Trạng thái**) và thẻ **Quỹ phép** (chọn nhân viên, **Năm** → xem **Loại nghỉ**, **Định mức**, **Đã dùng**, **Đang chờ**, **Còn lại**).
- **Các bước lập đơn:**
  1. Bấm **Thêm mới**, chọn nhân viên, **Loại nghỉ** (vd Annual = phép năm, Sick = ốm, Unpaid = không lương – theo cấu hình), khoảng **Bắt đầu – Kết thúc** (ngày giờ), **Lý do** → OK.
  2. Bấm **Trình duyệt** → **Xác nhận**. Người duyệt nhận việc ở **Việc cần duyệt**.
- **Hủy đơn:** bấm **Hủy**. Đơn nháp hủy ngay; đơn đã duyệt sẽ được trình hủy qua quy trình ("Đã trình hủy đơn – chờ duyệt."), duyệt xong mới hoàn quỹ phép.
- **Trạng thái:** **Nháp** (chưa trình), **Chờ duyệt** (đã trình), **Đã duyệt**, **Từ chối**, **Đã hủy**; đơn đã duyệt đang xin hủy có thêm nhãn **Chờ duyệt hủy**. Bộ lọc trạng thái có cả **Chờ duyệt**; lọc **Nháp** chỉ ra đơn chưa trình.

### Lịch làm việc

![Lịch làm việc](images/time-schedule.jpg)

- **Đường dẫn:** Chấm công → Lịch làm việc
- **Quyền:** `TIME.ShiftAssignment.Read` (Xem lịch phân ca); `TIME.ShiftAssignment.Manage` (Phân ca trực tiếp – ngoài bảng phân ca tháng).
- **Làm gì được:** màn có hai thẻ (2026-12-11).
  - **Phân ca theo ngày:** xem ca đã phân theo nhân viên và khoảng ngày (mặc định tuần này); cột **Loại ca** cho biết ca làm, ca trực hay ca làm thêm.
  - **Lịch cố định:** gán một mẫu ca theo tuần cho nhân viên hoặc cả khoa/phòng để hệ thống tự sinh phân ca.
- **Các bước phân ca trực tiếp:** thẻ **Phân ca theo ngày** → bấm **Phân ca** → chọn nhiều **Nhân viên**, **Ca**, **Từ ngày – đến ngày (gồm hai đầu)** → OK. Hủy ca bằng nút **Hủy** ở dòng.
- **Ca làm thêm / trực bổ sung:** mỗi ngày một **ca chính**, cộng thêm bao nhiêu ca làm thêm/trực cũng được miễn là **không chồng giờ** (kể cả ca trực qua đêm sang hôm sau). Phân như ca thường bằng nút **Phân ca**, không cần duyệt. Loại ca (Ca làm / Ca trực / Ca làm thêm) đặt ở **Lịch trực khoa → Cấu hình ca**.
- **Các bước gán lịch cố định:** thẻ **Lịch cố định** → **Gán lịch cố định** → chọn **Chọn nhân viên** (nhiều người) hoặc **Cả khoa/phòng** → **Mẫu ca theo tuần** (ngày 1 của mẫu là thứ Hai; mẫu tạo ở Lịch trực khoa → Mẫu xoay ca) → **Áp dụng từ ngày**, **Đến hết ngày** (trống = không thời hạn) → Lưu.
  - Hệ thống sinh phân ca tới 92 ngày tới, và sinh tiếp trước mỗi lần **Tính công**.
  - Không ghi đè ngày đã có ca chính, không tạo lại ca đã hủy tay, bỏ qua ngày lễ trong cấu hình và ngày thuộc kỳ công đã khóa.
  - Mỗi người chỉ có một lịch cố định trong cùng khoảng hiệu lực; muốn đổi thì **Kết thúc** lịch cũ (chọn ngày áp dụng cuối) rồi gán lịch mới. Kết thúc không hủy phân ca đã sinh.
  - **Sinh phân ca:** sinh lại theo lịch cho một khoảng ngày (tối đa 92 ngày), theo bộ lọc nhân viên / khoa đang chọn.
- **Trạng thái:** phân ca **Đã lên kế hoạch**, **Đã hủy**; lịch cố định **Đang áp dụng**, **Đã kết thúc**.

### Kỳ công

![Kỳ công](images/time-periods.jpg)

- **Đường dẫn:** Chấm công → Kỳ công
- **Quyền:** `TIME.AttendancePeriod.Read` (Xem kỳ công); `TIME.AttendancePeriod.Manage` (Quản lý kỳ công – tạo, tính công); `TIME.AttendancePeriod.Close` (Chốt kỳ công); `TIME.AttendancePeriod.Unlock` (Mở khóa kỳ công); `TIME.Attendance.Report` (Xem báo cáo chấm công) để **Tải CSV**.
- **Các bước:**
  1. **Thêm mới**: nhập **Mã** (vd 2026-11) và **Từ ngày – đến ngày** → OK.
  2. **Tính công**: để trống nhân viên để tính lại cả kỳ, hoặc chọn một người. Kết quả báo "Tạo mới x, tính lại y, bỏ qua z."
  3. **Khóa kỳ** → **Xác nhận**. Máy chủ kiểm tra không còn giải trình, đơn nghỉ, công nhập tay chưa xử lý.
  4. Nếu cần sửa sau khi khóa: **Mở khóa** (nhập lý do) – hệ thống tạo **phiên bản** kỳ mới, bản cũ giữ để đối chiếu.
- **Trạng thái:** **Mở**, **Đã khóa**, **Đã thay thế** (phiên bản cũ sau khi mở khóa).

### Ca làm việc

![Ca làm việc](images/time-shifts.jpg)

- **Đường dẫn:** Chấm công → Ca làm việc
- **Quyền:** `TIME.WorkShift.Read` (Xem danh mục ca làm việc); `TIME.WorkShift.Manage` (Quản lý ca làm việc).
- **Các bước thêm ca:** **Thêm mới** → **Mã**, **Tên**, **Giờ vào**, **Giờ ra**, **Nghỉ giữa ca (phút)**, tích **Qua đêm** nếu ca kết thúc sáng hôm sau (vd ca đêm 19:00 → 07:00, ca trực 24 giờ 07:00 → 07:00) → **Lưu**.
- **Lưu ý:** ca đã phân cho nhân viên chỉ đổi được tên; muốn đổi giờ hãy tạo mã ca mới (BR-TIME-01).

### Lượt chấm công gốc

![Lượt chấm công gốc](images/time-raw.jpg)

- **Đường dẫn:** Chấm công → Lượt chấm công gốc
- **Quyền:** `TIME.AttendanceRaw.Read` (Xem dữ liệu chấm công gốc). Nhập tệp CSV lượt chấm làm ở menu nhập dữ liệu của SYS với quyền `TIME.AttendanceRaw.Import` (Nhập dữ liệu chấm công).
- **Làm gì được:** chọn nhân viên và khoảng thời gian (mặc định 7 ngày) để xem **Thời điểm**, **Loại nguồn** (Máy chấm công / App điện thoại / Nhập tệp – tích hợp), **Nguồn** (số serial máy hoặc mã nguồn nhập), ID sự kiện, **Tạo lúc**; lọc theo **Loại nguồn**. Dữ liệu chỉ xem, không sửa, không xóa.

### Phân ca

![Bảng phân ca](images/time-rosters.jpg)

- **Đường dẫn:** Chấm công → Phân ca
- **Quyền:** `TIME.Roster.Read` (Xem bảng phân ca); `TIME.Roster.Manage` (Lập bảng phân ca – kể cả định biên, mẫu xoay ca, thuộc tính ca); `TIME.Roster.Submit` (Trình duyệt bảng phân ca).
- **Thẻ Bảng phân ca – các bước:**
  1. Bấm **Lập bảng phân ca** → chọn **Khoa / phòng**, **Kỳ** (tối đa 62 ngày, thường một tháng) → OK; bảng mở ra dạng lưới nhân viên × ngày.
  2. Xếp ca: chọn mã ca trong từng ô, hoặc **Xếp tự động** (theo định biên, giữ ô có sẵn), hoặc **Trải mẫu xoay ca** (chọn **Mẫu**, nhân viên, **Ngày bắt đầu chu kỳ**, **Độ lệch (ngày)**, **So le từng người**, **Ghi đè ô đã có**).
  3. Xem cảnh báo: khung đỏ "… vi phạm ràng buộc (nghỉ giữa ca, trùng ca, nghỉ phép) – sửa trước khi trình"; khung vàng "… ca thiếu định biên" (ngày tô đỏ ở tiêu đề cột). Ô xám nghiêng là ca phân ngoài bảng; dấu * là xếp tự động; cột **Số ca** đếm ca/đêm/trực.
  4. Bấm **Trình duyệt**. Duyệt xong bảng được **Đã phát hành** và ghi thành lịch làm việc.
  5. Sửa bảng đã công bố: dùng đổi ca có duyệt, hoặc **Lập phiên bản mới** (nhập lý do). Bảng nháp có thể **Hủy**.
- **Thẻ Định biên:** chọn khoa → **Thêm định biên**: **Ca**, **Chức danh** (hoặc Bất kỳ), **Tối thiểu** (1–500 người), **Thứ áp dụng** (1 = thứ Hai … 7 = Chủ nhật, vd 1234567).
- **Thẻ Mẫu xoay ca:** **Thêm mẫu** → **Mã**, **Tên**, **Chu kỳ** là các mã ca cách nhau dấu phẩy, "-" là nghỉ (vd S,C,D,- hoặc TR,-,-).
- **Thẻ Thuộc tính ca:** sửa từng ca: **Loại** (Ca làm / Ca trực), **Ca đêm**, **Nghỉ tối thiểu sau ca (phút)** (0 = theo cấu hình chung, mặc định 11 giờ; ca trực 24 giờ thường đặt 1440).
- **Trạng thái bảng:** **Nháp**, **Chờ duyệt**, **Đã phát hành**, **Đã thay thế**, **Đã hủy**.

### Đổi ca / làm thay

![Đổi ca](images/time-swaps.jpg)

- **Đường dẫn:** Chấm công → Đổi ca / làm thay
- **Quyền:** `TIME.ShiftSwap.Create` (Đổi ca / nhờ làm thay) – thẻ **Của tôi**; `TIME.ShiftSwap.Read` (Xem yêu cầu đổi ca) – thẻ **Đề nghị trong khoa**.
- **Các bước:**
  1. Thẻ **Của tôi** → bảng **Ca sắp tới của tôi** → bấm **Đổi / nhờ làm thay** ở ca cần đổi.
  2. Chọn **Hình thức**: **Nhờ làm thay** (đồng nghiệp làm ca của bạn) hoặc **Đổi ca** (chọn thêm **Ca của đồng nghiệp**); chọn **Đồng nghiệp**, nhập **Lý do** → OK.
  3. Đồng nghiệp vào **Đề nghị của tôi** bấm **Đồng ý** hoặc **Từ chối**. Người đề nghị có thể **Hủy** khi đồng nghiệp chưa trả lời.
  4. Đồng nghiệp đồng ý → trưởng khoa duyệt ở **Việc cần duyệt** → lịch làm việc tự cập nhật.
- **Trạng thái:** **Chờ đồng nghiệp**, **Đồng nghiệp từ chối**, **Chờ duyệt**, **Đã duyệt**, **Từ chối**, **Đã hủy**.

### Mẫu khuôn mặt (chấm công khuôn mặt)

![Mẫu khuôn mặt](images/time-face-profiles.jpg)

- **Đường dẫn:** Chấm công → Mẫu khuôn mặt
- **Quyền:** `TIME.Face.Manage` (Quản lý mẫu khuôn mặt – quyền nhạy cảm). Xem ảnh lượt chấm chờ duyệt cần thêm `TIME.Face.ViewSelfie`.
- **Bật chức năng:** Quản trị hệ thống → Cấu hình hệ thống → **Chấm công khuôn mặt**.
  - **Chấm công bằng khuôn mặt:** mặc định Tắt.
  - **Ngưỡng giống:** phần nghìn, mặc định 363.
  - **Bắt buộc thử thách quay đầu:** mặc định Bật.
- **Đăng ký mẫu:** nhân viên tự làm trên app, sau khi đồng ý xử lý dữ liệu khuôn mặt (Nghị định 13/2023).
- **Duyệt mẫu:** lọc **Chờ duyệt** → **Ảnh mẫu** để xem (mỗi lần xem ghi nhật ký) → **Duyệt** hoặc **Từ chối** (bắt buộc lý do).
  - Mẫu mới được duyệt thay mẫu đang dùng.
  - **Thu hồi** (bắt buộc lý do) khi mẫu không còn đúng người. Lần chấm sau của người đó chờ duyệt với lý do "Chưa đăng ký mặt".
  - Không tự duyệt mẫu của chính mình.
- **Chất lượng mẫu:** độ giống thấp nhất giữa các ảnh đăng ký. Nên yêu cầu đăng ký lại nếu thấp hơn khoảng 50%.

### Máy chấm công

![Máy chấm công](images/time-clocks.jpg)

- **Đường dẫn:** Chấm công → Máy chấm công
- **Quyền:** `TIME.TimeClock.Read` (Xem máy chấm công); `TIME.TimeClock.Manage` (Quản lý máy chấm công).
- **Thẻ Máy chấm công:** cột **Số serial (SN)**, **Tên / vị trí đặt**, **Cách kết nối** (**EMS kết nối qua IP** kèm IP:cổng, hoặc **Máy tự đẩy (ADMS)**), **Kết nối** (**Đang kết nối** / **Mất kết nối** / **Ngừng nhận**), **Liên lạc gần nhất**, **Tải lượt gần nhất** (kèm lỗi nếu lần tải hỏng), **Lô dữ liệu gần nhất**, **Lô có lỗi**.
  Lượt chấm từ máy được nhận là **hợp lệ** (chốt 2026-11-23).
  1. Trên máy ZKTeco: cài **IP tĩnh** (Menu → Truyền thông → Ethernet), ghi lại IP; nếu đặt **Mật khẩu kết nối (Comm Key)** thì ghi lại số đó.
  2. **Thêm máy** → **Cách kết nối** = **EMS kết nối qua IP** (mặc định) → nhập **IP tĩnh của máy**, **Cổng** (bỏ trống = 4370), **Mật khẩu kết nối** (nếu có)
     → bấm **Tìm máy**: EMS kết nối máy và hiện số serial, model, firmware, giờ trên máy, số người và số lượt đang lưu, đồng thời điền **Số serial (SN)**.
     Nhập **Tên / vị trí đặt**, **Khoa / phòng**, **Múi giờ đồng hồ máy (phút)** (Việt Nam = 420) → **Lưu**.
  3. EMS tự tải lượt mới định kỳ (mặc định 5 phút; lần đầu lấy 62 ngày gần nhất); bấm **Đồng bộ ngay** để tải ngay. EMS chỉ đọc – không xóa dữ liệu, không
     đổi giờ hay người dùng trên máy. Máy đổi IP mà IP mới trỏ vào máy khác → EMS báo "số serial khác" và không nhận lượt.
  4. Máy đã cấu hình tự đẩy: chọn **Máy tự đẩy (ADMS)**, nhập đúng **Số serial (SN)** (Menu → Thông tin hệ thống → Thông tin thiết bị) và
     **IP / dải IP được phép gửi** (**bắt buộc** từ 2026-12-06 – chống lượt chấm công giả; máy tự đẩy chưa khai địa chỉ sẽ không lưu/bật được và
     không nhận lượt; serial gửi từ địa chỉ khác bị từ chối và ghi cảnh báo trong nhật ký máy chủ); trên máy: Menu → Truyền thông → Cài đặt máy chủ đám
     mây (ADMS), nhập địa chỉ máy chủ EMS.
  5. **Nhật ký đồng bộ**: xem từng lô (**Nhận lúc**, **Số dòng**, **Lượt mới**, **Trùng (bỏ qua)**, **Lỗi**); lọc **Chỉ lô có lỗi**; bấm **Xử lý lại** sau khi đã sửa nguyên nhân.
- **Thẻ Mã chấm công:** **Gán mã chấm công** (chọn nhân viên, nhập **Mã chấm công (PIN)** đúng User ID trên máy); **Thu hồi** khi không dùng. Nhân viên không có mã ở đây thì PIN trên máy được hiểu là mã nhân viên. Trạng thái: **Đang dùng** / **Đã thu hồi**.

### Vùng chấm công

![Vùng chấm công](images/time-geofences.jpg)

- **Đường dẫn:** Chấm công → Vùng chấm công
- **Quyền:** `TIME.Geofence.Read` (Xem vùng chấm công); `TIME.Geofence.Manage` (Quản lý vùng chấm công).
- **Các bước thêm vùng:** **Thêm vùng** → **Mã vùng**, **Tên vùng**, **Vĩ độ**, **Kinh độ**, **Bán kính (m)** (10–5 000, mặc định 200), **Khoa / phòng (thông tin)** → OK. Khi quản trị đã đặt Google Maps API key (Quản trị hệ thống → Cấu hình hệ thống → Bản đồ), biểu mẫu có **bản đồ Google**: nhấp lên bản đồ để đặt tâm vùng, kéo hình tròn để di chuyển, kéo mép để đổi bán kính – ô tọa độ và bán kính tự cập nhật (các vùng khác hiện màu xám để tránh chồng lấn). Đầu trang có bản đồ tổng quan mọi vùng đang dùng. Chưa có key thì vẫn nhập tọa độ bằng tay (mở Google Maps, nhấp chuột phải lên vị trí để lấy tọa độ). Màn **Lượt chấm điện thoại** có **Xem bản đồ** (điểm chấm so với các vùng) và liên kết mở Google Maps; **Ngừng sử dụng** / **Kích hoạt** để tắt/bật; tích **Hiện cả vùng đã ngừng**.
- **Trạng thái:** **Đang dùng** / **Đã ngừng**.

### Chấm công điện thoại

![Chấm công điện thoại](images/time-mobile-punches.jpg)

- **Đường dẫn:** Chấm công → Chấm công điện thoại
- **Quyền:** `TIME.MobilePunch.Review` (Duyệt chấm công điện thoại). Nhân viên tự chấm trên app di động cần `TIME.MobilePunch.Use` (Chấm công trên điện thoại).
- **Làm gì được:** thẻ **Chờ duyệt** và **Tất cả lượt** (chọn khoảng ngày); lọc nhân viên. Cột **Thời điểm**, **Nhân viên**, **Vùng gần nhất** + **Khoảng cách**, **Độ chính xác GPS** + **Xem bản đồ**, **Lý do cần duyệt** (**Ngoài vùng**, **Vị trí giả lập**, **Không có vị trí**, **Chưa khai báo vùng**), **Điện thoại**.
- **Các bước duyệt:** bấm **Chấp nhận** → **Xác nhận** (lượt được tính như lượt chấm gốc), hoặc **Loại** → nhập **Lý do loại**.
- **Trạng thái:** **Đã nhận** (trong vùng, nhận ngay), **Chờ duyệt**, **Đã loại**.
- **Chấm ngoài vùng** (2026-12-11): Cấu hình hệ thống → nhóm **Chấm công điện thoại** → **Cho phép chấm công ngoài vùng (chờ duyệt)**, mặc định **Tắt**.
  Tắt: lượt ngoài vùng, vị trí giả lập, không có vị trí hoặc chưa khai báo vùng bị app từ chối ngay, không ghi lượt, nên thẻ Chờ duyệt chỉ còn lượt do
  khuôn mặt không khớp. Bật: các lượt đó được ghi và chờ duyệt như trước. Lượt trong vùng luôn được nhận ngay.

## Quy tắc cần nhớ

- Ca qua đêm kết thúc vào ngày hôm sau; nghỉ giữa ca nhỏ hơn thời lượng ca (FR-TIME-001). Ca đã phân không đổi giờ – tạo ca mới (BR-TIME-01).
- Mỗi nhân viên một ca chính mỗi ngày; muốn đổi phải hủy phân ca cũ. Ca làm thêm/trực phân thêm được nếu không chồng giờ (2026-12-11). Ngày đã có công thì không hủy phân ca được.
- Ca sát nhau (ca chính kết thúc và ca làm thêm/trực bắt đầu cách nhau không quá 30 phút – đổi ở Cấu hình hệ thống → Phân ca): **một** lượt chấm ở giữa dùng chung làm giờ ra ca trước và giờ vào ca sau; **hai** lượt thì lượt sớm là giờ ra, lượt muộn là giờ vào.
- Giờ có mặt trong ca làm thêm cộng vào **Làm thêm** và vào lương (trừ khi giải trình đã duyệt ghi số làm thêm khác). Ca trực ghi riêng **số buổi và giờ trực** (bảng công, tệp lưới), chưa vào lương. Vắng ca bổ sung không làm ngày chính thành vắng. Ngày chỉ có ca làm thêm ghi ký hiệu **LT** và không tính là ngày công hưởng lương; ô có dấu **+** là ngày có ca bổ sung.
- Lượt chấm gốc chỉ thêm, không sửa; nhập lại không tạo lượt trùng (FR-TIME-002, BR-INT-01). Giờ máy tính theo múi giờ khai báo của máy (NFR-TIME-001).
- Công tính từ lượt máy chỉ đổi qua giải trình được duyệt (FR-TIME-006). Giờ ngoài ca không tự thành làm thêm; làm thêm được tính chỉ đến từ giải trình đã duyệt (FR-TIME-005, AC02).
- Đơn nghỉ không được trùng thời gian với đơn khác (nháp hoặc đã duyệt), phải giao với ca đã phân và đủ quỹ phép; hủy đơn đã duyệt phải qua duyệt mới hoàn quỹ (FR-TIME-004).
- Kỳ công đã khóa giữ nguyên; sửa phải mở khóa có quyền và lý do, tạo phiên bản mới (FR-TIME-007). Tiền lương chỉ dùng kỳ công đã khóa (FR-TIME-008).
- Bảng phân ca: Nháp → duyệt → công bố; sửa sau công bố bằng đổi ca hoặc phiên bản mới (chốt 2026-11-14). Mỗi khoa chỉ một bảng cho một kỳ.
- Đổi ca chỉ cho ca của chính mình từ hôm nay trở đi; đồng nghiệp đồng ý trước, trưởng khoa duyệt sau (chốt 2026-11-14).
- Chấm công khuôn mặt (ADR-0014, 2026-12-06): so khớp trên máy chủ EMS.
  - **Không chặn:** khuôn mặt không khớp, chưa đăng ký mặt hoặc không qua thử thách quay đầu → lượt chờ duyệt.
  - **Hai lý do cùng lúc:** lý do vị trí và lý do khuôn mặt được giữ cùng nhau, vd "Ngoài vùng" + "Khuôn mặt không khớp".
  - **Ảnh:** lượt khớp chỉ lưu điểm; lượt chờ duyệt có nút **Xem ảnh** ở màn Chấm công điện thoại, cột **Khuôn mặt** (cần quyền `TIME.Face.ViewSelfie`, mỗi lần xem ghi nhật ký).
- Chấm công điện thoại: trong vùng thì nhận ngay; ngoài vùng, vị trí giả hoặc không có vị trí vẫn ghi nhưng chờ duyệt; không tự duyệt lượt của mình (KT-05, BR-WF-01).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Nhân viên đã có ca trong ngày này; hủy phân ca cũ trước khi phân ca khác. | Phân trùng ca | Hủy ca cũ ở Lịch làm việc |
| Ca đã được phân cho nhân viên: không đổi giờ… (BR-TIME-01) | Sửa giờ ca đang dùng | Tạo mã ca mới |
| Khoảng ngày trùng với kỳ công khác. | Kỳ công chồng ngày | Chỉnh lại khoảng ngày |
| Kỳ công còn giải trình, đơn phép hoặc công nhập tay chưa xử lý xong (API-TIME-07). | Khóa kỳ khi còn hồ sơ treo | Xử lý hết ở Việc cần duyệt rồi khóa lại |
| Kỳ công đã khóa: điều chỉnh cần mở khóa có quyền… (FR-TIME-007) | Sửa công kỳ đã khóa | Người có quyền **Mở khóa** |
| Ngày công không thuộc kỳ công đang mở nào. | Chưa tạo/mở kỳ | Tạo kỳ công trước |
| Công tính từ lượt chấm công chỉ thay đổi qua giải trình được duyệt (FR-TIME-006). | Sửa trực tiếp công máy | Lập giải trình |
| Đã có đơn nghỉ khác (nháp hoặc đã duyệt) trùng khoảng thời gian (FR-TIME-004). | Đơn trùng | Sửa/hủy đơn cũ |
| Không đủ quỹ phép: đề nghị … ngày, còn … ngày (FR-TIME-004). | Hết phép | Xem thẻ Quỹ phép, chọn loại nghỉ khác |
| Khoảng nghỉ không giao với ca nào đã phân… | Chưa có ca trong ngày nghỉ | Phân ca trước rồi lập đơn |
| Loại nghỉ '…' chưa được cấu hình. | Gõ sai loại nghỉ | Chọn Annual / Sick / Unpaid hoặc loại đã cấu hình |
| Vi phạm ràng buộc phân ca: … | Thiếu giờ nghỉ, trùng ca, trùng nghỉ phép | Sửa ô viền đỏ rồi trình lại |
| Khoa đã có bảng phân ca chồng lên kỳ này (chưa hủy). | Lập trùng bảng | Mở bảng cũ hoặc hủy nó |
| Chỉ sửa bảng phân ca nháp… | Sửa bảng đã công bố | Dùng đổi ca hoặc **Lập phiên bản mới** |
| Ca này đang có đề nghị đổi chưa xử lý. / Chỉ đổi ca từ hôm nay trở đi. | Đổi trùng / ca đã qua | Chờ đề nghị cũ xong; chọn ca khác |
| Số serial máy đã được đăng ký. / Mã chấm công này đang gắn với nhân viên khác. | Trùng máy / trùng PIN | Kiểm tra lại danh sách |
| Không tự duyệt lượt chấm công của chính mình (BR-WF-01). | Duyệt lượt của mình | Nhờ người duyệt khác |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại | **Tải lại** / **Lấy bản mới vào biểu mẫu** rồi làm lại |
