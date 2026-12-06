# 18. Email và thông báo (EML)

> **Dành cho:** phòng Hành chính / Truyền thông / Chăm sóc khách hàng (soạn và gửi email hàng loạt), người duyệt đợt gửi, bộ phận CNTT (theo dõi, đối soát thư và tin SMS/Zalo); mục **Thông báo** dành cho mọi người dùng. **Menu:** Email, Thông báo. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Email và thông báo lo mọi việc gửi tin của hệ thống: **mẫu email có phiên bản**, **đợt gửi email** hàng loạt (soạn → chốt → trình duyệt → xếp lịch gửi → theo dõi từng thư), **theo dõi tin SMS / Zalo OA** (từ chăm sóc khách hàng), **thông báo trong hệ thống** (chuông góc trên) và **thông báo đẩy lên app di động**. Mục tiêu là gửi đúng nội dung đã duyệt, đúng người nhận, và biết chính xác trạng thái từng thư – "nhà cung cấp đã nhận" chưa có nghĩa là "đã tới hộp thư".

Menu **Email** gồm: **Đợt gửi email**, **Mẫu email**, **Tin SMS / Zalo OA**. Mục **Thông báo** nằm riêng ở cuối menu và luôn hiện.

## Các màn hình

### Đợt gửi email

![Danh sách đợt gửi email](images/eml-campaigns.jpg)

- **Đường dẫn:** Email → Đợt gửi email
- **Quyền:** `EML.EmailCampaign.Read` (Xem đợt gửi email) để xem; `EML.EmailCampaign.Create` (Tạo đợt gửi email); `EML.EmailCampaign.Update` (Soạn đợt gửi email) để sửa nội dung, người nhận, biến, tệp; `EML.EmailCampaign.Approve` (Chốt đợt gửi email); `EML.EmailCampaign.Submit` (Trình duyệt đợt gửi email); `EML.EmailCampaign.Schedule` (Hẹn giờ gửi email); `EML.EmailCampaign.Cancel` (Hủy đợt gửi email); `EML.EmailCampaign.TestSend` (Gửi thử email); `EML.EmailCampaign.ShareExternal` (Gửi email ra ngoài tổ chức); `EML.EmailCampaign.Report` (Xem báo cáo email); `EML.EmailMessage.Read` (Xem thư đã gửi); `EML.EmailMessage.Reconcile` (Đối soát thư email).
- **Làm gì được:** tìm kiếm, lọc trạng thái; cột **Tiêu đề**, **Gửi lúc (trống = gửi ngay)**, **Trạng thái**, **Cập nhật lúc**. Người có quyền báo cáo thấy các nút **Tải CSV · Campaigns / Messages / Unknown** (danh sách đợt, danh sách thư, thư chưa rõ cần đối soát).

**Các bước – Soạn đợt gửi**

1. Bấm **Thêm mới**, chọn **Từ phiên bản mẫu** (chọn mẫu và phiên bản đang phát hành) hoặc **Tự soạn** (nhập **Tiêu đề**, **Nội dung**) → **Lưu**. Đợt mới ở **Nháp**. Sửa nội dung đợt **không** sửa mẫu gốc.
2. Bấm **Chi tiết**, thẻ **Người nhận** → **Thêm người nhận**: chọn **Nhân viên**, **Cả đơn vị**, và/hoặc nhập **Địa chỉ ngoài (mỗi dòng một địa chỉ)**; có thể nhập **Giá trị biến riêng**: mỗi biến `{{TenBien}}` có trong tiêu đề/nội dung đợt gửi hiện một ô, để trống nếu không cần. Hệ thống báo số đã thêm, số địa chỉ lỗi, số trùng.
3. Trên từng người nhận có thể sửa **Giá trị biến riêng** hoặc **Loại** khỏi danh sách.
4. Bấm **Đính kèm**, chọn **Phiên bản tệp** (văn bản trong phân hệ Văn bản) và **Áp dụng cho** một người nhận hoặc tất cả người nhận.
5. Thẻ **Xem trước**: bấm **Xem trước** để xem thư của từng người, kiểm tra **Biến thiếu** và tệp đính kèm.
6. Muốn kiểm tra thực tế: bấm **Gửi thử**, chọn người nhận mẫu và nhập **Địa chỉ nhận thử**. Thư thử được đánh dấu riêng, không tính vào đợt chính.

**Các bước – Chốt, trình duyệt, gửi**

1. Bấm **Chốt nội dung** → **Đã chốt**. Hệ thống chụp lại nội dung, người nhận và tệp; sửa sau khi chốt sẽ quay về **Nháp**.
2. Bấm **Trình duyệt** → đợt vào quy trình duyệt; người duyệt thấy trong **Việc cần duyệt**.
3. Khi được duyệt → **Đã duyệt**. Bấm **Xếp lịch gửi**, chọn **Gửi lúc** (để trống = gửi ngay) → **Đã xếp lịch**.
4. Khi mọi thư đã có kết quả cuối, đợt chuyển **Hoàn tất**. Có thể **Hủy** đợt chưa gửi xong (chỉ hủy phần chưa bắt đầu gửi).

**Các bước – Theo dõi và đối soát thư**

1. Thẻ **Thư đã tạo** (cần quyền xem thư): lọc theo trạng thái, xem từng thư và **Các lần gửi**.
2. Thư **Chưa rõ – cần đối soát**: kiểm tra với nhà cung cấp email, rồi bấm **Đối soát**, chọn **Kết quả đối soát** (Gửi lại / Nhà cung cấp đã nhận / Đã tới hộp thư / Bị trả về / Thất bại) và nhập **Lý do**.

- **Trạng thái đợt gửi:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Đang soạn; sửa nội dung, người nhận, tệp. |
| **Đã chốt** | Đã chụp nội dung và danh sách; chờ trình duyệt. |
| **Đã duyệt** | Quy trình duyệt xong; chờ xếp lịch. |
| **Đã xếp lịch** | Đang chờ/đang gửi; không sửa được nữa. |
| **Hoàn tất** | Mọi thư đã có kết quả cuối. |
| **Đã hủy** | Đã hủy, phần chưa gửi không gửi. |

- **Trạng thái người nhận:** **Có trong danh sách**, **Đã loại**, **Địa chỉ lỗi**, **Trùng**.
- **Trạng thái từng thư:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Chờ gửi** | Đã xếp hàng. |
| **Đang gửi** | Đang gửi tới nhà cung cấp. |
| **Chờ gửi lại** | Lỗi tạm thời, hệ thống sẽ tự thử lại. |
| **Nhà cung cấp đã nhận** | Dịch vụ email đã nhận thư – **chưa chắc** đã tới hộp thư. |
| **Đã tới hộp thư** | Nhà cung cấp xác nhận đã phát (chỉ khi nhà cung cấp hỗ trợ). |
| **Bị trả về** | Địa chỉ không nhận thư. |
| **Thất bại** | Lỗi không gửi được. |
| **Chưa rõ – cần đối soát** | Mất phản hồi sau khi gửi; **không tự gửi lại**, phải đối soát. |
| **Đã hủy** | Đợt bị hủy trước khi gửi thư này. |

### Hàng chờ email

![Hàng chờ email](images/eml-queue.jpg)

- **Đường dẫn:** Email → Hàng chờ email
- **Quyền:** `EML.EmailMessage.Read` để xem (trong phạm vi đợt gửi được giao); `EML.EmailMessage.Reconcile` để đối soát thư **Chưa rõ – cần đối soát**.
- **Làm gì được:** xem MỌI thư hệ thống tạo ra – thư của các đợt gửi, thư hệ thống (cổng khách hàng…), thư **Gửi thử** từ Cấu hình hệ thống – trong một danh sách, thư mới nhất lên đầu, tự làm mới mỗi 15 giây.
  - Hàng nhãn trên cùng đếm số thư theo trạng thái (**Chờ gửi**, **Đang gửi**, **Chờ gửi lại**, **Nhà cung cấp đã nhận**, **Thất bại**, **Chưa rõ – cần đối soát**…); bấm một nhãn để lọc.
  - Tìm theo người nhận hoặc tiêu đề, lọc theo ngày tạo.
  - Cột **Lần thử** và **Lỗi gần nhất** (vd máy chủ thư từ chối đăng nhập); bấm dấu **+** đầu dòng để xem từng lần thử và mã phản hồi.
  - Thư **Chưa rõ** có nút **Đối soát** như ở thẻ Thư đã tạo của đợt gửi – hệ thống không tự gửi lại thư này.

### Mẫu email

![Mẫu email](images/eml-templates.jpg)

- **Đường dẫn:** Email → Mẫu email
- **Quyền:** `EML.EmailTemplate.Read` (Xem mẫu email) để xem; `EML.EmailTemplate.Manage` (Quản lý mẫu email) để tạo mẫu, tạo/sửa/phát hành phiên bản, ngừng sử dụng mẫu.
- **Làm gì được:** cột **Mã**, **Tên**, **Phân hệ**, **Trạng thái**; nút **Phiên bản** để mở danh sách phiên bản; **Ngừng sử dụng** / **Kích hoạt** mẫu.

**Các bước – Tạo mẫu và phiên bản**

1. Bấm **Thêm mới**, nhập **Mã** (duy nhất), **Tên**, **Phân hệ** (mã phân hệ dùng mẫu, ví dụ HR, AST, EQC, TRN) → **Lưu**.
2. Bấm **Phiên bản** → **Phiên bản mới**. Nhập **Tiêu đề**, **Biến cho phép** (gõ tên biến rồi Enter; chỉ chữ không dấu, số, gạch dưới), **Nội dung** (dùng biến dạng `{{TenBien}}`) → **Lưu**.
3. Kiểm tra, rồi bấm **Phát hành** trên phiên bản nháp. Phiên bản này **Đang hoạt động**; phiên bản đang hoạt động trước đó chuyển **Ngừng dùng**.

- **Trạng thái phiên bản:** **Nháp** (sửa được), **Đang hoạt động** (đã phát hành, không sửa), **Ngừng dùng**.
- **Trạng thái mẫu:** **Đang hoạt động**, **Ngừng sử dụng**.

### Tin SMS / Zalo OA

![Theo dõi tin SMS / Zalo OA](images/eml-channel-messages.jpg)

- **Đường dẫn:** Email → Tin SMS / Zalo OA
- **Quyền:** `EML.ChannelMessage.Read` (Xem tin SMS/Zalo) để xem; `EML.ChannelMessage.Manage` (Gửi lại tin SMS/Zalo) để gửi lại tin lỗi.
- **Làm gì được:** xem 500 tin mới nhất (tin chăm sóc khách hàng, chương trình chăm sóc…) với cột **Kênh**, **Người nhận**, **Nội dung**, **Căn cứ** (nguồn phát sinh), **Trạng thái** (kèm lỗi cuối nếu có), **Lần thử**, **Tạo lúc**; lọc theo trạng thái.

**Các bước – Gửi lại tin lỗi**

1. Lọc trạng thái **Thất bại**, đọc dòng lỗi đỏ dưới trạng thái.
2. Khắc phục nguyên nhân (vd sửa số điện thoại ở người liên hệ, cấu hình kênh).
3. Bấm **Gửi lại** trên dòng tin.

- **Trạng thái:** **Chờ gửi**, **Đã gửi**, **Thất bại**, **Đã hủy**.

#### Kết nối Zalo OA

Thẻ **Kết nối Zalo OA** nằm đầu trang này. Theo quy định của Zalo, access token chỉ dùng được 25 giờ. Refresh token dùng được 3 tháng nhưng **chỉ một lần**: mỗi lần làm mới, Zalo cấp cặp token mới và hủy cặp cũ. Vì vậy EMS tự lưu token (đã mã hóa) và tự làm mới. Quản trị chỉ cần kết nối một lần, và kết nối lại khi thẻ báo **Cần kết nối lại**.

- **Quyền:** `EML.ChannelMessage.Read` để xem trạng thái kết nối và danh sách mẫu ZBS. `EML.ZaloOa.Manage` (Quản lý Zalo OA – quyền nhạy cảm) để kết nối, ngắt kết nối, đồng bộ mẫu và đặt cách điền mẫu.
- **Điều kiện:** quản trị hệ thống đã đặt các biến `Channels__Zalo__…` trên máy chủ (xem `deploy/prod/ems.env.example`, mục Zalo). Bảng **Cấu hình máy chủ** trên thẻ cho biết từng mục **Đã đặt** hay **Chưa đặt**:
  - **App ID + khóa bí mật ứng dụng** – bắt buộc để kết nối OA. Ứng dụng Zalo phải có quyền "gửi tin và thông báo qua OA".
  - **Khóa webhook (OA Secret Key)** – để nhận danh sách người quan tâm OA. Thẻ hiện sẵn **Địa chỉ webhook** để khai báo trên developers.zalo.me.
  - **Ảnh mẫu xin thông tin** – ảnh hiển thị trên mẫu "xin chia sẻ thông tin" (Zalo bắt buộc).

**Các bước – Kết nối OA**

1. Mở Zalo API Explorer (developers.zalo.me → Công cụ → API Explorer), chọn loại **OA Access Token** và ứng dụng của bệnh viện, rồi lấy **refresh token**.
2. Dán refresh token vào ô **Refresh token**. **OA ID** không bắt buộc. Bấm **Kết nối**.
3. EMS gọi Zalo ngay để kiểm tra:
   - Thành công: thẻ chuyển **Đang kết nối**, hiện hạn của access token và refresh token.
   - Zalo từ chối: thẻ báo lỗi và chuyển **Cần kết nối lại**.
4. Không dán refresh token đó vào nơi khác. Khi EMS đã dùng nó, Zalo cấp token mới và token cũ hết hiệu lực.

**Khi gửi tin Zalo**

- Tin Tư vấn chỉ tới được người **đã quan tâm OA** và **có tương tác với OA trong 7 ngày gần nhất**. Nội dung tối đa 2.000 ký tự.
- Zalo báo token hỏng hoặc hết hạn (mã -216, -220): EMS tự làm mới rồi gửi lại một lần.
- Zalo báo quá tải (-32) hoặc gửi thất bại (-200): EMS thử lại sau.
- Các lỗi khác (vd -230: người nhận không tương tác trong 7 ngày; -213: chưa quan tâm OA) không thử lại. Dòng lỗi đỏ ghi mã lỗi kèm diễn giải tiếng Việt.
- Worker tự làm mới token trước khi hết hạn, kể cả khi không có tin nào để gửi. Nhờ vậy refresh token không hết hạn sau 3 tháng.
- **Ngắt kết nối** xóa token đã lưu. Tin Zalo sẽ không gửi được cho tới khi kết nối lại.

#### Mẫu tin ZBS (tính phí)

Tin mẫu ZBS (ZBS Template Message – thay ZNS từ 01/01/2026) gửi qua **số điện thoại gắn Zalo**, tới được cả người chưa quan tâm OA hoặc quá 7 ngày không tương tác, nhưng **Zalo tính phí từng tin** (đơn giá hiện ở cột **Đơn giá**). Nội dung mẫu do Zalo duyệt; EMS chỉ điền các tham số.

**Các bước – Chuẩn bị mẫu**

1. Tạo và gửi duyệt mẫu trên ZBS Account của bệnh viện.
2. Ở thẻ **Mẫu tin ZBS**, bấm **Đồng bộ từ Zalo**. Mẫu Zalo đã duyệt có trạng thái **ENABLE**; mẫu không còn trên Zalo được đánh dấu **Không còn trên Zalo** (không xóa).
3. Bấm **Cách điền** trên mẫu, nhập nội dung cho từng tham số bằng chữ cố định và/hoặc biến:
   - `{{Contact_Name}}` – tên người liên hệ; `{{Customer_Name}}` – tên khách hàng;
   - `{{Message}}` – nội dung nhân viên soạn khi gửi; `{{Today}}` – ngày gửi.
   Tham số bắt buộc phải có cách điền. Quá độ dài tối đa của Zalo sẽ bị cắt.
4. Mẫu có **Dùng được = Có** mới chọn được khi gửi tin.

**Mẫu dự phòng:** bật **Mẫu dự phòng** ở một mẫu (chỉ một mẫu). Khi tin Tư vấn Zalo lỗi vì người nhận chưa quan tâm OA (-213) hoặc không tương tác 7 ngày (-230, -232), EMS đóng tin đó (ghi "đã chuyển sang tin mẫu ZBS") và tự gửi tin mẫu dự phòng tới số điện thoại của người nhận. Không bật mẫu dự phòng thì không phát sinh tin tính phí tự động.

**Khi gửi tin mẫu:** lỗi token (-124) → làm mới và gửi lại một lần; ban đêm 22:00–07:00 (-133), hết hạn mức ngày (-144, -147), lỗi không xác định (-100) → thử lại sau; các lỗi khác (vd số không có Zalo -118, hết số dư ZBS -115) không thử lại.

### Thông báo

![Khung thông báo thu gọn](images/notifications-popup.jpg)

- **Đường dẫn:** bấm biểu tượng chuông trên thanh tiêu đề (khung thu gọn); **Xem tất cả thông báo** hoặc menu **Thông báo** (cuối menu) mở
  danh sách đầy đủ.
- **Quyền:** mọi người dùng đã đăng nhập; mỗi người chỉ thấy thông báo của mình.
- **Nhóm thông báo** (theo loại hồ sơ nguồn, mỗi nhóm một biểu tượng):

  | Nhóm | Gồm |
  | --- | --- |
  | Khiếu nại – Khách hàng | hồ sơ khiếu nại, hồ sơ gửi từ cổng khách hàng |
  | Văn bản | được giao xử lý, đề nghị đọc và xác nhận, hết hạn lưu |
  | Nhân sự – Đào tạo | chứng chỉ sắp hết hạn / thay đổi xác minh, thử việc sắp kết thúc |
  | Ca trực – Chấm công | công bố bảng phân ca, đổi ca, máy chấm công mất kết nối |
  | Thiết bị | giấy kiểm định / hiệu chuẩn sắp hết hiệu lực |
  | Khác | loại hồ sơ chưa xếp nhóm |

- **Chưa đọc / đã đọc:** chưa đọc có nền xanh nhạt, vạch xanh bên trái, chữ đậm và chấm xanh; đã đọc chữ xám, ghi "Đã đọc".
- **Làm gì được:**
  - Trong khung thu gọn: chọn **Tất cả** / **Chưa đọc (n)**, bấm nhóm để lọc (số bên cạnh là số chưa đọc của nhóm), nút ✓ để đánh dấu một
    thông báo đã đọc mà không mở hồ sơ, **Đánh dấu tất cả đã đọc** (khi đang lọc một nhóm: **Đánh dấu nhóm này đã đọc**).
  - Trên danh sách đầy đủ: tìm theo tiêu đề, lọc **Chưa đọc** và **Nhóm**, nút **Đánh dấu đã đọc** từng dòng, **Đánh dấu tất cả đã đọc**.

![Danh sách thông báo đầy đủ](images/notifications.jpg)

**Các bước**

1. Bấm vào một thông báo (trong khung hoặc trên danh sách). Hệ thống đánh dấu đã đọc và mở hồ sơ nguồn (vd văn bản cần đọc, việc cần duyệt).
2. Nếu bạn không còn quyền với hồ sơ đó, hệ thống báo "Bạn không còn quyền mở hồ sơ nguồn."

### Thông báo đẩy lên app di động

Không có màn hình trên web. Khi bạn đăng nhập app EMS trên điện thoại và cho phép nhận thông báo, máy được đăng ký nhận thông báo đẩy:

- App chỉ nhận **câu chung** "Bạn có N thông báo mới" (không chứa dữ liệu nghiệp vụ); số trên biểu tượng app là tổng thông báo chưa đọc. Mở app để xem chi tiết theo quyền.
- **Đăng xuất** trên app sẽ ngừng đẩy thông báo tới máy đó. Gỡ app thì hệ thống tự ngừng khi dịch vụ đẩy báo máy không còn hiệu lực.

## Quy tắc cần nhớ

- Phiên bản mẫu đã phát hành không sửa; sửa bằng cách tạo phiên bản mới (FR-EML-001). Đợt gửi chỉ dùng phiên bản mẫu đang phát hành.
- Nội dung chỉ dùng biến trong danh sách **Biến cho phép**; mọi người nhận phải đủ giá trị biến bắt buộc trước khi chốt (FR-EML-003).
- Nội dung và người nhận được **chốt khi duyệt**; sửa nội dung, tệp hoặc danh sách sau khi chốt/duyệt phải chốt và duyệt lại (FR-EML-007, BR-EML-02, SQ07).
- Gửi thử có đánh dấu riêng và không hoàn tất đợt gửi chính (AC05).
- Gửi tệp đính kèm tới địa chỉ ngoài cần quyền **Gửi email ra ngoài tổ chức**; tệp phải nằm trong quyền tải của bạn (FR-EML-005). Xem trước theo từng người, không gửi tệp cá nhân chung (SQ07).
- **"Nhà cung cấp đã nhận" không phải "Đã tới hộp thư"** – tiếp nhận không đồng nghĩa đã phát hay đã đọc (SQ08).
- Thư **Chưa rõ** (mất phản hồi) **không bao giờ tự gửi lại**; phải đối soát rồi mới chọn "Gửi lại" nếu cần (SQ08, AC14).
- Tin SMS/Zalo chỉ gửi người liên hệ đã đồng ý kênh (xem chương 16).
- Thông báo đẩy chỉ chứa câu chung, không chứa dữ liệu nghiệp vụ (KT-05, chốt 2026-11-14).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Phiên bản mẫu đã phát hành: sửa bằng cách tạo phiên bản mới (FR-EML-001). | Sửa phiên bản đang hoạt động. | Bấm **Phiên bản mới**. |
| Chỉ dùng được phiên bản mẫu đang phát hành (Active). / Mẫu email đã ngừng dùng. | Chọn phiên bản nháp/ngừng dùng. | Phát hành phiên bản hoặc chọn mẫu khác. |
| Biến không nằm trong danh sách được phép: … / Tên biến chỉ gồm chữ không dấu, số và dấu gạch dưới. | Dùng biến chưa khai báo hoặc tên sai. | Thêm biến vào **Biến cho phép** hoặc sửa tên biến. |
| Có người nhận thiếu giá trị biến bắt buộc… (FR-EML-003). | Thiếu giá trị biến. | Xem trước, bổ sung giá trị hoặc loại người nhận. |
| Đợt gửi chưa có người nhận hợp lệ (FR-EML-004). | Danh sách rỗng hoặc toàn địa chỉ lỗi. | Thêm người nhận hợp lệ. |
| Gửi tệp đính kèm tới địa chỉ ngoài hệ thống cần quyền chia sẻ ra ngoài (FR-EML-005). | Thiếu quyền gửi ra ngoài. | Bỏ tệp/địa chỉ ngoài hoặc nhờ người có quyền. |
| Đợt gửi chưa được chốt… / Nội dung, người nhận hoặc tệp không còn khớp bản đã duyệt… | Đã sửa sau khi chốt/duyệt. | Chốt và trình duyệt lại. |
| Đợt gửi chưa được duyệt (FR-EML-007). | Xếp lịch khi chưa duyệt. | Chờ quy trình duyệt xong. |
| Đợt gửi đã xếp lịch, hoàn tất hoặc đã hủy: không sửa… | Sửa đợt đã khóa. | Tạo đợt mới nếu cần. |
| Thời điểm hẹn gửi đã qua. | Chọn giờ trong quá khứ. | Chọn giờ sau hiện tại hoặc để trống để gửi ngay. |
| Địa chỉ email không hợp lệ. / Địa chỉ nhận không hợp lệ (SMS: số điện thoại Việt Nam; Zalo: user id). | Sai địa chỉ. | Sửa địa chỉ ở hồ sơ gốc. |
| Kênh … chưa được cấu hình… – chưa gửi được. | Kênh SMS/Zalo chưa bật. | Báo bộ phận CNTT cấu hình kênh. |
| Chỉ gửi lại tin đã thất bại. | Gửi lại tin chưa lỗi. | Tải lại danh sách. |
| Chỉ đối soát thư có kết quả chưa rõ (Unknown)… | Đối soát thư không ở trạng thái phù hợp. | Chỉ đối soát thư **Chưa rõ – cần đối soát**. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại. | Bấm **Tải lại** rồi thao tác lại. |
