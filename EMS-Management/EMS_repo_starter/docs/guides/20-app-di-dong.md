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
   - **Đã ghi lượt lúc … – chờ quản lý duyệt (lý do)** – khi ở **ngoài vùng chấm công**, điện thoại báo **vị trí giả lập**, hoặc **không lấy được vị trí**
     (bạn từ chối quyền vị trí, tắt định vị). Lượt vẫn được ghi; quản lý chấp nhận hoặc loại ở web (chương [04](04-cham-cong.md)).
3. **Mất mạng:** app giữ lượt và hiện **Gửi lại**; bấm khi có mạng – hệ thống không tạo lượt trùng.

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
- **Cá nhân:** thẻ nhân viên (họ tên, mã, trạng thái, điện thoại, email); lối vào **Hồ sơ của tôi**, **Phiếu lương**, **Đơn nghỉ phép**,
  **Đổi ca / làm thay**; máy chủ đang kết nối; **Đăng xuất** – app hỏi lại trước khi đăng xuất (điện thoại ngừng nhận thông báo đẩy của tài khoản này).
- **Hồ sơ của tôi** (chỉ xem): thông tin cá nhân, **Hợp đồng lao động**, **Bằng cấp – chứng chỉ** (nhãn **Sắp hết hạn** trong 30 ngày / **Đã hết hạn**),
  thử việc. Muốn sửa thông tin: gửi đề nghị ở **Hồ sơ của tôi** trên web.
- **Phiếu lương:** mỗi kỳ một thẻ – **Thực lĩnh** nổi bật, tổng thu nhập, khấu trừ, công hưởng lương; **Xem chi tiết các khoản** (thu nhập, khấu trừ).
  Chỉ kỳ lương đã cho phép xem.

![Hồ sơ của tôi](images/mobile-12-ho-so.jpg) ![Phiếu lương](images/mobile-10-phieu-luong.jpg)

Ảnh các màn sau đăng nhập chụp từ bản xem thử trên Chrome với dữ liệu thử (`tools/guide-screenshots/shoot-mobile-dev.cjs`); giao diện trên điện thoại giống hệt.

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Không kết nối được máy chủ | Mất mạng hoặc sai địa chỉ máy chủ | Kiểm tra Wi-Fi/4G, địa chỉ máy chủ; với chấm công, bấm **Gửi lại** khi có mạng |
| Tài khoản chưa được cấp quyền chấm công trên điện thoại | Vai trò thiếu `TIME.MobilePunch.Use` | Liên hệ quản trị |
| Tài khoản chưa gắn với hồ sơ nhân viên | Tài khoản kỹ thuật/không gắn nhân viên | Liên hệ quản trị để gắn nhân viên |
| Lượt chấm "chờ quản lý duyệt (ngoài vùng chấm công)" | Ở xa vùng đã khai báo, GPS sai lệch trong nhà | Ra gần cửa/ngoài trời để GPS chính xác hơn; lượt vẫn được ghi, chờ duyệt |
| Thiết bị chưa đủ điều kiện sử dụng: … | Giấy kiểm định hết hạn/chưa xác minh | Báo bộ phận thiết bị |
| Không nhận thông báo đẩy | Chưa cho phép thông báo, hoặc bản cài đặt thử nghiệm không hỗ trợ đẩy | Bật quyền thông báo trong cài đặt điện thoại; vẫn xem được trong tab Thông báo |
