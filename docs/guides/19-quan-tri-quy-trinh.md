# 19. Quản trị hệ thống và quy trình duyệt (SYS)

> **Dành cho:** mọi người duyệt (mục **Việc cần duyệt**, **Trang chủ**); quản trị nghiệp vụ / quản trị hệ thống (cấu hình quy trình duyệt, ủy quyền, nhập dữ liệu, sổ tích hợp); lãnh đạo xem báo cáo quy trình. **Menu:** Trang chủ, Việc cần duyệt, Quản trị hệ thống. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ nền tảng (SYS) cung cấp **quy trình duyệt dùng chung** cho mọi phân hệ: khi bất kỳ hồ sơ nào (văn bản, khóa học, đợt gửi email, khách hàng, kết quả khiếu nại…) được bấm **Trình duyệt**, hệ thống tạo một **hồ sơ trong quy trình** và giao bước duyệt cho đúng người; người duyệt xử lý tại **Việc cần duyệt**. Quản trị cấu hình **quy trình duyệt và các bước** theo từng loại hồ sơ, có phiên bản và ngày hiệu lực. Phân hệ còn có **ủy quyền duyệt**, **nhập dữ liệu từ tệp Excel (xlsx) hoặc CSV**, **cấu hình hệ thống**, **sổ tích hợp** với hệ thống ngoài, **báo cáo quy trình** và **trang chủ tổng quan** theo quyền.

## Các màn hình

### Trang chủ

Không có ảnh chụp riêng.

- **Đường dẫn:** Trang chủ (mục đầu tiên của menu).
- **Quyền:** mọi người dùng; các ô chỉ hiện theo quyền của bạn.
- **Làm gì được:** xem lời chào và các **ô thống kê** chia theo nhóm (Việc của tôi, Nhân lực & phân ca, Nhân sự & chứng chỉ, Công & lương, Đào tạo, Thiết bị, Kho & mua sắm, Tài chính, Khách hàng & khiếu nại, Rủi ro, Dự án, Văn bản, Tổng hợp lãnh đạo, Vận hành hệ thống). Ví dụ: **Việc chờ tôi duyệt**, **Thông báo chưa đọc**, **Văn bản cần đọc và xác nhận**, **Hồ sơ quá hạn SLA**, **Lô nhập dữ liệu chờ ghi**, **Tin tích hợp cần xử lý**.
- Ô có mức độ **Ổn** / **Cần chú ý** / **Cần xử lý ngay** (có biểu tượng và chữ); ô cần xử lý được xếp lên trước trong nhóm.
- **Bấm vào ô** để mở danh sách tương ứng. Bấm **Tải lại** để cập nhật; dòng "Cập nhật lúc …" cho biết thời điểm tính.
- Số liệu tính **trong phạm vi dữ liệu bạn được xem**. Nếu một phân hệ lỗi, trang báo "Chưa tính được số liệu của: …. Các ô khác vẫn đúng."

### Việc cần duyệt

![Việc cần duyệt](images/approvals.jpg)

- **Đường dẫn:** Việc cần duyệt (ngay dưới Trang chủ).
- **Quyền:** `SYS.WorkflowTask.Decide` (Duyệt hồ sơ được giao).
- **Làm gì được:** xem các bước duyệt giao cho bạn và các bước của người đã **ủy quyền** cho bạn (cột **Ủy quyền** có nhãn tím). Chọn hiển thị **Chờ xử lý** (mặc định) hoặc **Hoàn tất** (việc đã quyết). Cột: **Loại hồ sơ**, **Hồ sơ** (bấm để mở hồ sơ gốc), **Bước**, **Nhận lúc**, **Ủy quyền**, **Trạng thái**.

**Các bước – Ra quyết định**

1. Bấm vào cột **Hồ sơ** để mở và đọc kỹ hồ sơ gốc.
2. Quay lại, bấm một trong ba nút:
   - **Duyệt** – đồng ý; quy trình chuyển bước tiếp theo hoặc kết thúc.
   - **Trả bổ sung** – trả về người trình để sửa rồi trình lại.
   - **Từ chối** – không đồng ý; quy trình kết thúc.
3. Nhập **Lý do / ý kiến** – bắt buộc khi **Từ chối** hoặc **Trả bổ sung** – rồi bấm nút xác nhận. Hệ thống báo "Đã ghi nhận quyết định."
4. Khi không còn việc, màn hình hiện "Không có việc nào đang chờ bạn."

- **Trạng thái bước:** **Chờ xử lý** (đến lượt bạn), **Chờ bước trước**, **Hoàn tất**. **Quyết định:** **Đã duyệt**, **Trả bổ sung**, **Từ chối**.

### Quy trình duyệt

![Cấu hình quy trình duyệt](images/sys-workflows.jpg)

- **Đường dẫn:** Quản trị hệ thống → Quy trình duyệt
- **Quyền:** `SYS.WorkflowDefinition.Read` (Xem quy trình duyệt) để xem; `SYS.WorkflowDefinition.Manage` (Cấu hình quy trình duyệt) để tạo, sửa, kích hoạt, ngừng quy trình và bước.
- **Làm gì được:** xem danh sách quy trình (**Mã**, **Tên**, **Loại hồ sơ**, **Trạng thái**), bấm **Phiên bản** để xem/soạn các phiên bản; **Kích hoạt** / **Ngừng sử dụng** quy trình. Mỗi loại hồ sơ chỉ có một quy trình đang dùng.

**Các bước – Tạo quy trình**

1. Bấm **Thêm mới**, nhập **Mã**, **Tên**, chọn **Loại hồ sơ** (vd `Document – Văn bản`) → **Lưu**.
2. Bấm **Phiên bản** → **Tạo phiên bản nháp**.
3. Chọn **Hiệu lực từ** (ngày giờ). Tích **Không cho người lập/người trình duyệt bước cuối (BR-WF-01)** nếu cần.
4. Bấm **Thêm bước** cho từng bước duyệt, nhập:
   - **Mã bước** (không trùng), **Tên bước**;
   - **Thứ tự** – các bước **cùng thứ tự chạy song song** và đều phải duyệt;
   - **Áp dụng khi số tiền ≥** – bỏ trống nếu luôn áp dụng (dùng cho hồ sơ có số tiền);
   - **Chỉ áp dụng cho loại** – bỏ trống nếu áp dụng cho mọi loại. Với văn bản, nhập **mã loại văn bản** (vd `QD`, `CV`) để loại quan trọng đi nhiều cấp hơn;
   - **Người duyệt**: **Theo cấp quản lý** (chọn **Cấp**), **Theo vai trò** (chọn **Vai trò**), **Quản lý đơn vị người trình**, hoặc **Tài khoản cụ thể** (chọn **Tài khoản**).

   Các **Cấp** tính theo đơn vị công tác chính của người trình lúc trình:

   | Cấp | Người duyệt |
   | --- | --- |
   | Trưởng khoa/phòng | Trưởng đơn vị của người trình: người giữ chức danh **Trưởng** (Tổ chức → Chức danh → Vai trò lãnh đạo); chưa có thì người phụ trách đơn vị. Trưởng vắng → mọi **Phó**, một người duyệt là xong. |
   | Trưởng đơn vị cấp trên | Trưởng (hoặc phó khi trưởng vắng) của đơn vị cha gần nhất **có** lãnh đạo (cấp trống thì đi tiếp lên trên). |
   | Trưởng đơn vị cấp cao nhất | Trưởng (hoặc phó khi trưởng vắng) của đơn vị gốc trên cây tổ chức (vd Ban Giám đốc). |
   | Trưởng chi nhánh | Người phụ trách chi nhánh của đơn vị (đặt ở **Tổ chức → Chi nhánh → Người phụ trách**). |

   **Lãnh đạo tự trình** (chốt 2026-11-28): trưởng hoặc phó của đơn vị công tác chính tự trình thì hồ sơ được **duyệt luôn** (ghi nhật ký "Auto_Approve – Lãnh đạo đơn vị trình"). Bật **Bắt buộc cả khi lãnh đạo trình** ở bước nào thì bước đó vẫn phải duyệt; kết hợp **Chỉ áp dụng cho loại** = `QD` để Quyết định luôn trình lên cấp trên.

   Nút **Mẫu: duyệt theo cấp** (cạnh **Thêm bước**) tạo sẵn chuỗi 1–4 cấp tuần tự, thay các bước đang có: cấp dưới duyệt xong mới chuyển lên cấp trên.
5. **Lưu**. Kiểm tra lại rồi bấm **Kích hoạt** trên phiên bản nháp.
6. Muốn đổi quy trình: tạo phiên bản nháp mới rồi kích hoạt. Phiên bản không dùng nữa: **Ngừng áp dụng**.

> Kích hoạt: áp dụng cho hồ sơ trình từ ngày hiệu lực; hồ sơ đang chạy giữ phiên bản cũ.

- **Trạng thái phiên bản:** **Nháp** (sửa được), **Đang hoạt động** (bất biến), **Ngừng dùng**.

**Chế độ duyệt theo loại hồ sơ** (chốt 2026-11-28, cuối màn Quy trình duyệt):

| Chế độ | Ý nghĩa |
| --- | --- |
| Theo quy trình | Dùng đủ các bước của quy trình đang hoạt động (mặc định). |
| Tối đa 1 / 2 / 3 cấp | Chỉ dùng 1, 2 hoặc 3 cấp đầu của quy trình. |
| Tắt duyệt | Nút **Trình duyệt** đổi thành **Xác nhận**; hồ sơ được duyệt ngay (vẫn kiểm tra nghiệp vụ, ghi nhật ký "Auto_Approve"). |

- Công tắc chung **Trình duyệt (toàn hệ thống)** ở **Cấu hình hệ thống → Trình duyệt & trình ký**: chọn **Off** thì mọi loại hồ sơ đều duyệt ngay.
- Đổi chế độ chỉ áp dụng cho hồ sơ trình **sau đó**; hồ sơ đang duyệt vẫn theo quy trình cũ.
- Loại hồ sơ vẫn cần một quy trình đang hoạt động (kể cả khi tắt duyệt) để ghi dấu vết.

### Hồ sơ đang trình

![Hồ sơ trong quy trình](images/sys-instances.jpg)

- **Đường dẫn:** Quản trị hệ thống → Hồ sơ đang trình
- **Quyền:** `SYS.WorkflowInstance.Read` (Xem hồ sơ trình duyệt) để xem; `SYS.WorkflowInstance.Create` (Trình / rút hồ sơ duyệt) để rút; `SYS.WorkflowInstance.Cancel` (Hủy hồ sơ trình duyệt); `SYS.WorkflowInstance.Manage` (Điều chỉnh người duyệt).
- **Làm gì được:** tìm, lọc theo trạng thái và loại hồ sơ; cột **Loại hồ sơ**, **ID hồ sơ** (bấm để mở), **Trạng thái**, **Tạo lúc**. Bấm **Chi tiết** để xem bảng **Các bước đã giao**: Bước, **Người được giao** (kèm "Ủy quyền" nếu quyết thay), Trạng thái, **Quyết định**, Lý do, **Quyết định lúc**.

**Các bước**

1. **Rút hồ sơ**: người trình rút hồ sơ đang chạy để sửa, nhập lý do.
2. **Hủy quy trình**: hủy hồ sơ đang chạy, nhập lý do.
3. **Xác định lại người duyệt**: dùng khi hồ sơ **Đã trình** nhưng bị **giữ chờ** vì thiếu người duyệt (vd đơn vị chưa có trưởng phòng, vai trò chưa có người). Bổ sung cấu hình/người phụ trách trước, rồi bấm nút này.

- **Trạng thái:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Mới tạo, chưa trình. |
| **Đã trình** | Đã trình; nếu chưa có bước nào được giao là đang giữ chờ do thiếu người duyệt. |
| **Đang duyệt** | Đang chờ người duyệt quyết định. |
| **Đã duyệt** | Mọi bước đã duyệt; hồ sơ gốc đổi trạng thái theo phân hệ. |
| **Từ chối** | Bị từ chối. |
| **Cần bổ sung** | Bị trả bổ sung; người trình sửa và trình lại. |
| **Đã hủy** | Bị rút hoặc hủy. |

### Báo cáo quy trình

![Báo cáo quy trình](images/sys-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Quy trình duyệt
- **Quyền:** `SYS.WorkflowInstance.Report` (Xem báo cáo duyệt).
- **Làm gì được:** chọn khoảng ngày (mặc định đầu tháng đến hôm nay); xem **Tổng**, số **Quy trình đang giữ chờ do thiếu người duyệt**; bảng loại hồ sơ × trạng thái; **Thời gian xử lý** (Đã kết thúc, TB (giờ)); **Theo đơn vị người trình** (Tổng, Đang chạy, Đã duyệt, Từ chối/trả lại, Đã hủy); **Hàng chờ hiện tại** (Bước, Người được giao, Đang chờ, Chờ lâu nhất (ngày)). Nút **Tải CSV Summary / Units / Queue** để tải số liệu.

### Ủy quyền

![Ủy quyền duyệt](images/sys-delegations.jpg)

- **Đường dẫn:** Quản trị hệ thống → Ủy quyền
- **Quyền:** `IAM.Delegation.Read` (Xem ủy quyền) để xem; `IAM.Delegation.Manage` (Quản lý ủy quyền) để tạo và thu hồi.
- **Làm gì được:** lọc theo người dùng, tích **Chỉ đang hiệu lực**; cột **Người ủy quyền**, **Người được ủy quyền**, **Phạm vi**, **Hiệu lực từ**, **Đến**, **Trạng thái**.

**Các bước – Tạo ủy quyền** (vd trưởng khoa đi công tác)

1. Bấm **Thêm mới**.
2. Chọn **Người ủy quyền** và **Người được ủy quyền** (không ủy quyền cho chính mình; người nhận không bị khóa).
3. Nhập **Phạm vi**: `All` (Tất cả loại hồ sơ) hoặc mã một loại hồ sơ có quy trình (vd `Document`, `Purchase_Order`).
4. Chọn khoảng **Hiệu lực từ – đến** (ngày kết thúc sau ngày bắt đầu) → **Lưu**.
5. Kết thúc sớm: bấm **Thu hồi** (không xóa, giữ lịch sử).

- Trong thời gian hiệu lực, người được ủy quyền thấy việc **đang chờ** của người ủy quyền trong **Việc cần duyệt** và quyết thay; hệ thống ghi nhận cả hai người. Không ủy quyền nối tiếp.
- **Trạng thái:** **Đang hoạt động**, **Đã thu hồi**.

### Nhập dữ liệu

![Nhập dữ liệu từ tệp](images/sys-imports.jpg)

- **Đường dẫn:** Quản trị hệ thống → Nhập dữ liệu
- **Quyền:** `SYS.ImportBatch.Read` (Xem lô nhập dữ liệu) để xem; `SYS.ImportBatch.Create` (Nhập dữ liệu hàng loạt) để kiểm tra, ghi, hủy lô. Mỗi loại nhập còn cần quyền nghiệp vụ riêng (vd nhập nhân viên cần quyền tạo nhân viên); loại thiếu quyền hiện mờ kèm "(cần quyền …)".
- **Làm gì được:** nhập tệp Excel (xlsx) theo mẫu hoặc CSV, hai bước – kiểm tra trước, ghi sau; xem danh sách **Lô nhập** (có **Xuất Excel**).

**Các bước**

1. Chọn **Loại nhập** (vd `Employee` – nhân viên, `Attendance_Raw` – dữ liệu chấm công). Phần **Cột của mẫu** liệt kê cột; cột có dấu * là bắt buộc.
2. Bấm **Tải mẫu Excel** (khuyến nghị): trang **Dữ liệu** có dòng tiêu đề – cột tô cam là bắt buộc, rê chuột lên ô tiêu đề để xem ghi chú; trang **Hướng dẫn** mô tả từng cột. Điền từ dòng 2, **không đổi tên hay xóa dòng tiêu đề**; cột ngày nhập dạng ngày (vd 1990-05-01). Vẫn dùng được **Tải mẫu CSV** (lưu CSV mã hóa UTF-8).
3. **Chọn tệp** (xlsx hoặc CSV) → bấm **Tải tệp và kiểm tra**. Bước này **chưa ghi dữ liệu**; kết quả hiện **Tổng dòng**, **Dòng hợp lệ**, **Dòng lỗi** và bảng lỗi theo **Dòng**.
4. Có dòng lỗi: bấm **Tải tệp lỗi** (cùng định dạng tệp đã nhập; cột **Dòng** là số dòng trong tệp gốc, cột **Lỗi** mô tả lỗi), sửa rồi kiểm tra lại (hoặc chấp nhận chỉ ghi dòng hợp lệ).
5. Bấm **Ghi dữ liệu** → xác nhận. Hệ thống ghi các dòng hợp lệ (phải gửi lại **đúng tệp** đã kiểm tra).
6. Lô đã kiểm tra mà không muốn ghi: bấm **Hủy** trong danh sách lô.

- **Trạng thái lô:** **Đã kiểm tra**, **Đang ghi**, **Hoàn tất**, **Đã hủy**. Danh sách lô có **Tổng dòng**, **Dòng đã ghi**.

### Cấu hình hệ thống

![Cấu hình hệ thống](images/sys-settings.jpg)

- **Đường dẫn:** Quản trị hệ thống → Cấu hình hệ thống
- **Quyền:** `SYS.Setting.Read` (Xem cấu hình hệ thống) để xem; `SYS.Setting.Manage` (Sửa cấu hình hệ thống – quyền nhạy cảm) để sửa.
  Từ 2026-12-06: đổi **khóa bí mật**, **địa chỉ dịch vụ ngoài** (http/https) và **máy chủ SMTP** cần thêm `SYS.Setting.ManageIntegration`
  (Sửa cấu hình tích hợp và khóa bí mật – nhạy cảm, chỉ vai trò toàn quyền) vì cấu hình áp dụng cho toàn hệ thống.
  Địa chỉ dịch vụ ngoài mà máy chủ gửi kèm khóa bí mật (**SmartCA**, **API ngân hàng**, **SMS**) phải là **https** và không trỏ vào mạng nội bộ / chính máy chủ
  (máy chủ SMTP vẫn được dùng IP nội bộ).
- **Làm gì được:** sửa tham số kết nối dịch vụ bên ngoài theo nhóm: **Email (SMTP)**, **SMS**, **Zalo OA**, **Thông báo đẩy (app)**, **Máy chấm công**, **Chấm công khuôn mặt**, **Ngân hàng (chi lương)**, **Bản đồ (Google Maps)**, **Khảo sát hài lòng**, **Thông báo trong EMS**, **Xuất / nhập tệp**, **Văn bản báo cáo**, **Ký số VNPT SmartCA**, **Trình duyệt & trình ký**. Nhóm **Chấm công khuôn mặt** xem chương [04](04-cham-cong.md) (ADR-0014); nhóm **Ngân hàng (chi lương)** xem chương [05](05-tien-luong.md) (ADR-0016). Giá trị lưu ở đây **áp dụng ngay** (Worker nhận sau tối đa 30 giây) và **được ưu tiên** hơn biến môi trường trên máy chủ.
- Nhãn cạnh mỗi tham số cho biết giá trị đang lấy từ đâu: **Đặt trên màn hình**, **Biến môi trường**, **Mặc định**, **Chưa đặt**. Dưới ô nhập có tên biến môi trường tương ứng (vd `Email__Smtp__Host`).
- **Mật khẩu, khóa bí mật** (mật khẩu SMTP, khóa API SMS, khóa bí mật Zalo…): được mã hóa trước khi lưu và **không bao giờ hiện lại** – ô nhập chỉ báo "Đã đặt – để trống để giữ nguyên". Cần quản trị máy chủ đặt khóa chủ `Settings__MasterKey`; chưa đặt thì màn hình báo vàng và chỉ lưu được tham số thường.

**Các bước**

1. Sửa các ô cần đổi trong một nhóm → bấm **Lưu** của nhóm đó. Giá trị sai kiểu (vd cổng ngoài 1–65535, địa chỉ không phải http/https, email sai) bị báo lỗi ngay, không lưu gì.
2. Muốn dùng lại biến môi trường / mặc định: tích **Bỏ giá trị trên màn hình** dưới tham số → **Lưu**.
3. Mỗi lần lưu được ghi nhật ký (giá trị thường ghi đầy đủ, khóa bí mật chỉ ghi "đã đổi").
4. **Gửi thử** (thẻ Email (SMTP), SMS, Zalo OA): sau khi **Lưu**, bấm **Gửi thử** → nhập địa chỉ email / số điện thoại / Zalo user id nhận thử (Zalo theo số điện thoại cần chọn một mẫu ZBS đã được Zalo duyệt – tính phí) → **Gửi thử**. Hệ thống gửi một tin nội dung cố định "EMS gửi thử cấu hình lúc …" qua đúng cấu hình đã lưu; Worker gửi trong khoảng 1 phút. Kết quả: thư xem ở **Email → Đợt gửi email** (đợt "[EMS] Thư gửi thử cấu hình"), tin SMS/Zalo xem ở **Tin SMS / Zalo OA** (lỗi của nhà cung cấp hiện ở cột lỗi). Cần quyền `SYS.Setting.Manage`.

**Nhóm Văn bản báo cáo** (thể thức Nghị định 30/2020 cho báo cáo, danh sách xuất Excel/PDF):

| Tham số | Ý nghĩa | Ví dụ |
| --- | --- | --- |
| Cơ quan chủ quản | Dòng trên tên cơ quan (viết hoa); để trống nếu không có | SỞ Y TẾ HÀ NỘI |
| Tên cơ quan ban hành | Để trống → dùng tên công ty | BỆNH VIỆN HỮU NGHỊ |
| Chữ viết tắt trong ký hiệu | Ghép sau ký hiệu loại văn bản: `Số: …/BC-BVHN` | BVHN |
| Địa danh | Trước ngày tháng: "Hà Nội, ngày 05 tháng 01 năm 2026" | Hà Nội |
| Thẩm quyền ký | Ghi khi ký thay; để trống khi thủ trưởng ký trực tiếp | KT. GIÁM ĐỐC |
| Chức vụ người ký | Dưới thẩm quyền ký | GIÁM ĐỐC / PHÓ GIÁM ĐỐC |
| Nơi nhận | Mỗi nơi cách nhau bởi dấu `;` | Ban Giám đốc;Lưu: VT |

Người lập biểu là người bấm tải tệp; ngày văn bản là ngày tải. Ô **Số** để trống để văn thư ghi khi đăng ký văn bản.

**Nhóm Ký số VNPT SmartCA** (ADR-0007 – ký văn bản DOC và báo cáo PDF):

| Tham số | Ý nghĩa |
| --- | --- |
| Chế độ | **Tắt**; **Giả lập** (chứng thư thử, KHÔNG có giá trị pháp lý – chỉ để thử quy trình); **Gửi thật** (ký qua VNPT SmartCA) |
| Địa chỉ dịch vụ | UAT `https://rmgateway.vnptit.vn/sca/sp769` (mặc định) – production `https://gwsca.vnpt.vn/sca/sp769` |
| sp_id, sp_password | Tài khoản đối tác VNPT cấp khi bệnh viện đăng ký tích hợp; sp_password là khóa bí mật |
| Thời gian chờ người ký xác nhận | Mặc định 300 giây |

Khi đã bật: các báo cáo có thêm nút **Ký số PDF** cạnh **Tải PDF** – nhập số định danh SmartCA, xác nhận trên app VNPT SmartCA theo mã giao dịch hiện trên màn hình, rồi **Tải tệp đã ký**. Các lượt ký của bạn xem lại ở menu tài khoản → **Ký số của tôi** (chỉ bạn tải được tệp đã ký). Worker đọc lại cấu hình sau tối đa 30 giây – lượt ký gửi ngay sau khi bật sẽ chờ tới khi Worker thấy cấu hình mới.

**Nhóm Trợ lý AI** (ADR-0017 – khung chat Claude cho nhân viên):

| Tham số | Ý nghĩa |
| --- | --- |
| Bật trợ lý AI | Mặc định **Tắt**. Tắt hoặc chưa có khóa API thì nút trợ lý bị ẩn với mọi người |
| Khóa API Claude (Anthropic) | Khóa bí mật, tạo ở console.anthropic.com bằng tài khoản của bệnh viện; cần `SYS.Setting.ManageIntegration`. Có thể đặt bằng biến môi trường `Assistant__ApiKey` |
| Mô hình | `claude-opus-5-5` (mặc định, mạnh nhất) / `claude-sonnet-5-5` (nhanh, rẻ hơn khoảng một nửa) / `claude-haiku-5-5` (rẻ nhất) |
| Số câu hỏi mỗi người mỗi ngày | Mặc định 50 (1–1000), tính theo ngày giờ Việt Nam; lượt lỗi không tính |

Trợ lý chỉ có công cụ **đọc**: tìm trong hướng dẫn sử dụng, các ô trang chủ của người hỏi (bỏ mọi ô lương) và việc chờ người đó duyệt – luôn theo đúng quyền của người hỏi. Không gửi lương, CCCD, số tài khoản, dữ liệu sinh trắc. **Câu hỏi được gửi tới Anthropic (nước ngoài)** – bệnh viện cần đồng ý việc này trước khi bật.
Mỗi lượt ghi **Nhật ký** (`Assistant.Ask` / `Assistant.Failed`): người hỏi, mô hình, công cụ đã dùng, số token – **không** lưu nội dung câu hỏi, câu trả lời. Chi phí theo dõi ở trang Usage của console.anthropic.com.

Không có trên màn hình (chỉ đặt ở biến môi trường vì liên quan khởi động và bảo mật lõi): chuỗi kết nối CSDL, khóa ký đăng nhập, cấu hình OIDC, thư mục tệp, khóa chủ.

### Thư viện ngôn ngữ

![Thư viện ngôn ngữ](images/sys-languages.jpg)

- **Đường dẫn:** Quản trị → Thư viện ngôn ngữ.
- **Quyền:** `SYS.Language.Manage`.
- **Làm gì được:** xem mọi chữ hiển thị của **Máy chủ**, **Web**, **App** theo ngôn ngữ: **Khóa**, **Tiếng Việt gốc**, **Bản gốc**, **Đang dùng**.
  - Lọc theo **Nguồn chữ**, tìm theo khóa hoặc nội dung, tích **Chỉ mục đã sửa**.
  - **Sửa** → nhập **Bản sửa** (giữ nguyên các chỗ trống như {0}, {1} của câu gốc) → OK. Bản sửa thắng bản dịch gốc đi kèm phần mềm.
  - **Bỏ bản sửa** để dùng lại bản gốc (không xóa lịch sử – có nhật ký).
- **Áp dụng:** chữ của máy chủ áp dụng ngay; web và app áp dụng khi người dùng mở lại trang/app.

### Công cụ quản trị (vượt quyền)

![Công cụ quản trị](images/sys-admin-tools.jpg)

- **Đường dẫn:** Quản trị hệ thống → Công cụ quản trị
- **Quyền** (nhạy cảm, chỉ tác dụng khi phạm vi **toàn công ty**, không vai trò nào có sẵn – một quản trị khác phải cấp):

| Mức | Quyền | Làm được |
| --- | --- | --- |
| 1 – Tra cứu | `SYS.Override.Read` | Xem mọi bảng dữ liệu của công ty (chỉ đọc). |
| 2 – Gỡ kẹt quy trình | `SYS.Override.Workflow` | Gồm mức 1; xem **Hồ sơ kẹt**, giao lại bước duyệt, hủy quy trình, tính lại người duyệt. |
| 3 – Sửa dữ liệu | `SYS.Override.Edit` | Gồm mức 1–2; sửa trường và trạng thái của mọi bản ghi; **Tài khoản**: mở khóa, cấp vai trò khẩn cấp có thời hạn. |

- **Làm gì được:**
  - **Tra cứu dữ liệu**: chọn bảng (nhóm theo phân hệ, có mô tả tiếng Việt) → tìm theo mã, tên hoặc ID → **Mở**. Lần mở đầu tiên hỏi **Lý do tra cứu**; lý do này được ghi nhật ký mỗi lần mở bản ghi trong phiên. Trường nhạy cảm (vd số định danh) hiện "Bị che" nếu thiếu quyền riêng của phân hệ; bảng lương, khiếu nại, sự cố hạn chế cần quyền riêng mới mở được.
  - **Sửa dữ liệu** (mức 3): trong bản ghi bấm **Sửa dữ liệu** → sửa các ô → nhập **Lý do sửa** → **Lưu**. Đổi trạng thái phải xác nhận thêm. Cảnh báo: sửa trực tiếp **không chạy quy tắc nghiệp vụ** (số dư, tổng tiền… không tự tính lại).
  - **Hồ sơ kẹt** (mức 2): hồ sơ thiếu người duyệt, người được giao bị khóa, hoặc chờ quá số ngày (mặc định 3). Nút **Giao lại** (chọn người duyệt mới + lý do), **Tính lại người duyệt**, **Hủy quy trình**.
  - **Tài khoản** (mức 3): **Mở khóa**, **Vai trò khẩn cấp** (chọn vai trò, **Hiệu lực đến** bắt buộc, lý do).
  - **Nhật ký vượt quyền**: mọi lần xem/sửa/gỡ kẹt bằng công cụ, người thực hiện, lý do, giá trị trước/sau.
- **Không làm được:** xóa bản ghi; sửa nhật ký kiểm toán, mật khẩu, khóa bí mật; sửa bảng chỉ thêm; sửa cấu hình hệ thống (dùng màn Cấu hình hệ thống); sửa tài khoản, vai trò, ủy quyền của **chính mình** hay quyền của vai trò mình đang giữ.

### Sổ tích hợp

![Sổ tích hợp](images/sys-integration.jpg)

- **Đường dẫn:** Quản trị hệ thống → Sổ tích hợp
- **Quyền:** `SYS.IntegrationMessage.Read` (Xem tin tích hợp) để xem; `SYS.IntegrationMessage.Reconcile` (Đối soát tin tích hợp) để đối soát.
- **Làm gì được:** xem nhật ký tin trao đổi với hệ thống ngoài: **Hệ thống**, **Mã sự kiện ngoài**, **Chiều** (Nhận vào / Gửi ra), **Số lần thử**, **Trạng thái**, **Lúc**. Mặc định lọc **Cần đối soát**.

**Các bước – Đối soát tin lỗi**

1. Tìm tin **Cần đối soát**, kiểm tra với hệ thống ngoài.
2. Bấm **Đối soát**. Giữ tích **Cho nạp lại (bỏ chọn = đóng không nạp lại)** nếu muốn hệ thống xử lý lại; bỏ tích để đóng.
3. Nhập **Lý do** (bắt buộc) → **Lưu**.

- **Trạng thái:** **Đang xử lý**, **Đã xử lý**, **Cần đối soát**, **Cho nạp lại**, **Đã giải quyết**.

## Quy tắc cần nhớ

- Công cụ quản trị vượt quyền (chốt 2026-11-28, ADR-0009): mọi thao tác **bắt buộc lý do**, ghi **Nhật ký vượt quyền**, áp dụng ngay; không xóa, không sửa nhật ký kiểm toán; dữ liệu lương/hạn chế vẫn cần quyền riêng.

- Duyệt gắn với **phiên bản hồ sơ** lúc trình: hồ sơ bị sửa sau khi trình thì không duyệt được bản cũ – phải trả bổ sung để trình lại (BR-WF-01).
- Người lập hoặc người trình **không được tự duyệt bước cuối**, kể cả khi quyết thay theo ủy quyền (FR-SYS-004).
- **Từ chối** hoặc **Trả bổ sung** phải có lý do; không duyệt lặp một bước (FR-SYS-003).
- Người duyệt được xác định cho mọi bước **ngay lúc trình**; thiếu người duyệt ở bất kỳ bước nào thì hồ sơ **giữ chờ** và báo quản trị (FR-SYS-004).
- Duyệt **theo cấp quản lý** (chốt 2026-11-28): cấp mà người được xác định **là chính người trình**, hoặc **đã duyệt ở cấp trước**, thì tự bỏ qua (vd trưởng khoa tự trình → đi thẳng lên cấp trên). Bỏ qua hết các cấp → giữ chờ như thiếu người duyệt.
- Hồ sơ đã trình hiện dòng **Quy trình duyệt – Đang chờ: (người duyệt) (bước n/N)** trong chi tiết; rê chuột để xem từng bước. Thông báo "Chưa xác định được người duyệt" nghĩa là cấu hình thiếu người phụ trách hoặc vai trò chưa có ai.
- Phiên bản quy trình đã kích hoạt là bất biến; thay đổi bằng phiên bản mới, có ngày hiệu lực; hồ sơ đang chạy giữ phiên bản cũ (FR-SYS-002). Mỗi loại hồ sơ một quy trình đang dùng.
- Ma trận người duyệt theo cấp quản lý / vai trò / quản lý đơn vị người trình / tài khoản cụ thể, có điều kiện theo số tiền và theo loại hồ sơ (NV-02, chốt 2026-11-28).
- Ủy quyền có thời hạn, phạm vi `All` hoặc một loại hồ sơ; không ủy quyền cho chính mình; thu hồi không xóa (FR-IAM-006).
- Nhập dữ liệu: hai bước kiểm tra → ghi; tệp ghi phải trùng mã băm với tệp đã kiểm tra; một tệp không nạp hai lần (FR-SYS-006).
- Tin tích hợp lỗi phải qua đối soát có lý do trước khi nạp lại hoặc đóng (BR-INT-01, NFR-INT-001).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Từ chối hoặc trả bổ sung phải có lý do (FR-SYS-003). | Bỏ trống lý do. | Nhập **Lý do / ý kiến**. |
| Người lập hoặc người trình không được tự duyệt bước cuối (FR-SYS-004). | Bạn là người lập/trình hồ sơ. | Để người duyệt khác quyết định. |
| Hồ sơ đã thay đổi sau khi trình; không thể duyệt phiên bản cũ – trả bổ sung để trình lại (BR-WF-01). | Hồ sơ bị sửa sau khi trình. | Bấm **Trả bổ sung**; người trình trình lại. |
| Bước này không còn chờ quyết định (đã quyết, chưa tới lượt hoặc quy trình đã kết thúc). | Việc đã được xử lý/chưa tới lượt. | Bấm **Tải lại**. |
| Bạn không được giao bước này và không có ủy quyền còn hiệu lực từ người được giao (FR-IAM-006). | Ủy quyền đã hết hạn/thu hồi. | Liên hệ người được giao hoặc quản trị. |
| Chưa có quy trình đang hiệu lực cho loại hồ sơ này. | Chưa cấu hình/kích hoạt quy trình. | Quản trị tạo và kích hoạt quy trình cho loại hồ sơ. |
| Không có bước duyệt nào áp dụng cho hồ sơ này theo phiên bản quy trình hiện hành. | Mọi bước có điều kiện số tiền không khớp. | Quản trị bổ sung bước áp dụng chung. |
| Hồ sơ đang có quy trình duyệt chưa kết thúc. | Trình lại khi đang duyệt. | Chờ kết quả hoặc rút hồ sơ trước. |
| Chỉ người trình được rút hồ sơ. | Người khác bấm rút. | Nhờ người trình, hoặc người có quyền hủy. |
| Phiên bản quy trình đã kích hoạt là bất biến; tạo phiên bản mới (FR-SYS-002). | Sửa phiên bản đang hoạt động. | Bấm **Tạo phiên bản nháp**. |
| Loại hồ sơ này đã có một quy trình đang dùng. | Tạo/kích hoạt quy trình thứ hai cùng loại. | Sửa quy trình sẵn có bằng phiên bản mới. |
| Bước '…': vai trò '…' không tồn tại hoặc đã ngừng. / có tài khoản không tồn tại hoặc đang bị khóa. / Trùng mã bước '…'. | Cấu hình bước sai. | Sửa bước theo thông báo. |
| Không thể ủy quyền cho chính mình. / Người được ủy quyền đang bị khóa. / Phạm vi ủy quyền '…' không hợp lệ… | Thông tin ủy quyền sai. | Chọn người khác; nhập `All` hoặc đúng mã loại hồ sơ. |
| Tệp phải là xlsx theo mẫu hoặc CSV mã hóa UTF-8. / Thiếu cột bắt buộc: … / Cột không có trong mẫu: … | Tệp sai định dạng hoặc đã đổi dòng tiêu đề. | Tải lại **mẫu Excel**, điền đúng cột (giữ nguyên dòng tiêu đề). |
| Tệp gửi khi xác nhận khác tệp đã kiểm tra (mã băm không khớp)… | Đổi tệp giữa hai bước. | Tải lên và kiểm tra lại. |
| Tệp này đã được nạp trong lô …; không nạp lại. | Nạp trùng tệp. | Kiểm tra lô cũ. |
| Sự kiện đang chờ đối soát; chỉ nạp lại sau khi được cho phép (BR-INT-01). | Tin chưa đối soát. | Đối soát và tích **Cho nạp lại**. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại. | Bấm **Tải lại** rồi thao tác lại. |
