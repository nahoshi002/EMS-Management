# 00. Làm quen với EMS

> **Dành cho:** mọi người dùng. Đọc chương này trước, sau đó đọc chương của phân hệ bạn dùng (xem [mục lục](README.md)).

## EMS là gì

EMS NAH Management là hệ thống quản trị nội bộ của bệnh viện gồm 19 phân hệ: tổ chức, tài khoản và quyền, nhân sự, chấm công, tiền lương,
tài chính, thiết bị và kiểm định, kho, mua sắm, văn bản, bằng cấp – chứng chỉ, đào tạo, dự án, rủi ro, khách hàng, khiếu nại, email – thông báo
và quản trị quy trình. Bạn dùng EMS qua **trình duyệt web** trên máy tính và qua **app EMS NAH** trên điện thoại (chương [20](20-app-di-dong.md)).

## Đăng nhập

![Trang đăng nhập](images/login.jpg)

1. Mở địa chỉ EMS do phòng CNTT cung cấp, bấm **Đăng nhập bằng tài khoản EMS**.
2. Ở trang **Đăng nhập EMS**: nhập **Mã công ty**, **Tên đăng nhập**, **Mật khẩu**, bấm **Đăng nhập**.
3. **Lần đầu** (hoặc sau khi quản trị cấp mật khẩu tạm) hệ thống buộc **đổi mật khẩu**: nhập mật khẩu hiện tại, mật khẩu mới hai lần.
   Mật khẩu mới: tối thiểu 8 ký tự, có ít nhất 1 chữ in hoa và 1 ký tự đặc biệt (vd `! @ # $ %`), khác mật khẩu hiện tại.
4. Mật khẩu có hạn 6 tháng: từ 15 ngày trước khi hết hạn, sau khi đăng nhập sẽ có lời nhắc **Đổi ngay** / **Để sau**; hết hạn thì buộc đổi.
   Tự đổi bất cứ lúc nào: menu tên đăng nhập (góc phải trên) → **Đổi mật khẩu**.
5. Không dùng một lúc lâu, phiên hết hạn và hệ thống đưa bạn về trang đăng nhập kèm thông báo – chỉ cần đăng nhập lại.

**Nhập sai mật khẩu** (chốt KT-01, 2026-11-22): trang báo còn mấy lần thử. Sai 5 lần, tài khoản **tạm khóa 5 phút** (trang ghi giờ được
thử lại). Sau mỗi lần hết khóa mà vẫn sai, thời gian khóa tăng: 10, 15, 30 rồi 60 phút; sau lần khóa 60 phút, trang **cảnh báo** – sai
thêm một lần nữa thì tài khoản **bị khóa**, phải nhờ quản trị **Mở khóa**. Đăng nhập đúng thì đếm lại từ đầu.
Quên mật khẩu: nhờ quản trị **Cấp mật khẩu tạm** (chương [02](02-tai-khoan-phan-quyen.md)); EMS không gửi mật khẩu qua email.

> Đăng nhập bằng tài khoản Windows/AD của bệnh viện sẽ có sau (KT-01 phần 2). Tài khoản bị khóa hoặc bị thu hồi phiên không dùng tiếp
> được ngay ở thao tác kế tiếp. **Đăng xuất** trên máy dùng chung để người sau phải nhập lại mật khẩu.

## Giao diện chung

![Trang chủ](images/home.jpg)

- **Menu bên trái** gồm các nhóm phân hệ; bạn chỉ thấy mục mà vai trò của bạn có quyền. Menu cuộn riêng với phần nội dung. Bấm mũi tên dưới cùng
  để thu gọn menu.
- **Góc phải trên:** biểu tượng chuông (thông báo, có số chưa đọc) và tên đăng nhập (mở **Hồ sơ của tôi** – khi tài khoản gắn với nhân viên –, **Đổi mật khẩu** và **Đăng xuất**).
- **Menu trái** (sắp xếp 2026-12-06): trên cùng là **Trang chủ**, **Việc cần duyệt**, **Thông báo**; khu **Nghiệp vụ** theo chức năng
  (nhân sự → chứng chỉ → đào tạo → chấm công → lương, tài chính – mua sắm – kho – thiết bị, văn bản – dự án – rủi ro, khách hàng – khiếu nại – email);
  khu **Báo cáo** gom mọi báo cáo vào nhóm **Báo cáo & thống kê**; khu **Quản trị** (tổ chức, phân quyền, quản trị hệ thống) ở cuối. Mỗi mục chỉ hiện khi bạn có quyền.
- **Trang báo cáo** cùng một bố cục: tên + câu mô tả, nút tải Excel/PDF/ký số; thanh lọc; thẻ chỉ số (chỉ số cần xử lý tô màu và ghi chữ "Cần chú ý" / "Cần xử lý");
  **Cần xử lý trước** (việc quá hạn, vượt ngưỡng, hàng chờ – chỉ có ở báo cáo có danh sách cần hành động); **Phân tích** (biểu đồ); **Số liệu chi tiết** (bảng).
- **Giao diện Sáng / Tối / Theo máy** (2026-12-06): nút ở thanh trên cùng (và trên trang đăng nhập). Lựa chọn lưu theo tài khoản nên áp dụng trên mọi máy bạn đăng nhập, kể cả app; **Theo máy** đổi theo cài đặt sáng/tối của máy tính.
- **Ngôn ngữ Tiếng Việt / English:** lưu theo tài khoản (ADR-0013). Bảng biểu báo cáo, tệp xuất và tệp mẫu nhập luôn giữ tiếng Việt.
- **Bảng danh sách:** ô tìm kiếm, bộ lọc, phân trang; bấm tiêu đề cột để sắp xếp nếu cột hỗ trợ; nút **Tải lại** lấy dữ liệu mới nhất.
- **Lọc theo cột** (2026-11-28): cột có biểu tượng phễu ở tiêu đề lọc được. Cột chữ lọc **chứa**; cột trạng thái/loại chọn **một hoặc nhiều** giá trị; cột ngày/số lọc **từ – đến**. Bấm **Lọc** hoặc **Bỏ lọc**. Lọc chạy trên máy chủ nên đúng trên mọi trang.
- **Tìm nâng cao:** nút trên thanh công cụ mở khung thêm nhiều điều kiện (mọi điều kiện đều phải đúng). Đặt tên rồi bấm **Lưu bộ lọc** để dùng lại; bộ lọc đã lưu nằm ở nút biểu tượng đĩa cạnh **Tìm nâng cao** và chỉ lưu trên trình duyệt của bạn. Nút thùng rác xóa mọi điều kiện đang áp.
- **Mọi danh sách giống nhau** (2026-11-28, mở rộng: trang Đề nghị sửa thông tin, Kỳ công, Đổi ca, Chấm công điện thoại, Giữ hàng, Kiểm kê, Người theo dõi Zalo, Yêu cầu chứng chỉ, Nhu cầu đào tạo, Văn bản của tôi, Tin nhắn kênh, Thông báo): màn danh sách nào cũng có phân trang và cùng một thanh công cụ (bộ lọc riêng của màn bên trái; ô tìm – gõ rồi nhấn Enter, không phân biệt dấu; Tìm nâng cao; Tải lại; Xuất Excel; Thêm mới). Bảng nhỏ trong khung chi tiết hiện ô tìm gọn khi có hơn 10 dòng và phân trang 10 dòng. Bảng nhập liệu (dòng chứng từ có tổng, bảng sửa trường, công thức lương) vẫn hiện đủ dòng.
- Với danh sách nhỏ tải một lần (vd quy trình, khóa học, máy chấm công), tìm và lọc cột chạy ngay trên trình duyệt; **Xuất Excel** khi đó xuất cả danh sách theo bộ lọc riêng của màn và báo nếu đang có điều kiện tìm/lọc trên bảng.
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

Bấm biểu tượng chuông để mở **khung thông báo thu gọn** (10 thông báo mới nhất); menu **Thông báo** mở danh sách đầy đủ. Thông báo được chia
**nhóm** (Khiếu nại – Khách hàng, Văn bản, Nhân sự – Đào tạo, Ca trực – Chấm công, Thiết bị, Khác). Thông báo **chưa đọc** có nền xanh nhạt,
chữ đậm và chấm xanh; thông báo **đã đọc** chữ xám, ghi "Đã đọc". Bấm vào thông báo để mở hồ sơ liên quan – hệ thống đánh dấu đã đọc và
kiểm tra quyền của bạn ở thời điểm mở. Chi tiết: chương [18](18-email-thong-bao.md#thông-báo). Trên app, thông báo đẩy chỉ báo "Bạn có N thông báo mới", nội dung chi tiết xem trong app.

## Hồ sơ của tôi

Menu tên đăng nhập → **Hồ sơ của tôi**: xem thông tin nhân viên của bạn, hợp đồng, quyết định, bằng cấp, thử việc; **tải ảnh đại diện**
(áp dụng ngay); gửi **đề nghị sửa thông tin** kèm minh chứng – đề nghị được nhân sự duyệt trước khi áp vào hồ sơ; **Xác thực CCCD** (ảnh hai mặt thẻ, đọc mã QR)
và khai **Tài khoản nhận lương**. Chi tiết: chương [03](03-nhan-su.md).

## Trợ lý EMS (AI)

Khi quản trị đã bật (Cấu hình hệ thống → **Trợ lý AI**), góc phải dưới mọi trang có nút tròn **Trợ lý EMS**. Bấm để mở khung chat:

- **Hỏi cách dùng:** "Làm thế nào để tạo đơn nghỉ phép?" – trợ lý tìm trong tài liệu hướng dẫn này và trả lời kèm đường dẫn màn hình (bấm được, ví dụ `/approvals`).
- **Hỏi việc của bạn:** "Tôi có hồ sơ nào chờ duyệt?", "Hôm nay cần chú ý gì?" – trợ lý chỉ thấy những gì **bạn** được xem (như trang chủ, Việc cần duyệt), không thấy lương.
- Trợ lý **chỉ xem**, không tạo, sửa, duyệt hay gửi được gì.
- Dưới câu trả lời ghi "Đã tra: …" để biết trợ lý đã lấy thông tin từ đâu. Câu trả lời có thể sai: kiểm lại trên màn hình trước khi làm theo.
- Mỗi người hỏi tối đa **50 câu/ngày** (quản trị đổi được); số câu đã hỏi hiện dưới ô nhập.
- **Cuộc trò chuyện mới** xóa khung chat. Nội dung trò chuyện không lưu trên máy chủ; đóng tab là mất.
- Câu hỏi được gửi tới **Claude (Anthropic, máy chủ ở nước ngoài)**: **không** nhập mật khẩu, số CCCD, thông tin bệnh nhân.
- Chỉ tài khoản gắn nhân viên dùng được. Trên app: tab **Cá nhân** → **Trợ lý EMS** (chương [20](20-app-di-dong.md)).

## Quy ước dùng chung

| Tình huống | Ý nghĩa và cách xử lý |
| --- | --- |
| "Hồ sơ đã được người khác thay đổi" khi lưu | Hai người cùng sửa một hồ sơ; hệ thống giữ bản của người lưu trước. Nội dung bạn đang nhập được giữ lại, bảng so sánh hiện **Giá trị trên máy chủ** và **Giá trị của tôi** – chọn **Lấy bản mới vào biểu mẫu** (khuyến nghị, xem lại rồi lưu) hoặc **Lưu đè bằng nội dung của tôi**. Áp dụng cho mọi biểu mẫu sửa hồ sơ. |
| "Bạn không có quyền…" | Vai trò của bạn chưa có quyền này hoặc dữ liệu nằm ngoài phạm vi (khoa/phòng, bản thân). Liên hệ quản trị nếu cần. |
| "Dữ liệu trùng với bản ghi đã có" | Mã/số đã được dùng. Đổi mã hoặc kiểm tra bản ghi cũ. |
| Không xóa được hồ sơ nghiệp vụ | EMS không xóa cứng dữ liệu nghiệp vụ; dùng **Hủy**, **Ngừng sử dụng** hoặc **Thu hồi**. Hồ sơ đã phát hành/đã khóa thay đổi bằng phiên bản mới hoặc hồ sơ điều chỉnh. |
| Ô chọn **Văn bản** (chứng chỉ, hợp đồng, quyết định, bằng chứng…) | Gõ mã hoặc tên để chọn văn bản có sẵn trong Sổ văn bản, hoặc bấm **Tải tệp mới** cạnh ô: chọn tệp (PDF, Word, Excel, ảnh), chọn **Loại văn bản** và **Đơn vị quản lý**, **Lưu** – hệ thống tạo văn bản mới (trạng thái Nháp, hướng mặc định Nội bộ) và chọn luôn vào ô. **Tên / tiêu đề** để trống sẽ lấy theo tên tệp. Nếu nơi đó đã được cấu hình ở **Văn bản → Loại văn bản → Nơi đính kèm**, hộp tải chỉ cần tệp và tên gợi ý sẵn; hệ thống tự trình duyệt, phát hành và cấp số theo loại văn bản (xem chương 11, TN-12). Nút này chỉ hiện với người có quyền tạo văn bản (`DOC.Document.Create`); văn bản tạo ra nằm ở **Sổ văn bản** như văn bản thêm trực tiếp. |
| Nút bị mờ | Hồ sơ không còn ở trạng thái cho phép thao tác đó (vd đã trình duyệt) hoặc bạn thiếu quyền. |
| Lỗi hệ thống kèm "mã tương quan" | Chụp lại thông báo (có mã tương quan) gửi bộ phận hỗ trợ để tra cứu. |
| Nút **Xuất Excel** trên danh sách | Tải tệp xlsx gồm **mọi dòng** khớp bộ lọc phía trên, ô tìm kiếm, điều kiện lọc theo cột và tìm nâng cao đang dùng (không chỉ trang đang xem), trong phạm vi quyền của bạn; tên người, đơn vị, kho… hiện bằng tên. Mỗi lần xuất được ghi nhật ký. Quá 50.000 dòng thì hệ thống yêu cầu thu hẹp bộ lọc. |
| Nút **Tải Excel** / **Tải PDF** trên báo cáo | Tải báo cáo đang xem (cùng kỳ, cùng bộ lọc): Excel – mỗi bảng một trang tính để tính toán tiếp; PDF – khổ A4 để in, ký. Tệp Excel và PDF trình bày theo **thể thức văn bản hành chính (Nghị định 30/2020)**: tên cơ quan, quốc hiệu – tiêu ngữ, số và ký hiệu (để trống số cho văn thư ghi), địa danh – ngày, tên loại **BÁO CÁO** + trích yếu, bảng có cột STT, cuối văn bản có **Nơi nhận**, **Người lập biểu** (tên người xuất) và **chức vụ thủ trưởng** ký; phông Times New Roman, lề trên 20 – dưới 20 – trái 30 – phải 15 mm, từ trang 2 đánh số trang ở giữa phía trên; bảng nhiều hơn 7 cột in khổ ngang. Danh sách xuất Excel cũng có phần đầu và khối ký như vậy với tên loại **DANH SÁCH**. Nút **Tải CSV** cũ vẫn giữ cho phần mềm khác đọc. |

![Hộp so sánh khi hồ sơ đã được người khác thay đổi](images/conflict-dialog.jpg)
