# 00. Làm quen với EMS

> **Dành cho:** mọi người dùng. Đọc chương này trước, sau đó đọc chương của phân hệ bạn dùng (xem [mục lục](README.md)).

## EMS là gì

EMS NAH Management là hệ thống quản trị nội bộ của bệnh viện gồm 19 phân hệ: tổ chức, tài khoản và quyền, nhân sự, chấm công, tiền lương,
tài chính, thiết bị và kiểm định, kho, mua sắm, văn bản, bằng cấp – chứng chỉ, đào tạo, dự án, rủi ro, khách hàng, khiếu nại, email – thông báo
và quản trị quy trình. Bạn dùng EMS qua **trình duyệt web** trên máy tính và qua **app EMS NAH** trên điện thoại (chương [20](20-app-di-dong.md)).

## Đăng nhập

![Trang đăng nhập](images/login.jpg)

1. Mở địa chỉ EMS do phòng CNTT cung cấp.
2. Nhập **Mã công ty** và **Tên đăng nhập**, bấm **Đăng nhập**.
3. Phiên đăng nhập hết hạn sau một thời gian không dùng; hệ thống đưa bạn về trang đăng nhập kèm thông báo – chỉ cần đăng nhập lại.

> Cách đăng nhập chính thức (tài khoản riêng của EMS hay tài khoản Windows/AD của bệnh viện) phụ thuộc quyết định **KT-01** chưa chốt; khi chốt,
> chương này sẽ cập nhật. Tài khoản bị khóa hoặc bị thu hồi phiên sẽ không dùng tiếp được ngay ở thao tác kế tiếp.

## Giao diện chung

![Trang chủ](images/home.jpg)

- **Menu bên trái** gồm các nhóm phân hệ; bạn chỉ thấy mục mà vai trò của bạn có quyền. Menu cuộn riêng với phần nội dung. Bấm mũi tên dưới cùng
  để thu gọn menu.
- **Góc phải trên:** biểu tượng chuông (thông báo, có số chưa đọc) và tên đăng nhập (mở **Hồ sơ của tôi** – khi tài khoản gắn với nhân viên – và **Đăng xuất**).
- **Bảng danh sách:** ô tìm kiếm, bộ lọc, phân trang; bấm tiêu đề cột để sắp xếp nếu cột hỗ trợ; nút **Tải lại** lấy dữ liệu mới nhất.
- **Biểu mẫu:** ô có dấu sao là bắt buộc; lỗi hiển thị ngay dưới ô sau khi bấm **Lưu**.
- Mọi ngày giờ hiển thị theo giờ Việt Nam (Asia/Ho_Chi_Minh).

## Trang chủ

Trang chủ hiện các **ô số liệu theo quyền của bạn**: nhóm "Việc của tôi" (việc chờ tôi duyệt, văn bản được giao, ca làm 7 ngày tới, ngày công
tháng này, thông báo chưa đọc…) và các nhóm theo phạm vi dữ liệu bạn được xem (nhân lực, thiết bị, kho, tài chính…). Ô có nhãn **Cần chú ý** hoặc
**Cần xử lý ngay** là việc nên làm sớm. Bấm vào ô để mở danh sách tương ứng; bấm **Tải lại** để cập nhật số liệu.

## Việc cần duyệt

Hồ sơ cần phê duyệt (đơn nghỉ, đề nghị thu chi, đơn mua, văn bản, bảng phân ca…) được **trình** vào quy trình duyệt và xuất hiện ở menu
**Việc cần duyệt** của người duyệt từng bước. Người duyệt chọn **Duyệt**, **Từ chối** hoặc **Trả bổ sung** (từ chối và trả bổ sung bắt buộc nêu lý do).
Người lập hồ sơ không tự duyệt bước cuối của hồ sơ mình (BR-WF-01). Khi vắng mặt, người duyệt có thể **ủy quyền** có thời hạn (chương [19](19-quan-tri-quy-trinh.md)).
Chi tiết: chương [19](19-quan-tri-quy-trinh.md).

## Thông báo

Biểu tượng chuông và menu **Thông báo** liệt kê thông báo gửi cho bạn (được giao việc, hồ sơ có kết quả, nhắc hạn…). Bấm vào thông báo để mở hồ sơ
liên quan – hệ thống kiểm tra quyền của bạn ở thời điểm mở. Trên app, thông báo đẩy chỉ báo "Bạn có N thông báo mới", nội dung chi tiết xem trong app.

## Hồ sơ của tôi

Menu tên đăng nhập → **Hồ sơ của tôi**: xem thông tin nhân viên của bạn, hợp đồng, quyết định, bằng cấp, thử việc; **tải ảnh đại diện**
(áp dụng ngay); gửi **đề nghị sửa thông tin** kèm minh chứng – đề nghị được nhân sự duyệt trước khi áp vào hồ sơ. Chi tiết: chương [03](03-nhan-su.md).

## Quy ước dùng chung

| Tình huống | Ý nghĩa và cách xử lý |
| --- | --- |
| "Dữ liệu đã bị người khác sửa" khi lưu | Hai người cùng sửa một hồ sơ; hệ thống giữ bản của người lưu trước. Bấm **Tải lại**, xem thay đổi rồi sửa lại. |
| "Bạn không có quyền…" | Vai trò của bạn chưa có quyền này hoặc dữ liệu nằm ngoài phạm vi (khoa/phòng, bản thân). Liên hệ quản trị nếu cần. |
| "Dữ liệu trùng với bản ghi đã có" | Mã/số đã được dùng. Đổi mã hoặc kiểm tra bản ghi cũ. |
| Không xóa được hồ sơ nghiệp vụ | EMS không xóa cứng dữ liệu nghiệp vụ; dùng **Hủy**, **Ngừng sử dụng** hoặc **Thu hồi**. Hồ sơ đã phát hành/đã khóa thay đổi bằng phiên bản mới hoặc hồ sơ điều chỉnh. |
| Nút bị mờ | Hồ sơ không còn ở trạng thái cho phép thao tác đó (vd đã trình duyệt) hoặc bạn thiếu quyền. |
| Lỗi hệ thống kèm "mã tương quan" | Chụp lại thông báo (có mã tương quan) gửi bộ phận hỗ trợ để tra cứu. |
