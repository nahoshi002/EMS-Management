# 09. Kho (INV)

> **Dành cho:** thủ kho, khoa Dược/phòng Vật tư, kế toán kho, điều dưỡng hành chính khoa nhận cấp phát. **Menu:** Kho. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Kho theo dõi vật tư, hóa chất, thuốc… theo từng **kho**, từng **lô/sê-ri** và **hạn dùng**. Mọi biến động tồn đều đi qua **chứng từ kho** (nhập, xuất, hoàn trả, chuyển kho); chứng từ chỉ làm thay đổi tồn khi được **ghi sổ**. Bạn có thể **giữ chỗ** hàng cho một khoa hoặc dự án, **kiểm kê** định kỳ để điều chỉnh chênh lệch, và xem **cảnh báo** hết hạn, cận hạn, dưới tồn tối thiểu, tồn lâu. Hàng nhận từ đơn mua (chương 10) cũng tự sinh chứng từ nhập kho.

## Các màn hình

### Tồn kho

![Màn hình tồn kho](images/inv-stock.jpg)

- **Đường dẫn:** Kho → Tồn kho
- **Quyền:** `INV.Item.Read` (Xem vật tư) hoặc `INV.Warehouse.Read` (Xem kho) để mở màn hình; `INV.Item.Manage` (Quản lý vật tư) để đặt ngưỡng cảnh báo.
- **Làm gì được:** chọn **Kho** (bắt buộc, mặc định kho đầu tiên trong phạm vi của bạn) và lọc theo **Vật tư**. Có ba thẻ:
  - **Tồn kho**: mỗi vật tư hiện Kho, Vật tư, Đơn vị cơ sở, **Tồn vật lý**, **Không dùng được**, **Giữ chỗ**, **Khả dụng**. Mở rộng dòng để xem từng lô: Số lô, Hạn dùng, Chất lượng, Tồn vật lý, Giữ chỗ, **Thứ tự xuất** (gợi ý xuất lô hạn dùng sớm trước), và thẻ đỏ **Không dùng được** nếu lô hết hạn/cách ly.
  - **Cảnh báo (N)**: chọn **Ngày tham chiếu** để xem danh sách cảnh báo. Cột Loại hiện mã: `Expired` (đã hết hạn), `Near_Expiry` (cận hạn), `Below_Minimum` (dưới tồn tối thiểu), `Slow_Moving` (tồn lâu không xuất).
  - **Ngưỡng cảnh báo**: xem/đặt **Tồn tối thiểu**, **Cận hạn (ngày)**, **Tồn lâu (ngày)** theo vật tư và kho.
- **Đặt ngưỡng cảnh báo:**
  1. Thẻ **Ngưỡng cảnh báo** → bấm **Ngưỡng cảnh báo**.
  2. Chọn **Kho**, **Vật tư**, nhập các ngưỡng ("Để trống = không cảnh báo (FR-INV-007).") → **Lưu**.
- **Công thức:** Khả dụng = Tồn vật lý − Giữ chỗ − phần không được phép dùng (lô hết hạn, cách ly, loại bỏ).

### Chứng từ kho

![Danh sách chứng từ kho](images/inv-movements.jpg)

- **Đường dẫn:** Kho → Chứng từ kho
- **Quyền:** `INV.StockMovement.Read` (Xem nhập xuất tồn) để xem; `INV.StockMovement.Create` (Lập phiếu nhập xuất) để thêm, sửa, hủy nháp; `INV.StockMovement.Submit` (Ghi sổ phiếu nhập xuất) để ghi sổ; `INV.StockMovement.Reverse` (Đảo phiếu nhập xuất) để đảo; `INV.Report.Read` (Xem báo cáo kho) để tải báo cáo.
- **Làm gì được:**
  - Lọc theo **Loại chứng từ**, **Trạng thái**, **Kho**. Cột: Số chứng từ, Loại chứng từ, Kho, Kho đến, Ngày chứng từ, Trạng thái.
  - Nút **Nhập xuất tồn** và **Tiêu hao theo đơn vị** (góc phải trên) tải báo cáo CSV.

**Loại chứng từ:**

| Nhãn | Ý nghĩa | Lập tay? |
| --- | --- | --- |
| Nhập | Nhập hàng vào kho | Có |
| Xuất | Xuất cấp cho khoa/phòng | Có |
| Hoàn trả | Khoa trả lại hàng đã xuất | Có |
| Chuyển kho | Chuyển từ kho này sang **Kho đến** | Có |
| Điều chỉnh | Sinh tự động khi đợt kiểm kê được duyệt | Không |
| Đảo | Sinh tự động khi đảo một chứng từ đã ghi sổ | Không |

**Lập chứng từ:**

1. Bấm **Thêm mới**.
2. Chọn **Loại chứng từ**, nhập **Số chứng từ**, chọn **Kho** (và **Kho đến** nếu Chuyển kho), **Ngày chứng từ**.
3. Ở phần **Dòng**, mỗi dòng chọn **Vật tư**, nhập **Số lượng**, **Đơn vị** (để trống = đơn vị cơ sở; "Số lượng nhập theo đơn vị đã chọn; máy chủ quy đổi về đơn vị cơ sở theo hệ số đang hiệu lực."), số lô, **Hạn dùng**, **Đơn giá**. Bấm **Thêm dòng** để thêm.
   - Vật tư theo **Lô/Sê-ri** bắt buộc có số lô ở ô **Số lô (chọn hoặc nhập mới)**: ô gợi ý các lô đang có của vật tư kèm **Hạn dùng** – khi xuất/chuyển, chọn một lô trong danh sách; khi nhập/hoàn trả, chọn lô có sẵn hoặc gõ số lô mới.
   - Phiếu **Xuất**: nếu kho đang **giữ chỗ** vật tư này cho khoa/dự án, ô **Trừ giữ chỗ** hiện các giữ chỗ còn mở (đơn vị nhận · số còn giữ). Chọn một giữ chỗ để lượt xuất trừ vào đó; xuất hết phần còn giữ thì giữ chỗ chuyển **Đã tiêu thụ**. Giữ chỗ theo lô mà chưa chọn số lô thì hệ thống dùng lô của giữ chỗ.
   - Sửa chứng từ nháp: ô số lô hiện số lô đang lưu (chữ mờ); để trống thì giữ nguyên lô đó.
   - Vật tư theo **Sê-ri**: mỗi dòng đúng 1 đơn vị, số lô là số sê-ri.
4. Bấm **Lưu**. Chứng từ ở **Nháp**, chưa thay đổi tồn.

**Ghi sổ:**

1. Mở **Chi tiết** chứng từ **Nháp**. Màn hình nhắc: "Ghi sổ cập nhật tồn cùng giao dịch; vượt khả dụng hoặc xung đột → 409 (API-INV-05)."
2. Bấm **Ghi sổ** → **Xác nhận**. Tồn kho được cập nhật ngay (không qua quy trình duyệt). Bảng dòng trong chi tiết hiện **số lô** (và cột **Trừ giữ chỗ** với phiếu xuất).

**Đảo chứng từ đã ghi sổ:**

1. Mở chứng từ **Đã ghi sổ** → **Đảo chứng từ**.
2. Đọc cảnh báo "Chứng từ đã ghi sổ không sửa; đảo bằng chứng từ đối ứng (quy tắc 6).", nhập **Lý do** → **Lưu**.
3. Hệ thống tạo chứng từ **Đảo** đối ứng; chứng từ gốc thành **Đã đảo** và có liên kết tới chứng từ đảo.

**Hủy nháp:** mở chứng từ **Nháp** → **Hủy** → **Xác nhận**.

| Trạng thái | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn, chưa ảnh hưởng tồn |
| Đã ghi sổ | Đã cập nhật tồn; không sửa được |
| Đã đảo | Đã bị triệt tiêu bằng chứng từ Đảo |
| Đã hủy | Nháp bị hủy |

### Giữ chỗ

![Danh sách giữ chỗ](images/inv-reservations.jpg)

- **Đường dẫn:** Kho → Giữ chỗ
- **Quyền:** `INV.StockReservation.Read` (Xem giữ hàng) để xem; `INV.StockReservation.Manage` (Giữ / nhả hàng) để giữ và trả.
- **Làm gì được:** lọc theo **Kho**, **Trạng thái** (mặc định **Mở**). Cột: Kho, Vật tư, Số lượng, **Đã xuất**, **Còn giữ**, Chứng từ nguồn (đơn vị hoặc dự án), Trạng thái.
- **Giữ hàng cho khoa/dự án:**
  1. Bấm **Giữ chỗ**.
  2. Chọn **Kho**, **Vật tư**, nhập **Số lượng**, **Đơn vị**.
  3. Chọn **Cho đơn vị** (khoa nhận) hoặc chọn **Cho dự án** (gõ mã hoặc tên để tìm rồi chọn) → **Lưu**. Số khả dụng giảm tương ứng.
- **Trả phần chưa xuất:** trên dòng **Mở**, bấm **Trả phần chưa xuất** → **Xác nhận**.

| Trạng thái | Ý nghĩa |
| --- | --- |
| Mở | Đang giữ, còn phần chưa xuất |
| Đã xuất hết | Đã xuất đủ số giữ |
| Đã trả | Phần còn lại đã được nhả |

### Kiểm kê

![Danh sách đợt kiểm kê](images/inv-counts.jpg)

- **Đường dẫn:** Kho → Kiểm kê
- **Quyền:** `INV.StockCount.Manage` (Kiểm kê kho) để lập đợt, ghi số đếm, hủy; `INV.StockCount.Submit` (Trình kết quả kiểm kê) để trình duyệt; `INV.StockMovement.Read` để xem.
- **Các bước:**
  1. Bấm **Lập đợt kiểm kê**, chọn **Kho**, nhập **Số chứng từ**, **Ngày kiểm kê** → **Lưu**. Cảnh báo: "Lập đợt sẽ chụp tồn; kho cắt số liệu tới khi đợt kết thúc (WF09)." – từ lúc này kho không ghi sổ được chứng từ khác.
  2. Mở **Chi tiết** đợt → **Ghi số đếm**. Mỗi dòng (vật tư · lô, kèm số hệ thống) nhập **Số đếm** và **Lý do** nếu có chênh lệch → **Lưu**. Có thể ghi nhiều lần.
  3. Kiểm tra bảng: Vật tư, Số lô, **Số hệ thống**, **Số đếm**, **Chênh lệch** (đỏ = thiếu, xanh = thừa), Lý do.
  4. Bấm **Trình duyệt**, chọn **Biên bản kiểm kê** (văn bản đã lưu trong phân hệ Văn bản, nếu có) → **Trình duyệt**. Người duyệt xử lý ở **Việc cần duyệt**.
  5. Khi được duyệt, hệ thống tự ghi chứng từ **Điều chỉnh** theo chênh lệch; đợt thành **Đã ghi sổ**. Nếu bị từ chối/trả lại, đợt quay về **Đang đếm** để sửa.
- **Hủy đợt:** khi còn **Đang đếm**, bấm **Hủy** → **Xác nhận**.

| Trạng thái | Ý nghĩa |
| --- | --- |
| Đang đếm | Đợt đang mở, kho bị cắt số liệu |
| Đã trình | Đang chờ duyệt |
| Đã ghi sổ | Đã duyệt và ghi chứng từ điều chỉnh |
| Đã hủy | Đợt bị hủy, kho mở lại |

### Vật tư

![Danh mục vật tư](images/inv-items.jpg)

- **Đường dẫn:** Kho → Vật tư
- **Quyền:** `INV.Item.Read` (Xem vật tư) để xem; `INV.Item.Manage` (Quản lý vật tư) để thêm, sửa, ngừng, quy đổi đơn vị; `INV.StockLot.Quality` (Đổi chất lượng lô hàng) để đổi chất lượng lô.
- **Làm gì được:** danh sách Mã, Tên, Đơn vị cơ sở, Theo dõi (Số lượng / Lô / Sê-ri), Trạng thái; **Ngừng sử dụng**/**Kích hoạt**.
- **Thêm vật tư:** **Thêm mới** → nhập **Mã**, **Tên**, **Đơn vị cơ sở**, chọn **Theo dõi** → **Lưu**. "Vật tư đã có giao dịch: đơn vị cơ sở và cách theo dõi không đổi được."
- **Quy đổi đơn vị** (khung **Chi tiết** → thẻ **Quy đổi đơn vị**):
  1. **Thêm quy đổi** → nhập **Đơn vị** (vd. hộp), **Hệ số (ra đơn vị cơ sở)** (vd. 1 hộp = 10 viên), **Hiệu lực từ** → **Lưu**.
  2. Đổi hệ số: bấm **Kết thúc** ở dòng cũ, chọn **Ngày cuối hiệu lực**, rồi thêm dòng mới.
- **Đổi chất lượng lô** (thẻ **Lô / sê-ri**): bấm **Đổi chất lượng**, chọn **Dùng được**, **Cách ly** hoặc **Từ chối**, nhập **Lý do** → **Lưu**. Lô cách ly/từ chối không được cấp sử dụng thông thường.

### Kho

![Danh mục kho](images/inv-warehouses.jpg)

- **Đường dẫn:** Kho → Kho
- **Quyền:** `INV.Warehouse.Read` (Xem kho) để xem; `INV.Warehouse.Manage` (Quản lý kho) để thêm, sửa, ngừng.
- **Các bước:** **Thêm mới** → nhập **Mã**, **Tên**, chọn **Đơn vị quản lý** → **Lưu**. Ngừng kho bằng **Ngừng sử dụng** (chỉ khi kho hết tồn và hết giữ chỗ).
- **Trạng thái:** **Đang hoạt động**, **Ngừng sử dụng**.

## Quy tắc cần nhớ

- Đơn vị cơ sở và cách theo dõi của vật tư không đổi khi đã có giao dịch; quy đổi đơn vị có hệ số dương và có thời hạn hiệu lực (FR-INV-001).
- Mỗi kho thuộc một đơn vị quản lý; quyền thao tác theo phạm vi kho (FR-INV-002).
- Chứng từ nháp không đổi tồn; ghi sổ cập nhật tồn ngay, không qua quy trình duyệt (FR-INV-003, chốt 2026-11-12). Chỉ điều chỉnh kiểm kê mới qua duyệt (WF09).
- Vật tư theo lô/sê-ri phải ghi rõ lô; một số sê-ri chỉ tồn ở một nơi; lô hết hạn/cách ly/không đạt không được cấp sử dụng thông thường (FR-INV-004, BR-INV-01).
- Mặc định **chặn tồn âm**: không xuất vượt tồn khả dụng = tồn vật lý − giữ chỗ − phần không dùng được (BR-INV-01, FR-INV-005).
- Chứng từ đã ghi sổ không sửa; sai thì **đảo** bằng chứng từ đối ứng. Điều chỉnh kiểm kê sửa bằng đợt kiểm kê mới (FR-INV-006).
- Trong khi đợt kiểm kê mở, kho bị cắt số liệu, không ghi sổ chứng từ khác (WF09, chốt 2026-11-12). Mọi dòng phải có số đếm, dòng chênh lệch phải ghi nguyên nhân (FR-INV-006).
- Cảnh báo theo ngưỡng của từng vật tư × kho; để trống ngưỡng là không cảnh báo (FR-INV-007).
- Giữ chỗ cho đơn vị nhận dùng để tính **tiêu hao theo đơn vị**; giữ chỗ cho dự án chỉ khi dự án đang thực hiện (FR-INV-008, chốt 2026-11-12).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Vượt tồn khả dụng (tồn vật lý − giữ chỗ − phần không được phép dùng)… (BR-INV-01, FR-INV-005). | Xuất nhiều hơn số khả dụng | Xem thẻ Tồn kho, giảm số lượng hoặc chọn lô khác |
| Số dư vừa được giao dịch khác thay đổi… (UAT-X-017). | Hai người cùng xuất một lúc | Kiểm tra tồn khả dụng rồi thử lại |
| Kho đang có đợt kiểm kê mở (đã cắt số liệu)… (FR-INV-006, WF09). | Ghi sổ khi kho đang kiểm kê | Chờ đợt kiểm kê kết thúc hoặc hủy đợt |
| Vật tư theo lô/sê-ri: dòng phải chỉ rõ lô (FR-INV-004). | Thiếu số lô | Nhập số lô |
| Vật tư theo lượng không ghi lô. | Ghi lô cho vật tư theo số lượng | Xóa số lô |
| Lô đã có hạn dùng khác. | Hạn dùng khác với lô đã có | Sửa hạn dùng hoặc dùng số lô khác |
| Lô hết hạn hoặc đang cách ly/không đạt… (FR-INV-004, BR-INV-01). | Xuất lô không dùng được | Chọn lô khác |
| Vật tư theo sê-ri: mỗi dòng đúng 1 đơn vị một số sê-ri. | Số lượng khác 1 | Tách mỗi sê-ri một dòng |
| Số sê-ri đang có tồn: không nhận trùng. | Nhập trùng sê-ri | Kiểm tra lại số sê-ri |
| Không có quy đổi còn hiệu lực cho đơn vị '…' tại ngày chứng từ (FR-INV-001). | Đơn vị chưa khai quy đổi | Khai quy đổi ở màn hình Vật tư, hoặc để trống đơn vị |
| Chuyển kho cần kho đích khác kho nguồn; loại khác không có kho đích. | Sai kho đến | Chọn kho đến khác kho nguồn |
| Chứng từ cần ít nhất một dòng có số lượng. | Chứng từ trống | Thêm dòng |
| Chứng từ đã ghi sổ/hủy: không sửa trực tiếp; đảo bằng chứng từ đối ứng (FR-INV-006). | Sửa chứng từ đã ghi sổ | Dùng **Đảo chứng từ** |
| Chỉ đảo chứng từ nhận/xuất/hoàn trả/chuyển đã ghi sổ và chưa đảo… | Đảo chứng từ điều chỉnh hoặc đã đảo | Lập đợt kiểm kê mới |
| Vật tư đã ngừng sử dụng. / Kho đã ngừng sử dụng. | Dùng danh mục đã ngừng | Kích hoạt lại hoặc chọn khác |
| Kho còn tồn hoặc giữ chỗ: chuyển/xuất hết trước khi ngừng dùng. | Ngừng kho còn hàng | Chuyển/xuất hết, trả giữ chỗ |
| Vật tư đã có chứng từ/giữ chỗ/số dư: không đổi đơn vị cơ sở hoặc cách theo dõi… | Sửa vật tư đã dùng | Giữ nguyên, tạo vật tư mới nếu cần |
| Đơn vị đã có quy đổi còn hiệu lực trùng khoảng… | Thêm quy đổi chồng thời gian | Kết thúc dòng cũ trước |
| Giữ chỗ đã tiêu thụ hết hoặc đã trả. | Trả giữ chỗ đã đóng | Không cần thao tác |
| Dự án chưa được duyệt kế hoạch hoặc đã đóng… (FR-PRJ-001). | Giữ chỗ cho dự án chưa duyệt | Chờ dự án được duyệt |
| Kho đã có đợt kiểm kê đang mở. | Lập đợt thứ hai | Hoàn tất/hủy đợt đang mở |
| Mọi dòng phải có số đếm; dòng chênh lệch phải ghi nguyên nhân (FR-INV-006). | Thiếu số đếm/lý do | Bổ sung bằng **Ghi số đếm** |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
