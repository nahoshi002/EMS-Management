# 07. Thiết bị (AST)

> **Dành cho:** phòng Vật tư – Thiết bị y tế, kỹ sư thiết bị, điều dưỡng trưởng/khoa phòng sử dụng thiết bị, người đặt lịch dùng máy. **Menu:** Thiết bị. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Thiết bị lưu hồ sơ từng thiết bị (máy thở, monitor, máy siêu âm…) theo **nhóm thiết bị**, và theo dõi toàn bộ đời sống của thiết bị: phát hành hồ sơ, **bàn giao** cho khoa/phòng hoặc người dùng, **đặt lịch – bắt đầu – kết thúc sử dụng**, **báo hỏng/bảo trì**, và cuối cùng là **thanh lý**. Mỗi thiết bị có hai loại trạng thái độc lập: **Vòng đời** (Nháp → Đang hoạt động → Đã thanh lý) và **Tình trạng kỹ thuật** (Hoạt động tốt / Hỏng / Đang bảo trì). Khi đặt lịch hoặc bắt đầu dùng, hệ thống tự kiểm tra giấy kiểm định/hiệu chuẩn (xem chương 08) và chặn nếu thiết bị chưa đủ điều kiện.

## Các màn hình

### Thiết bị

![Danh sách thiết bị](images/ast-equipment.jpg)

- **Đường dẫn:** Thiết bị → Thiết bị
- **Quyền:** `AST.Equipment.Read` (Xem thiết bị) để xem; `AST.Equipment.Create` (Tạo hồ sơ thiết bị) để thêm; `AST.Equipment.Update` (Sửa hồ sơ thiết bị) để sửa; `AST.Equipment.Submit` (Trình duyệt thiết bị) để trình duyệt hồ sơ nháp; `AST.Equipment.Dispose` (Đề nghị thanh lý thiết bị) để trình thanh lý; `AST.Equipment.TechnicalStatus` (Cập nhật tình trạng kỹ thuật) để đổi tình trạng; `AST.Equipment.Report` (Xem báo cáo thiết bị) để tải báo cáo.
- **Làm gì được:**
  - Lọc theo **Nhóm thiết bị**, **Đơn vị**, **Vòng đời**, **Tình trạng kỹ thuật**; tìm theo mã/tên.
  - Các cột: Mã, Tên, Nhóm thiết bị, Model, Số sê-ri, Tình trạng kỹ thuật, Vòng đời, Thao tác (**Chi tiết**, **Sửa**).
  - Người có quyền báo cáo thấy ba nút **Tải CSV · Statuses** (thiết bị theo tình trạng), **Tải CSV · Due** (bảo trì phòng ngừa sắp/đã quá hạn trong 30 ngày tới), **Tải CSV · Costs** (chi phí bảo trì/sửa chữa đã hoàn thành trong tháng).

**Thêm hồ sơ thiết bị:**

1. Bấm **Thêm mới**.
2. Chọn **Nhóm thiết bị**, nhập **Mã** (tối đa 50 ký tự), **Tên**, **Model**, **Số sê-ri**.
3. Bấm **Lưu**. Hồ sơ ở **Nháp** và khung chi tiết tự mở.
4. Kiểm tra lại rồi bấm **Trình duyệt** → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**; duyệt xong thiết bị thành **Đang hoạt động**.

**Sửa hồ sơ:** bấm **Sửa** trên dòng thiết bị (không có với thiết bị đã thanh lý). **Mã** và **Nhóm thiết bị** chỉ đổi được khi hồ sơ còn nháp ("Mã và nhóm chỉ đổi khi còn nháp (API-AST-04)."). Nếu gặp hộp thoại **Hồ sơ đã được người khác thay đổi**: dữ liệu đã bị người khác sửa – tải lại rồi sửa lại (có thể chọn **Lấy bản mới vào biểu mẫu** để so sánh).

**Khung chi tiết thiết bị** gồm phần thông tin (Nhóm thiết bị, Model, Số sê-ri, Tình trạng kỹ thuật, Vòng đời, Cập nhật lúc), các nút thao tác và các thẻ: **Bàn giao**, **Lịch sử dụng**, **Bảo trì, sửa chữa**, **Điều kiện sử dụng** (cần quyền `EQC.Equipment.Evaluate`), **Giấy kiểm định** (cần quyền `EQC.EquipmentCertificate.Read`). Hai thẻ cuối được hướng dẫn ở chương 08.

**Đổi tình trạng kỹ thuật:**

1. Mở **Chi tiết** → **Đổi tình trạng kỹ thuật**.
2. Chọn **Hoạt động tốt**, **Hỏng** hoặc **Đang bảo trì** → **Lưu**.
3. Lưu ý: "Khôi phục về Hoạt động tốt bị chặn khi còn yêu cầu báo hỏng chưa xong (CL07)." – hãy hoàn thành yêu cầu bảo trì trước.

**Trình thanh lý:**

1. Thu hồi mọi bàn giao đang hiệu lực và hủy/kết thúc các lịch sử dụng chưa xong.
2. Mở **Chi tiết** thiết bị **Đang hoạt động** → **Trình thanh lý** → xác nhận ("Trình thanh lý thiết bị này? Hồ sơ vẫn tra cứu được sau khi thanh lý.").
3. Quy trình duyệt chạy qua **Việc cần duyệt**; duyệt xong thiết bị thành **Đã thanh lý**.

**Trạng thái:**

| Loại | Nhãn | Ý nghĩa |
| --- | --- | --- |
| Vòng đời | Nháp | Hồ sơ mới, chưa phát hành; chưa bàn giao/đặt lịch được |
| Vòng đời | Đang hoạt động | Đã duyệt, được bàn giao, đặt lịch, bảo trì |
| Vòng đời | Đã thanh lý | Chỉ còn tra cứu, không nhận giao dịch mới |
| Kỹ thuật | Hoạt động tốt | Dùng được (vẫn cần đủ giấy kiểm định) |
| Kỹ thuật | Hỏng | Dừng sử dụng, không cấp phát |
| Kỹ thuật | Đang bảo trì | Đang sửa chữa/bảo trì, không cấp phát |

#### Thẻ Bàn giao

- **Quyền:** `AST.EquipmentAssignment.Manage` (Bàn giao thiết bị) để lập, hủy, thu hồi. Người nhận chỉ cần đăng nhập để **Xác nhận nhận**.
- Bảng: Đơn vị nhận, Người nhận, Bắt đầu, Kết thúc, Trạng thái, Thao tác.

**Lập biên bản bàn giao** (thiết bị phải **Đang hoạt động**):

1. Bấm **Lập biên bản bàn giao**.
2. Chọn **Đơn vị nhận** (bắt buộc) và **Người nhận** (nếu giao cho một người cụ thể).
3. Chọn **Bắt đầu – Kết thúc**. Để trống Kết thúc nếu giao lâu dài; ghi Kết thúc nếu cho mượn có hạn trả.
4. Bấm **Lưu**. Biên bản ở **Chờ nhận**.
5. Người nhận (nhân viên được giao, hoặc người phụ trách đơn vị khi giao cho đơn vị) mở thiết bị → **Xác nhận nhận**. Biên bản thành **Đang hoạt động**.

**Thu hồi:** bấm **Thu hồi** trên biên bản đang hiệu lực, chọn **Kết thúc** ("Để trống = thời điểm hiện tại.") → **Lưu**.
**Hủy:** biên bản **Chờ nhận** có nút **Hủy**.

| Nhãn | Ý nghĩa |
| --- | --- |
| Chờ nhận | Đã lập, chờ người nhận xác nhận |
| Đang hoạt động | Người nhận đang giữ thiết bị |
| Đã thu hồi | Thiết bị đã được thu hồi (trả lại) |
| Đã hủy | Biên bản bị hủy trước khi nhận |

#### Thẻ Lịch sử dụng

- **Quyền:** `AST.EquipmentBooking.Create` (Đặt lịch dùng thiết bị) để đặt, bắt đầu, kết thúc, hủy lịch của mình; `AST.EquipmentBooking.Manage` (Quản lý lịch dùng thiết bị) để xử lý lịch của người khác.
- Bảng: Bắt đầu, Kết thúc, Người đặt, Trạng thái, Thao tác.

**Đặt lịch:**

1. Bấm **Đặt lịch** (chỉ có khi thiết bị **Đang hoạt động**).
2. Chọn **Khoảng sử dụng [bắt đầu, kết thúc)** – tính cả giờ bắt đầu, không tính giờ kết thúc.
3. Bấm **Lưu**. Hệ thống đánh giá điều kiện; nếu **Đủ điều kiện** thì lịch được lưu ở **Đã đặt**.
4. Nếu bị chặn, khung đỏ **Thiết bị chưa đủ điều kiện sử dụng** hiện kết quả và từng lý do. Chỉ "Đủ điều kiện" mới được đặt/bắt đầu; "Không đủ" và "Chưa xác định" đều bị chặn.

**Bắt đầu / kết thúc dùng:**

1. Đến giờ, bấm **Bắt đầu** → xác nhận. Hệ thống **đánh giá lại** (giấy có thể đã hết hạn/bị thu hồi, máy có thể đã hỏng). Bị chặn thì lịch vẫn giữ **Đã đặt** để lưu vết.
2. Dùng xong bấm **Hoàn thành** → lịch thành **Hoàn tất**.
3. Không dùng nữa: bấm **Hủy** khi lịch còn **Đã đặt**.

| Nhãn | Ý nghĩa |
| --- | --- |
| Đã đặt | Đã giữ chỗ, chưa bắt đầu |
| Đang dùng | Đang sử dụng thiết bị |
| Hoàn tất | Đã kết thúc sử dụng |
| Đã hủy | Lịch bị hủy |

#### Thẻ Bảo trì, sửa chữa

- **Quyền:** `AST.MaintenanceRequest.Create` (Báo hỏng / yêu cầu bảo trì) để lập; `AST.MaintenanceRequest.Process` (Xử lý bảo trì) để bắt đầu, hoàn thành, hủy.
- Bảng: Loại yêu cầu, Hạn, Kết quả, Chi phí, Trạng thái, Tạo lúc, Thao tác.

**Báo hỏng hoặc lập bảo trì:**

1. Bấm **Báo hỏng / lập bảo trì**.
2. Chọn **Loại yêu cầu**: **Báo hỏng** (mặc định) hoặc **Bảo trì phòng ngừa**. Cảnh báo: "Báo hỏng: thiết bị chuyển "Hỏng" và dừng sử dụng ngay."
3. Nhập **Hạn** (bắt buộc với Bảo trì phòng ngừa) → **Lưu**.

**Xử lý (kỹ sư thiết bị):**

1. Bấm **Bắt đầu** khi bắt tay sửa → thiết bị chuyển **Đang bảo trì**.
2. Làm xong bấm **Hoàn thành**, nhập **Kết quả** (bắt buộc), **Chi phí**, và đánh dấu **Xác nhận thiết bị đã khôi phục** nếu máy dùng lại được → **Lưu**. Không đánh dấu thì thiết bị vẫn ở **Hỏng**.
3. Yêu cầu lập nhầm: bấm **Hủy** khi còn **Mở** (tình trạng thiết bị giữ nguyên).

| Nhãn | Ý nghĩa |
| --- | --- |
| Mở | Mới lập, chưa xử lý |
| Đang thực hiện | Đang sửa chữa/bảo trì |
| Hoàn tất | Đã xong, có kết quả |
| Đã hủy | Bị hủy |

### Phiếu bảo trì

![Phiếu bảo trì](images/ast-maintenance.jpg)

- **Đường dẫn:** Thiết bị → Phiếu bảo trì (hoặc bấm ô **Yêu cầu bảo trì đang mở** trên trang chủ – mở sẵn bộ lọc "Đang mở").
- **Quyền:** `AST.Equipment.Read` (Xem thiết bị); chỉ thấy phiếu của thiết bị trong phạm vi được xem.
- **Làm gì được:** xem mọi phiếu bảo trì phòng ngừa và báo hỏng: thiết bị, loại, hạn (nhãn **Quá hạn** khi đang mở mà đã qua hạn),
  trạng thái, kết quả, chi phí; tìm theo mã/tên thiết bị; lọc loại, trạng thái, **Chỉ quá hạn**. Nút **Thiết bị** mở chi tiết thiết bị –
  bắt đầu, hoàn thành, hủy phiếu làm ở tab **Bảo trì, sửa chữa** như trước.

### Báo cáo thiết bị

![Báo cáo thiết bị](images/ast-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Thiết bị.
- **Quyền:** `AST.Equipment.Report` (Xem báo cáo thiết bị).
- **Làm gì được:** biểu đồ thiết bị theo đơn vị và theo tình trạng, 8 thiết bị có chi phí bảo trì cao nhất (định kỳ so với sửa chữa),
  bảng bảo trì đến hạn; **Tải CSV**.

### Nhóm thiết bị

![Danh mục nhóm thiết bị](images/ast-types.jpg)

- **Đường dẫn:** Thiết bị → Nhóm thiết bị
- **Quyền:** `AST.EquipmentType.Read` (Xem loại thiết bị) để xem; `AST.EquipmentType.Manage` (Quản lý loại thiết bị) để thêm, sửa, ngừng/kích hoạt.
- **Làm gì được:** xem danh sách (Mã, Tên, Trạng thái), lọc theo trạng thái. Nhóm thiết bị là nơi đặt **yêu cầu kiểm định** chung cho cả nhóm (chương 08).
- **Các bước:**
  1. Bấm **Thêm mới**, nhập **Mã**, **Tên** → **Lưu**.
  2. Sửa: bấm **Sửa** trên dòng.
  3. Ngừng dùng: bấm **Ngừng sử dụng** → xác nhận. Nhóm không bị xóa; bấm **Kích hoạt** để dùng lại.
- **Trạng thái:** **Đang hoạt động** (gán được cho thiết bị mới), **Ngừng sử dụng** (không gán cho thiết bị mới).

## Quy tắc cần nhớ

- Mã thiết bị là duy nhất; trùng **model + số sê-ri** bị phát hiện trước khi ghi nhận. Mã và nhóm chỉ đổi khi hồ sơ còn nháp (FR-AST-001).
- Chỉ thiết bị **Đang hoạt động** và **Hoạt động tốt** mới được cấp phát và đủ điều kiện kỹ thuật để dùng (BR-EQC-02).
- Bàn giao phải được **người nhận xác nhận**; tra được ai đang giữ thiết bị tại một thời điểm (FR-AST-002).
- Một thiết bị không có hai bàn giao cùng hiệu lực chồng thời gian; biên bản mới không xóa lịch sử cũ (FR-AST-003).
- Bảo trì phòng ngừa cần ngày đến hạn; hoàn thành bảo trì/sửa chữa cần ghi kết quả, người xác nhận là người bấm hoàn thành (FR-AST-004).
- Báo hỏng làm thiết bị dừng (**Hỏng**) ngay, kể cả khi đang có lịch; thiết bị chỉ trở lại **Hoạt động tốt** khi hoàn thành yêu cầu và xác nhận khôi phục (FR-AST-005).
- Đặt lịch và bắt đầu dùng đều kiểm tra điều kiện; chỉ **Đủ điều kiện** mới được phép, **Không đủ điều kiện** và **Chưa xác định** đều chặn (FR-EQC-010, BR-EQC-06).
- Thanh lý phải qua duyệt; trước đó phải thu hồi bàn giao và kết thúc/hủy lịch. Thiết bị đã thanh lý vẫn tra cứu được (FR-AST-006).
- EMS chặn giao dịch trên hệ thống, **không** khóa máy vật lý (D08).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Nhóm thiết bị đã ngừng dùng, không gán cho thiết bị mới. | Chọn nhóm đã ngừng | Chọn nhóm khác hoặc nhờ quản trị kích hoạt lại |
| Đã có thiết bị cùng model và số sê-ri (FR-AST-001). | Trùng sê-ri | Kiểm tra hồ sơ đã có, không tạo trùng |
| Thiết bị đã phát hành: không đổi mã hoặc nhóm thiết bị (FR-AST-001). | Sửa mã/nhóm của thiết bị đã duyệt | Giữ nguyên mã/nhóm |
| Chỉ trình duyệt được hồ sơ thiết bị còn nháp. | Trình lại hồ sơ đã duyệt | Không cần trình lại |
| Thiết bị chưa phát hành (đang nháp) hoặc đã thanh lý. | Bàn giao/đặt lịch thiết bị chưa duyệt | Trình duyệt hồ sơ trước |
| Thiết bị đã thanh lý: chỉ tra cứu hồ sơ cũ, không nhận giao dịch mới (FR-AST-006). | Thao tác trên thiết bị đã thanh lý | Chọn thiết bị khác |
| Thiết bị đang hỏng hoặc đang bảo trì: không được cấp phát (thiết kế NAH M05). | Bàn giao máy đang hỏng | Sửa xong và xác nhận khôi phục trước |
| Thiết bị đã có bàn giao khác trong khoảng thời gian này (FR-AST-003). | Chồng thời gian bàn giao | Thu hồi biên bản cũ hoặc đổi thời gian |
| Chỉ người nhận (…) mới xác nhận bàn giao (FR-AST-002). | Người khác bấm Xác nhận nhận | Người nhận đúng tự xác nhận |
| Thời điểm thu hồi phải sau thời điểm bắt đầu và không ở tương lai. | Chọn sai giờ thu hồi | Để trống hoặc chọn giờ hợp lệ |
| Thiết bị còn yêu cầu báo hỏng hoặc bảo trì chưa hoàn thành… (FR-AST-005). | Đổi về Hoạt động tốt khi còn yêu cầu | Hoàn thành yêu cầu, đánh dấu xác nhận khôi phục |
| Bảo trì phòng ngừa cần ngày đến hạn (FR-AST-004). | Thiếu Hạn | Nhập Hạn |
| Hoàn thành bảo trì/sửa chữa cần ghi kết quả (FR-AST-004). | Thiếu Kết quả | Nhập Kết quả |
| Thiết bị đang được bàn giao hoặc có lịch sử dụng chưa kết thúc… (FR-AST-006). | Trình thanh lý khi còn bàn giao/lịch | Thu hồi, hủy lịch trước |
| Thiết bị đã có lịch sử dụng khác trùng khoảng thời gian. | Trùng lịch | Chọn khung giờ khác |
| Khoảng sử dụng đã kết thúc. | Đặt lịch trong quá khứ | Chọn thời gian tương lai |
| Lịch sử dụng đã hết khoảng thời gian đặt; hãy đặt lịch mới. | Bắt đầu lịch đã quá giờ | Đặt lịch mới |
| Chỉ người đặt lịch hoặc người có quyền quản lý lịch mới thao tác được. | Thao tác lịch của người khác | Nhờ người đặt hoặc người quản lý lịch |
| Thiết bị chưa đủ điều kiện sử dụng trong khoảng thời gian đề nghị (FR-EQC-010). | Thiếu/hết hạn giấy kiểm định, máy hỏng… | Đọc lý do trong khung đỏ, xử lý giấy tờ (chương 08) rồi thử lại |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
