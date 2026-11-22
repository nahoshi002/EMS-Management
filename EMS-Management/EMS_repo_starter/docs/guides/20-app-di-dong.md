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

## Trang chủ

![Trang chủ app](images/mobile-02-trang-chu.jpg)

- **Thao tác nhanh:** Chấm công, Thiết bị, Xin nghỉ, Phiếu lương – chỉ hiện nút bạn có quyền.
- **Số liệu của tôi:** các ô "Việc của tôi" giống trang chủ web (việc chờ duyệt, văn bản được giao, thông báo chưa đọc…). Kéo xuống để làm mới.
- Thanh dưới: **Trang chủ, Chấm công, Việc của tôi, Thông báo, Cá nhân**. Số đỏ trên tab Thông báo (và trên biểu tượng app) là số chưa đọc.

## Chấm công bằng điện thoại

![Chấm công](images/mobile-03-cham-cong.jpg)

Quyền: `TIME.MobilePunch.Use` (Chấm công trên điện thoại).

1. Bật định vị, đứng trong khu vực bệnh viện, mở tab **Chấm công**, bấm **Chấm công ngay**.
2. Kết quả hiện ngay dưới nút:
   - **Đã chấm công lúc … tại …** – lượt được nhận, tính công như máy chấm công.
   - **Đã ghi lượt lúc … – chờ quản lý duyệt (lý do)** – khi ở **ngoài vùng chấm công**, điện thoại báo **vị trí giả lập**, hoặc **không lấy được vị trí**
     (bạn từ chối quyền vị trí, tắt định vị). Lượt vẫn được ghi; quản lý chấp nhận hoặc loại ở web (chương [04](04-cham-cong.md)).
3. **Mất mạng:** app giữ lượt và hiện **Gửi lại**; bấm khi có mạng – hệ thống không tạo lượt trùng.

Quy tắc (chốt 2026-11-14): thời điểm tính công là lúc máy chủ nhận lượt, không theo giờ điện thoại; chấm được trên bất kỳ điện thoại nào đăng nhập
tài khoản của bạn; người chấm không tự duyệt lượt của mình (BR-WF-01).

Cùng tab: **Lượt chấm 7 ngày gần nhất** (trạng thái Đã nhận / Chờ duyệt / Đã loại), **Lịch ca 14 ngày tới**, nút **Đơn nghỉ phép**.

## Đơn nghỉ phép

![Đơn nghỉ](images/mobile-09-don-nghi.jpg)

1. Xem **Phép năm còn …/… ngày** ở đầu màn hình.
2. Chọn **Loại nghỉ** (Phép năm, Ốm, Không lương), nhập **Từ ngày**, **Đến ngày** (dd/mm/yyyy), **Lý do**.
3. Bấm **Lưu và trình duyệt** – đơn vào quy trình duyệt của trưởng khoa. Ngày nghỉ phải trùng ngày đã được phân ca.
4. Theo dõi ở **Đơn của tôi** (Nháp, Chờ duyệt, Đã duyệt, Từ chối, Đã hủy).

## Việc của tôi

![Việc của tôi](images/mobile-05-viec-cua-toi.jpg)

- **Chờ tôi duyệt** (người có quyền duyệt): mỗi hồ sơ có **Duyệt**, **Trả bổ sung**, **Từ chối**; hai nút sau yêu cầu nhập lý do.
- **Văn bản cần đọc:** bấm **Mở tệp** để tải và xem văn bản bằng ứng dụng xem tệp của điện thoại, đọc xong bấm **Xác nhận đã đọc**.
- **Văn bản được giao xử lý:** **Mở tệp** của văn bản, nhập **Kết quả xử lý**, bấm **Báo kết quả**.

Tệp văn bản tải về được kiểm quyền và ghi nhật ký tải như trên web; tệp tạm bị xóa khi đăng xuất.

## Thiết bị

![Thiết bị](images/mobile-08-thiet-bi.jpg)

- **Lịch đặt của tôi:** **Bắt đầu dùng** (hệ thống kiểm tra lại điều kiện sử dụng – giấy kiểm định còn hiệu lực…; không đủ điều kiện thì báo lý do và
  không cho bắt đầu), **Kết thúc**, **Hủy lịch**.
- **Tìm thiết bị** theo mã hoặc tên → **Đặt lịch** (ngày, từ giờ, đến giờ) hoặc **Báo hỏng** (thiết bị chuyển sang dừng sử dụng ngay).
- Quy tắc kiểm định: chỉ thiết bị "đủ điều kiện" mới đặt và bắt đầu được (chương [08](08-kiem-dinh-thiet-bi.md)).

## Thông báo và Cá nhân

![Thông báo](images/mobile-06-thong-bao.jpg) ![Cá nhân](images/mobile-07-ca-nhan.jpg)

- **Thông báo:** mới nhất trước; chọn **Tất cả** / **Chưa đọc** và lọc theo nhóm (giống web); thông báo chưa đọc nền xanh nhạt, chữ đậm,
  chấm xanh – chạm để đánh dấu đã đọc; **Đọc tất cả** (hoặc **Đọc cả nhóm** khi đang lọc nhóm).
- **Cá nhân:** mã nhân viên, điện thoại, email; **Phiếu lương** (tổng thu nhập, khấu trừ, thực lĩnh, các khoản) – chỉ kỳ lương đã cho phép xem;
  **Đăng xuất** (điện thoại ngừng nhận thông báo đẩy của tài khoản này).

![Phiếu lương](images/mobile-10-phieu-luong.jpg)

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Không kết nối được máy chủ | Mất mạng hoặc sai địa chỉ máy chủ | Kiểm tra Wi-Fi/4G, địa chỉ máy chủ; với chấm công, bấm **Gửi lại** khi có mạng |
| Tài khoản chưa được cấp quyền chấm công trên điện thoại | Vai trò thiếu `TIME.MobilePunch.Use` | Liên hệ quản trị |
| Tài khoản chưa gắn với hồ sơ nhân viên | Tài khoản kỹ thuật/không gắn nhân viên | Liên hệ quản trị để gắn nhân viên |
| Lượt chấm "chờ quản lý duyệt (ngoài vùng chấm công)" | Ở xa vùng đã khai báo, GPS sai lệch trong nhà | Ra gần cửa/ngoài trời để GPS chính xác hơn; lượt vẫn được ghi, chờ duyệt |
| Thiết bị chưa đủ điều kiện sử dụng: … | Giấy kiểm định hết hạn/chưa xác minh | Báo bộ phận thiết bị |
| Không nhận thông báo đẩy | Chưa cho phép thông báo, hoặc bản cài đặt thử nghiệm không hỗ trợ đẩy | Bật quyền thông báo trong cài đặt điện thoại; vẫn xem được trong tab Thông báo |
