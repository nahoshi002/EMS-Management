# 20. App EMS NAH trên điện thoại

> **Dành cho:** nhân viên và trưởng khoa. App có các việc thường làm ngoài máy tính (KT-05, chốt 2026-11-14): chấm công, thiết bị, văn bản, duyệt
> hồ sơ, thông báo, lịch ca, đơn nghỉ, phiếu lương. Các chức năng khác dùng trên web.

## Cài đặt và đăng nhập

![Đăng nhập app](images/mobile-01-dang-nhap.jpg)

1. Cài app **EMS NAH** theo hướng dẫn của phòng CNTT (Android/iOS).
2. Nhập **Địa chỉ máy chủ** (do CNTT cung cấp, vd `https://ems.benhvien.vn`), bấm **Đăng nhập**. Trang **Đăng nhập EMS** mở trong trình duyệt
   của điện thoại: nhập **Mã công ty**, **Tên đăng nhập**, **Mật khẩu** (lần đầu buộc đổi mật khẩu – quy tắc như web, chương [00](00-tong-quan.md)),
   rồi tự quay về app. App nhớ địa chỉ máy chủ; phiên đăng nhập lưu trong kho khóa an toàn của điện thoại và tự gia hạn (tối đa 14 ngày không mở app).
   Bấm **Đăng xuất** (tab **Cá nhân**) khi dùng máy chung – app đăng xuất cả trang đăng nhập EMS để người sau phải nhập mật khẩu.
3. Cho phép **thông báo** khi app hỏi để nhận "Bạn có N thông báo mới". Cho phép **vị trí** khi chấm công lần đầu.

> Trang đăng nhập không mở được: kiểm tra địa chỉ máy chủ và mạng bệnh viện; điện thoại phải tin chứng chỉ HTTPS nội bộ (nhờ CNTT cài).
> Tài khoản bị khóa thì app tự về màn đăng nhập ở thao tác kế tiếp.

## Tìm trong danh sách (mọi màn)

Mọi danh sách trên app (Việc của tôi, Thông báo, Đơn nghỉ, Đổi ca, Phiếu lương) có cùng một **ô tìm** ở đầu danh sách. Gõ không cần dấu, ví dụ "nghi om" khớp "Nghỉ ốm". Bấm ⓧ để xóa. Khi đang tìm, app hiện số mục khớp trên tổng số. Danh sách hiện 10 mục một lần; bấm **Xem thêm (còn N)** để hiện tiếp. Riêng Thông báo tìm trên máy chủ, nên tìm được cả thông báo cũ chưa tải.

## Trang chủ

![Trang chủ app](images/mobile-02-trang-chu.jpg)

- **Đầu trang:** lời chào, họ tên, thứ và ngày hôm nay; thẻ **Ca hôm nay** (ca được phân hôm nay hoặc "Hôm nay không có ca").
- **Thao tác nhanh:** Chấm công, Xin nghỉ, Đổi ca (số đỏ = đề nghị đang chờ bạn trả lời), Thiết bị, Phiếu lương, Văn bản, Hồ sơ – chỉ hiện nút bạn có quyền.
- **Số liệu của tôi:** các ô "Việc của tôi" giống trang chủ web (việc chờ duyệt, văn bản được giao, thông báo chưa đọc…); ô có viền cam/đỏ kèm chữ
  **Cần chú ý** / **Cần xử lý**. Bấm ô để mở màn liên quan (việc chờ duyệt, văn bản → Việc của tôi; ca, ngày công → Chấm công; đổi ca → Đổi ca). Kéo xuống để làm mới.
- Thanh dưới: **Trang chủ, Chấm công, Việc của tôi, Thông báo, Cá nhân**. Số đỏ trên tab Thông báo (và trên biểu tượng app) là số chưa đọc.

## Chấm công bằng điện thoại

![Chấm công](images/mobile-03-cham-cong.jpg)

Quyền: `TIME.MobilePunch.Use` (Chấm công trên điện thoại).

1. Bật định vị, đứng trong khu vực bệnh viện, mở tab **Chấm công**, bấm **Chấm công ngay**.
2. Kết quả hiện ngay dưới nút:
   - **Đã chấm công lúc … tại …** – lượt được nhận, tính công như máy chấm công.
   - **Bạn đang ở ngoài vùng chấm công (cách vùng gần nhất khoảng … m)** – từ 2026-12-11, mặc định **không chấm được** khi ở ngoài vùng, điện thoại báo
     **vị trí giả lập**, hoặc **không lấy được vị trí** (bạn từ chối quyền vị trí, tắt định vị). Lượt không được ghi; vào trong vùng, bật định vị rồi chấm lại.
   - **Đã ghi lượt lúc … – chờ quản lý duyệt (lý do)** – chỉ khi quản trị bật **Cho phép chấm công ngoài vùng (chờ duyệt)**, hoặc khi chấm công khuôn mặt
     đang bật mà khuôn mặt không khớp / chưa đăng ký. Quản lý chấp nhận hoặc loại ở web (chương [04](04-cham-cong.md)).
3. **Mất mạng:** app giữ lượt và hiện **Gửi lại**; bấm khi có mạng – hệ thống không tạo lượt trùng.

**Chấm công bằng khuôn mặt** (khi bệnh viện bật – ADR-0014, 2026-12-06; Android và iPhone, cả Expo Go):

1. **Cấp quyền camera** khi app hỏi lần đầu.
   - iPhone: Cài đặt → EMS → Camera.
   - Android: Cài đặt → Ứng dụng → EMS → Quyền → Camera.
2. **Đăng ký mẫu:** Cá nhân → **Khuôn mặt chấm công** → đọc nội dung và bấm **Tôi đồng ý** → **Đăng ký mẫu khuôn mặt** → chụp 3 ảnh:
   - nhìn thẳng;
   - quay đầu sang **trái / phải của bạn** theo hướng app báo;
   - nhìn thẳng lần nữa.

   Nên chụp ở nơi đủ sáng, không đeo khẩu trang hay kính râm. Mẫu **chờ người có quyền duyệt** rồi mới dùng.
3. **Chấm công:** bấm **Chấm công ngay** → app lấy vị trí, mở camera trước → chụp ảnh nhìn thẳng rồi ảnh quay đầu theo hướng dẫn.
   - **Khớp:** lượt được nhận như chấm GPS; ảnh không được lưu.
   - **Không khớp, chưa có mẫu được duyệt, hoặc quay sai hướng:** lượt vẫn được ghi nhưng **chờ quản lý duyệt**. Ảnh của lượt này được lưu để người duyệt đối chiếu.
4. **Mất mạng:** lượt kèm ảnh không được giữ lại để gửi sau (ảnh khuôn mặt không lưu trên điện thoại). Kiểm tra mạng rồi chấm lại.
5. **Rút đồng ý:** Cá nhân → Khuôn mặt chấm công → **Rút đồng ý**. Mẫu bị thu hồi; các lượt chấm sau chờ duyệt.

**Bản đồ vị trí** (khi quản trị đã bật Google Maps): thẻ **Vị trí và vùng chấm công** dưới nút chấm công hiện bản đồ Google với các vùng chấm công. Bấm
**Xem vị trí của tôi** để thấy chấm xanh vị trí hiện tại và dòng báo **Bạn đang trong vùng …** hoặc **Bạn ở ngoài vùng, cách … khoảng … m** – để tự kiểm tra trước khi chấm
(máy chủ vẫn là nơi đối chiếu cuối cùng). Chạy được trên iPhone và Android, cả khi mở bằng Expo Go.

Quy tắc (chốt 2026-11-14): thời điểm tính công là lúc máy chủ nhận lượt, không theo giờ điện thoại; chấm được trên bất kỳ điện thoại nào đăng nhập
tài khoản của bạn; người chấm không tự duyệt lượt của mình (BR-WF-01).

Cùng tab: đồng hồ giờ Việt Nam phía trên nút chấm công; lối vào **Đơn nghỉ phép** và **Đổi ca / làm thay**; **Lịch ca 14 ngày tới** (ô ngày hôm nay tô xanh,
mỗi ca có nút **Đổi ca**); **Lượt chấm 7 ngày gần nhất** (Đã nhận / Chờ duyệt / Đã loại).

## Đổi ca / làm thay

![Đổi ca / làm thay](images/mobile-11-doi-ca.jpg)

Quyền: `TIME.ShiftSwap.Create`. Mở từ nút **Đổi ca** (trang chủ, tab Chấm công, từng ca trong lịch) hoặc mục **Đổi ca / làm thay** ở tab Cá nhân.

1. **Tạo đề nghị:** chọn ca (trong 45 ngày tới) → **Hình thức**: **Nhờ làm thay** hoặc **Đổi ca** → chọn **Đồng nghiệp** (hệ thống chỉ gợi ý người
   phù hợp với ca đó) → với **Đổi ca**, chọn thêm **Ca của đồng nghiệp** → nhập **Lý do** → **Gửi đề nghị**.
2. **Chờ tôi trả lời:** đề nghị đồng nghiệp gửi cho bạn hiện ở đầu màn hình, kèm ca và lý do – bấm **Đồng ý** hoặc **Từ chối**.
3. Đồng nghiệp đồng ý → trưởng khoa duyệt trên web → lịch làm việc cập nhật (chốt 2026-11-14). **Đề nghị của tôi** hiện trạng thái (Chờ đồng nghiệp,
   Chờ duyệt, Đã duyệt…); người đề nghị **Hủy đề nghị** được khi chưa xong.

## Đơn nghỉ phép

![Đơn nghỉ](images/mobile-09-don-nghi.jpg)

1. Xem số ngày phép còn lại theo loại ở đầu màn hình (kèm số ngày đang chờ duyệt).
2. Chọn **Loại nghỉ** (Phép năm, Ốm, Không lương); chọn nhanh **Hôm nay**, **Ngày mai**, **2 ngày từ mai** hoặc chạm ô **Từ ngày**, **Đến ngày**
   để chọn trên lịch (chọn ngày bắt đầu thì ngày kết thúc tự theo nếu đang trống hoặc sớm hơn); nhập **Lý do**.
3. Bấm **Lưu và trình duyệt** – đơn vào quy trình duyệt của trưởng khoa. Ngày nghỉ phải trùng ngày đã được phân ca.
4. Theo dõi ở **Đơn của tôi** (Nháp, Chờ duyệt, Đã duyệt, Từ chối, Đã hủy, Chờ duyệt hủy).
5. Người có quyền `TIME.LeaveRequest.Cancel`: **Hủy đơn** với đơn nháp (hủy ngay); **Xin hủy** với đơn đã duyệt (gửi đề nghị hủy vào quy trình duyệt).

## Việc của tôi

![Việc của tôi](images/mobile-05-viec-cua-toi.jpg)

Thanh trên cùng chia ba nhóm **Chờ duyệt / Cần đọc / Được giao** kèm số việc; app tự mở nhóm đang có việc.

- **Chờ tôi duyệt** (người có quyền duyệt): mỗi hồ sơ có loại hồ sơ, bước duyệt, thời điểm nhận, nhãn **Ủy quyền** nếu bạn duyệt thay;
  nút **Duyệt**, **Trả bổ sung**, **Từ chối** – hai nút sau yêu cầu nhập lý do.
  **Xem chi tiết** mở màn **Chi tiết hồ sơ duyệt** (2026-12-06):
  - **Nội dung hồ sơ**: các trường chính, khóa ngoại hiện dạng mã · tên; trường nhạy cảm (vd lương, số định danh) hiện •••••• nếu bạn không có quyền riêng;
  - **Lịch sử duyệt**: từng bước, người duyệt, quyết định, lý do, thời điểm;
  - quyết định ngay trên màn này.
  Web có cùng nội dung trong hộp quyết định (nút **Xem nội dung hồ sơ và lịch sử duyệt**).
- **Văn bản cần đọc:** bấm **Mở tệp** để tải và xem văn bản bằng ứng dụng xem tệp của điện thoại, đọc xong bấm **Xác nhận đã đọc**.
- **Văn bản được giao xử lý:** **Mở tệp** của văn bản, nhập **Kết quả xử lý**, bấm **Báo kết quả**.

Tệp văn bản tải về được kiểm quyền và ghi nhật ký tải như trên web; tệp tạm bị xóa khi đăng xuất.

## Thiết bị

![Thiết bị](images/mobile-08-thiet-bi.jpg)

- **Lịch đặt của tôi:** **Bắt đầu dùng** (hệ thống kiểm tra lại điều kiện sử dụng – giấy kiểm định còn hiệu lực…; không đủ điều kiện thì báo lý do và
  không cho bắt đầu), **Kết thúc**, **Hủy lịch**.
- **Tìm thiết bị** theo mã hoặc tên (tình trạng: Hoạt động tốt / Hỏng / Đang bảo trì) → **Đặt lịch** (chọn nhanh hôm nay/ngày mai, từ giờ, đến giờ)
  (chạm ô ngày, giờ để chọn trên lịch và đồng hồ) hoặc **Báo hỏng** (chỉ với thiết bị đang hoạt động tốt) – app hỏi lại trước khi báo; xác nhận thì thiết bị chuyển sang dừng sử dụng ngay.
- Mục **Gần đây** liệt kê 5 lịch đặt đã xong hoặc đã hủy.
- Quy tắc kiểm định: chỉ thiết bị "đủ điều kiện" mới đặt và bắt đầu được (chương [08](08-kiem-dinh-thiet-bi.md)).

## Thông báo và Cá nhân

![Thông báo](images/mobile-06-thong-bao.jpg) ![Cá nhân](images/mobile-07-ca-nhan.jpg)

- **Thông báo:** mới nhất trước; chọn **Tất cả** / **Chưa đọc** và lọc theo nhóm (giống web); thông báo chưa đọc nền xanh nhạt, chữ đậm,
  chấm xanh. **Chạm** vào thông báo: đánh dấu đã đọc và mở màn liên quan trên app (văn bản → Việc của tôi; phân ca, máy chấm công → Chấm công;
  đổi ca → Đổi ca; đơn nghỉ → Đơn nghỉ; thiết bị → Thiết bị; chứng chỉ → Hồ sơ). Nút **✓** chỉ đánh dấu đã đọc. **Đọc tất cả** (hoặc
  **Đọc cả nhóm** khi đang lọc nhóm).
- **Cá nhân:** thẻ nhân viên (họ tên, mã, trạng thái, điện thoại, email); hai nhóm lối vào (mục chỉ hiện khi tài khoản có quyền):
  - **Tự phục vụ:** Hồ sơ của tôi, Đề nghị sửa thông tin, Phiếu lương, Công của tôi, Đơn nghỉ phép, Đổi ca / làm thay, Ký số của tôi;
  - **Công việc:** Lịch trực khoa, Giờ làm dự án, Báo cáo sự cố, Yêu cầu bảo trì, Ủy quyền duyệt.
  Bên dưới: chọn ngôn ngữ, giao diện **Sáng / Tối / Theo máy**, máy chủ đang kết nối; **Đăng xuất** – app hỏi lại trước khi đăng xuất (điện thoại ngừng nhận thông báo đẩy của tài khoản này).
- **Hồ sơ của tôi** (chỉ xem): thông tin cá nhân, **Hợp đồng lao động**, **Bằng cấp – chứng chỉ** (nhãn **Sắp hết hạn** trong 30 ngày / **Đã hết hạn**),
  thử việc. Muốn sửa thông tin: dùng **Đề nghị sửa thông tin**.
- **Phiếu lương:** mỗi kỳ một thẻ – **Thực lĩnh** nổi bật, tổng thu nhập, khấu trừ, công hưởng lương; **Xem chi tiết các khoản** (thu nhập, khấu trừ).
  Chỉ kỳ lương đã cho phép xem.

## Chức năng thêm (2026-12-06)

- **Đề nghị sửa thông tin:** họ tên, ngày sinh, email, điện thoại, số CCCD.
  - App chỉ gửi các trường đã đổi, kèm lý do, rồi trình duyệt ngay.
  - Hồ sơ chỉ đổi khi Nhân sự duyệt.
  - Đề nghị cần chứng từ (vd đổi họ tên) được giữ ở nháp: tải chứng từ trên web rồi trình. Đề nghị nháp có nút **Hủy đề nghị**.
- **Công của tôi:** công từng ngày theo tháng (nút tháng trước / tháng sau), tổng ngày công và giờ. Từ 2026-12-11 có **lịch tháng** (tuần bắt đầu
  thứ Hai) dùng cùng ký hiệu với bảng công lưới trên web (✓ đủ công, M muộn/về sớm, T thiếu lượt, V vắng, P nghỉ phép, NT công nhập tay), dưới lịch
  đếm số ngày theo ký hiệu. Chạm một ngày để chỉ xem ngày đó, chạm lại hoặc bấm **Xem cả tháng** để xem lại cả tháng. Mỗi ngày ghi ca, giờ vào/ra và
  số phút muộn/sớm.
  - **Giải trình / điều chỉnh** một ngày: nhập số giờ đề nghị và lý do, rồi gửi duyệt.
  - Công chỉ đổi khi giải trình được duyệt. Kỳ đã khóa thì máy chủ báo lỗi.
- **Giờ làm dự án:**
  - **Của tôi:** gửi duyệt dòng nháp hoặc bị trả lại.
  - **Chờ tôi duyệt** (người phụ trách công việc / chủ dự án): **Duyệt** hoặc **Trả lại** kèm lý do.
  - Ghi giờ mới làm trên web.
- **Báo cáo sự cố:** thời điểm (mặc định lúc mở màn), mô tả, ảnh hưởng, xử lý ban đầu; bên dưới là danh sách sự cố gần đây trong phạm vi quyền.
  Phân tích và hành động khắc phục làm trên web.
- **Yêu cầu bảo trì:** các yêu cầu đang mở trên thiết bị bạn xem được (loại, hạn, **Quá hạn**). Báo hỏng ở màn **Thiết bị**.
- **Lịch trực khoa:** bảng phân ca của khoa chính của bạn, theo ngày → ca → người.
  - Chuyển **Kỳ trước / Kỳ sau**; ngày hôm nay có viền xanh.
  - Mỗi kỳ hiện bản đã công bố, chưa có thì hiện bản mới nhất. Chỉ xem.
- **Ủy quyền duyệt** (cần quyền ủy quyền):
  - Tìm người nhận theo mã/họ tên, chọn **Từ ngày – Đến ngày** (tính trọn ngày Đến) rồi bấm **Ủy quyền**.
  - Danh sách hiện ủy quyền cho đi và nhận về; **Thu hồi** trước hạn (không xóa).
- **Ký số của tôi:** các lượt ký VNPT SmartCA (tệp, trạng thái, mã xác nhận khi đang chờ). Màn tự làm mới khi đang chờ xác nhận.
- **Xác thực CCCD** (ở màn **Đề nghị sửa thông tin**; Android và iOS):
  1. Bấm **Chụp CCCD** và cho phép camera nếu được hỏi.
  2. Đặt thẻ vừa khung. Trong lúc chụp, app tự tìm mã QR trên thẻ và hiện **Đã đọc QR: <họ tên>**. Thẻ gắn chip có QR ở mặt trước; thẻ căn cước mẫu 2024 có QR ở mặt sau.
  3. Chụp **mặt trước** rồi **mặt sau**, xem lại hai ảnh (**Chụp lại** nếu mờ).
  4. Giữ chọn **Sửa hồ sơ theo thẻ nếu khác** nếu muốn hồ sơ được sửa theo thẻ.
  5. Bấm **Gửi xác thực**. App gửi ảnh và trình duyệt ngay; nếu thẻ khác hồ sơ, app liệt kê chỗ khác.

  Không quét được QR vẫn gửi được: máy chủ thử đọc QR từ ảnh, không được thì Nhân sự đối chiếu trên ảnh.
  Hồ sơ chỉ đổi khi Nhân sự duyệt.
- **Tài khoản nhận lương** (ở màn **Đề nghị sửa thông tin**; Android và iOS):
  - Xem tài khoản đang dùng/chờ duyệt (số tài khoản chỉ hiện 4 số cuối).
  - **Khai tài khoản nhận lương**: chọn ngân hàng, nhập số tài khoản và tên chủ tài khoản → **Tiếp tục** → **Chụp chứng từ** (thẻ ngân hàng hoặc sao kê có tên chủ tài khoản).
    App tải chứng từ và trình duyệt ngay. Tên khác họ tên chỉ cảnh báo; Nhân sự kiểm tra trước khi duyệt.
- Ảnh đại diện vẫn đổi trên web.

## Tải tệp đính kèm (2026-12-10)

Dành cho người có quyền tạo văn bản (văn thư, Nhân sự, mua sắm…). Mục **Tải tệp đính kèm** nằm trong nhóm **Công việc** ở tab **Cá nhân**.

1. Chọn **Nơi đính kèm**, vd **Bằng cấp, chứng chỉ**. App hiện văn bản sẽ được lưu thành loại nào và cách đánh số (theo cấu hình ở Văn bản → Loại văn bản → Nơi đính kèm).
   Nơi chưa được cấu hình thì app báo dùng web.
2. Với hợp đồng, quyết định, chứng chỉ, đào tạo: tìm **Nhân viên của hồ sơ** theo mã hoặc tên (cần quyền xem nhân sự).
   Tên văn bản tự điền theo mẫu tên, vd `Chứng chỉ – DD01 Nguyễn Thị A`; đơn vị quản lý lấy theo đơn vị chính của nhân viên. Không chọn nhân viên thì đơn vị quản lý là đơn vị của bạn.
3. Bấm **Chụp giấy tờ**, đặt cả trang vào khung đứng, chụp. Xem lại ảnh, **Chụp lại** nếu mờ.
4. Sửa **Tên văn bản** nếu cần, bấm **Lưu văn bản**.

![Tải tệp đính kèm](images/mobile-13-tai-tep-dinh-kem.jpg)

Kết quả giống tải tệp trên web: loại không cần duyệt thì văn bản được phát hành ngay và hiện số đã cấp (vd `7/CC-BVHN`); loại cần duyệt thì vào hàng chờ duyệt.
Để gắn văn bản vào hồ sơ (hợp đồng, chứng chỉ…), mở hồ sơ trên web và chọn văn bản vừa lưu ở ô **Văn bản** → **Chọn văn bản có sẵn**.

![Hồ sơ của tôi](images/mobile-12-ho-so.jpg) ![Phiếu lương](images/mobile-10-phieu-luong.jpg)

Ảnh các màn sau đăng nhập chụp từ bản xem thử trên Chrome với dữ liệu thử (`tools/guide-screenshots/shoot-mobile-dev.cjs`); giao diện trên điện thoại giống hệt.

## Trợ lý EMS (2026-12-10)

Khi quản trị đã bật trợ lý AI, tab **Cá nhân** có mục **Trợ lý EMS**. Gõ câu hỏi hoặc chọn một câu gợi ý → **Gửi**; câu trả lời hiện kèm "Đã tra: …".
Cách dùng, giới hạn và lưu ý dữ liệu giống trên web (chương [00](00-tong-quan.md#trợ-lý-ems-ai)): chỉ xem, không sửa; 50 câu/ngày; câu hỏi gửi tới Claude (Anthropic, nước ngoài) – không nhập mật khẩu, CCCD, thông tin bệnh nhân. Rời màn hình là cuộc trò chuyện bị xóa.

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Không kết nối được máy chủ | Mất mạng hoặc sai địa chỉ máy chủ | Kiểm tra Wi-Fi/4G, địa chỉ máy chủ; với chấm công, bấm **Gửi lại** khi có mạng |
| Tài khoản chưa được cấp quyền chấm công trên điện thoại | Vai trò thiếu `TIME.MobilePunch.Use` | Liên hệ quản trị |
| Tài khoản chưa gắn với hồ sơ nhân viên | Tài khoản kỹ thuật/không gắn nhân viên | Liên hệ quản trị để gắn nhân viên |
| Lượt chấm "chờ quản lý duyệt (ngoài vùng chấm công)" | Ở xa vùng đã khai báo, GPS sai lệch trong nhà | Ra gần cửa/ngoài trời để GPS chính xác hơn; lượt vẫn được ghi, chờ duyệt |
| Thiết bị chưa đủ điều kiện sử dụng: … | Giấy kiểm định hết hạn/chưa xác minh | Báo bộ phận thiết bị |
| Chụp CCCD không hiện "Đã đọc QR" | Thẻ lóa, mờ hoặc mã QR quá nhỏ trong khung | Đưa máy gần hơn, tránh đèn chiếu thẳng; vẫn có thể chụp và gửi – máy chủ thử đọc QR từ ảnh |
| Không nhận thông báo đẩy | Chưa cho phép thông báo, hoặc bản cài đặt thử nghiệm không hỗ trợ đẩy | Bật quyền thông báo trong cài đặt điện thoại; vẫn xem được trong tab Thông báo |
