# 10. Mua sắm (PUR)

> **Dành cho:** khoa/phòng có nhu cầu mua, phòng Vật tư – Thiết bị, tổ mua sắm, thủ kho nhận hàng, kế toán đối chiếu hóa đơn. **Menu:** Mua sắm. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Mua sắm quản lý toàn bộ quy trình mua hàng hóa, dịch vụ:

1. Khoa/phòng lập **nhu cầu mua** kèm dự toán và khoản mục ngân sách, trình duyệt.
2. Nhu cầu được duyệt thì tổ mua sắm **ghi báo giá** của các nhà cung cấp và **chọn báo giá**.
3. Từ báo giá đã chọn, lập **đơn mua**, trình duyệt (ngân sách được giữ khi trình).
4. Hàng về thì **lập phiếu nhận hàng** (hàng có mã vật tư tự nhập kho), dịch vụ thì **nghiệm thu dịch vụ**.
5. Nhà cung cấp gửi **hóa đơn**, hệ thống **đối chiếu 3 chiều** (đơn mua – nhận hàng – hóa đơn). Đạt thì tự lập **đề nghị chi** nháp ở phân hệ Tài chính (chương 06).

Danh mục **đối tác** (nhà cung cấp, khách hàng) dùng chung cho Mua sắm và Tài chính cũng nằm ở đây.

## Các màn hình

### Nhu cầu mua

![Danh sách nhu cầu mua](images/pur-requests.jpg)

- **Đường dẫn:** Mua sắm → Nhu cầu mua
- **Quyền:** `PUR.PurchaseRequest.Read` (Xem đề nghị mua) để xem; `PUR.PurchaseRequest.Create` (Lập đề nghị mua) để thêm, sửa, hủy, đóng; `PUR.PurchaseRequest.Submit` (Trình duyệt đề nghị mua) để trình duyệt; `PUR.SupplierQuotation.Manage` (Quản lý báo giá) để ghi và chọn báo giá; `PUR.PurchaseOrder.Manage` (Quản lý đơn mua) để lập đơn mua từ báo giá.
- **Làm gì được:** lọc theo **Trạng thái**, **Đơn vị**; cột Số, Đơn vị, Lý do / mục đích, Trạng thái, Tạo lúc. Khung **Chi tiết** hiện **Tổng dự toán**, các dòng và phần **Báo giá** (kèm dòng "Số báo giá tối thiểu theo chính sách: N").

**Lập nhu cầu mua:**

1. Bấm **Thêm mới**.
2. Nhập **Số**, chọn **Đơn vị**, (nếu mua cho dự án) chọn **Dự án** (gõ mã hoặc tên để tìm rồi chọn), nhập **Lý do / mục đích**.
3. Mỗi dòng nhập **Mô tả**, **Số lượng**, **Dự toán** và chọn **Khoản mục ngân sách** (bắt buộc). Bấm **Thêm dòng** để thêm.
4. Bấm **Lưu** → hồ sơ **Nháp**.
5. Mở **Chi tiết** → **Trình duyệt** → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**. Nếu bị trả bổ sung, nhu cầu quay về **Nháp** để sửa và trình lại.

**Ghi báo giá và chọn báo giá** (nhu cầu **Đã duyệt**):

1. Trong khung chi tiết bấm **Ghi báo giá**.
2. Chọn **Nhà cung cấp**, nhập **Số tiền**, **Tiền tệ**, **Hiệu lực đến**, đính kèm **Văn bản đính kèm** (bản báo giá) → **Lưu**. Lặp lại cho đủ số báo giá tối thiểu.
3. Trên báo giá muốn chọn bấm **Chọn báo giá**, nhập **Lý do** (căn cứ lựa chọn) → **Lưu**. Các báo giá còn lại chuyển **Không chọn**.
4. Trên báo giá **Được chọn** bấm **Thêm mới đơn mua** để lập đơn (xem mục Đơn mua).

**Hủy / Đóng:** **Hủy** khi nhu cầu còn **Nháp** hoặc **Đã duyệt** chưa có đơn mua; **Đóng** khi nhu cầu đã duyệt không cần mua thêm.

| Trạng thái nhu cầu | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn, chờ duyệt hoặc bị trả bổ sung |
| Đã duyệt | Được ghi báo giá và lập đơn mua |
| Từ chối | Không được duyệt, không phát sinh đơn mua |
| Đã hủy | Bị hủy |
| Đã đóng | Kết thúc |

| Trạng thái báo giá | Ý nghĩa |
| --- | --- |
| Đã nhận | Đã ghi báo giá, chờ chọn |
| Được chọn | Báo giá được chọn để lập đơn mua |
| Không chọn | Báo giá không được chọn |

### Đơn mua

![Danh sách đơn mua](images/pur-orders.jpg)

- **Đường dẫn:** Mua sắm → Đơn mua
- **Quyền:** `PUR.PurchaseOrder.Read` (Xem đơn mua) để xem; `PUR.PurchaseOrder.Manage` (Quản lý đơn mua) để sửa, lập phiên bản mới, hủy, đóng; `PUR.PurchaseOrder.Submit` (Trình duyệt đơn mua) để trình duyệt; `PUR.GoodsReceipt.Manage` (Nhận hàng / nghiệm thu) để nhận hàng, nghiệm thu, hủy phiếu; `PUR.SupplierInvoice.Manage` (Quản lý hóa đơn nhà cung cấp) để ghi, đối chiếu, hủy hóa đơn; `PUR.SupplierInvoice.Submit` (Trình ngoại lệ hóa đơn) để trình ngoại lệ; `PUR.PurchaseOrder.Report` (Xem báo cáo mua sắm) để tải CSV.
- **Làm gì được:** danh sách Số, Phiên bản, Nhà cung cấp, Tiền tệ, Trạng thái, Cập nhật lúc. Màn hình nhắc: "Lập đơn mua từ báo giá đã chọn trong màn hình Nhu cầu mua." Khung chi tiết hiện **Tổng đơn**, **Đã nhận/nghiệm thu**, **Đã lập hóa đơn** và bốn thẻ: **Dòng**, **Nhận hàng**, **Nghiệm thu dịch vụ**, **Hóa đơn**.

**Lập và trình đơn mua:**

1. Từ nhu cầu mua, trên báo giá **Được chọn** bấm **Thêm mới đơn mua**.
2. Nhập **Số**, kiểm tra **Tiền tệ** (theo báo giá), chọn **Văn bản hợp đồng** nếu có.
3. Mỗi dòng nhập **Mô tả**, chọn **Vật tư (tùy chọn)** (dòng có vật tư sẽ được nhập kho khi nhận), **Số lượng**, **Đơn giá**, khoản mục ngân sách → **Lưu**.
4. Mở đơn → **Trình duyệt**. Lưu ý: "Trình đơn sẽ giữ ngân sách; vượt khả dụng → 409 (API-PUR-05)." Người duyệt xử lý ở **Việc cần duyệt**.

**Điều chỉnh đơn đã duyệt:** bấm **Lập phiên bản mới** → hệ thống tạo bản nháp cùng số (v2…) → sửa → trình duyệt lại. Khi bản mới được duyệt, bản cũ thành **Đã thay thế**.

**Nhận hàng** (đơn **Đã duyệt** hoặc **Nhận một phần**, thẻ **Nhận hàng**):

1. Bấm **Lập phiếu nhận hàng**.
2. Chọn **Nhận lúc** và **Kho nhập (dòng có vật tư)** (bắt buộc nếu có dòng gắn vật tư).
3. Với từng dòng còn lại, nhập số **Đạt**, **Không đạt**, **Số lô**, **Hạn dùng** → **Lưu**.
4. Phần hàng đạt có vật tư được tự ghi sổ phiếu nhập kho (cột **Chứng từ kho**). Đơn chuyển **Nhận một phần** hoặc **Đã nhận**.
5. Nhận nhầm: bấm **Hủy** trên phiếu **Đã ghi sổ** (chỉ khi phần đó chưa lập hóa đơn).

**Nghiệm thu dịch vụ** (thẻ **Nghiệm thu dịch vụ**): bấm **Nghiệm thu dịch vụ**, chọn dòng (**Mô tả**), nhập **Giá trị nghiệm thu**, chọn **Văn bản đính kèm** (biên bản nghiệm thu, bắt buộc) → **Lưu**.

**Hóa đơn và đối chiếu 3 chiều** (thẻ **Hóa đơn**):

1. Bấm **Ghi hóa đơn**, nhập **Số**, **Ngày hóa đơn**, **Số tiền**, **Tiền tệ** → **Lưu**. Hóa đơn ở **Đã nhận**.
2. Bấm **Đối chiếu 3 chiều** → **Xác nhận**. "Đạt → tạo đề nghị chi nháp ở FIN; ngoài dung sai → Bị giữ, cần trình ngoại lệ (FR-PUR-006)."
3. Mở rộng dòng hóa đơn để xem **Đã nhận/nghiệm thu**, **Đã lập trước đó**, **Dung sai** và bảng **Đề nghị chi** sinh ra (Đã thanh toán, Trạng thái).
4. Hóa đơn **Bị giữ**: bấm **Trình ngoại lệ**, nhập **Lý do** → **Trình duyệt**. Duyệt xong hóa đơn thành **Khớp đối chiếu**; bấm **Đối chiếu 3 chiều** lại để chuyển sang Tài chính.

**Hủy / Đóng đơn:** **Hủy** khi đơn **Nháp** hoặc **Đã duyệt** chưa có phiếu nhận, nghiệm thu, hóa đơn. **Đóng** khi không nhận thêm (đơn Đã duyệt/Nhận một phần/Đã nhận).

| Trạng thái đơn | Ý nghĩa |
| --- | --- |
| Nháp | Đang soạn hoặc chờ duyệt |
| Đã duyệt | Có hiệu lực, chờ nhận hàng |
| Nhận một phần | Đã nhận một phần, đơn vẫn mở |
| Đã nhận | Đã nhận/nghiệm thu đủ |
| Đã đóng | Kết thúc |
| Đã hủy | Bị hủy |
| Đã thay thế | Bị phiên bản mới thay thế |

| Trạng thái hóa đơn | Ý nghĩa |
| --- | --- |
| Đã nhận | Mới ghi, chưa đối chiếu |
| Khớp đối chiếu | Đạt (hoặc ngoại lệ đã duyệt), chờ chuyển Tài chính |
| Bị giữ | Lệch ngoài dung sai, cần trình ngoại lệ |
| Đã chuyển tài chính | Đã lập đề nghị chi ở Tài chính |
| Đã hủy | Bị hủy |

Phiếu nhận hàng: **Đã ghi sổ** / **Đã hủy**. Nghiệm thu dịch vụ: **Chấp nhận** / **Đã hủy**.

### Đối tác

![Danh mục đối tác](images/pur-partners.jpg)

- **Đường dẫn:** Mua sắm → Đối tác
- **Quyền:** `PUR.Partner.Read` (Xem đối tác) / `PUR.Partner.Manage` (Quản lý đối tác) cho thẻ **Đối tác**; `PUR.Supplier.Read` (Xem nhà cung cấp) / `PUR.Supplier.Manage` (Quản lý nhà cung cấp) cho thẻ **Nhà cung cấp**.
- **Thẻ Đối tác:** cột Mã, Tên, Loại đối tác, Mã số thuế, Email, Trạng thái.
  1. **Thêm mới** → nhập **Mã**, **Tên**, **Loại đối tác** (theo danh mục cấu hình; sai sẽ bị máy chủ từ chối), **Mã số thuế**, **Email** → **Lưu**.
  2. Ngừng giao dịch bằng **Ngừng sử dụng** (không xóa); **Kích hoạt** để dùng lại.
  3. Biến đối tác thành nhà cung cấp: bấm **Gán vai trò nhà cung cấp** → xác nhận.
- **Thẻ Nhà cung cấp:** cột Mã, Tên, Đánh giá, Trạng thái.
  1. **Đánh giá nhà cung cấp** → nhập **Đánh giá**, **Kỳ đánh giá** (vd. 2026), chọn **Văn bản bằng chứng** (bắt buộc) → **Lưu**.
  2. **Ngừng sử dụng**/**Kích hoạt** để ngừng hoặc cho giao dịch lại.
- **Trạng thái:** **Đang hoạt động**, **Ngừng sử dụng**.

## Quy tắc cần nhớ

- Nhu cầu mua lập theo đơn vị hoặc dự án đang thực hiện, mỗi dòng gắn khoản mục ngân sách (FR-PUR-001).
- Nhu cầu phải được duyệt qua quy trình; từ chối, trả bổ sung hoặc nháp không phát sinh báo giá/đơn mua (FR-PUR-002).
- Phải đủ số báo giá còn hiệu lực theo chính sách cấu hình (theo bậc tổng dự toán); chọn một báo giá kèm căn cứ. Đơn mua phải dùng nhà cung cấp và tiền tệ của báo giá đã chọn (FR-PUR-003, chốt 2026-11-11).
- Ngân sách được giữ khi trình đơn mua; vượt khả dụng bị chặn (FR-FIN-002, chốt 2026-11-11).
- Đơn đã duyệt không sửa trực tiếp; thay đổi bằng phiên bản mới cùng số và duyệt lại. Phiên bản mới không được bỏ dòng hoặc giảm dưới phần đã nhận/nghiệm thu (FR-PUR-004).
- Nhận một phần không đóng đơn; không nhận vượt số còn lại của dòng. Hàng đạt có vật tư tự nhập kho, cần chọn kho nhận (FR-PUR-005, chốt 2026-11-12). Dịch vụ nghiệm thu theo kết quả kèm tài liệu.
- Hóa đơn phải cùng nhà cung cấp, tiền tệ với đơn mua; đối chiếu 3 chiều trong dung sai mới chuyển Tài chính, ngoài dung sai bị giữ và phải trình ngoại lệ (FR-PUR-006, BR-PUR-01). Một nhà cung cấp không có hai hóa đơn cùng số (FR-FIN-006).
- Nếu Tài chính từ chối đề nghị chi lập từ hóa đơn, hóa đơn quay về **Khớp đối chiếu** để hủy hoặc đối chiếu lại (chốt 2026-11-12).
- Không hủy phiếu nhận/nghiệm thu đã được lập hóa đơn (BR-PUR-01).
- Nhiều tiền tệ được giữ riêng, không quy đổi (BR-FIN-02, chốt 2026-11-11). Đối tác ngừng giao dịch thay cho xóa.

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Nhu cầu đã trình/xử lý: không sửa. | Sửa nhu cầu không còn nháp | Chờ kết quả duyệt; nếu bị trả bổ sung thì sửa |
| Nhu cầu chưa được duyệt: … không phát sinh báo giá/đơn mua (FR-PUR-002, UAT-066). | Ghi báo giá cho nhu cầu chưa duyệt | Trình và chờ duyệt |
| Chỉ hủy nhu cầu nháp hoặc đã duyệt chưa có đơn mua. | Nhu cầu đã có đơn mua | Hủy đơn mua trước hoặc **Đóng** nhu cầu |
| Nhu cầu cần ít nhất một dòng có số lượng. / Đơn mua cần ít nhất một dòng có số lượng. | Không có dòng | Thêm dòng |
| Dự án chưa được duyệt kế hoạch hoặc đã đóng… (FR-PRJ-001). | Dự án không hợp lệ | Kiểm tra dự án |
| Báo giá đã hết hiệu lực. | Chọn báo giá quá hạn | Xin báo giá mới |
| Chính sách yêu cầu tối thiểu N báo giá còn hiệu lực, hiện có M (FR-PUR-003). | Chưa đủ báo giá | Ghi thêm báo giá |
| Đơn mua theo nhu cầu phải dùng nhà cung cấp và tiền tệ của báo giá đã chọn (FR-PUR-003). | Đổi tiền tệ/nhà cung cấp | Giữ đúng báo giá đã chọn |
| Đơn mua đã duyệt không sửa trực tiếp: lập phiên bản mới và duyệt lại (FR-PUR-004). | Sửa đơn đã duyệt | Dùng **Lập phiên bản mới** |
| Đã có phiên bản điều chỉnh nháp của đơn mua này. | Đã có bản nháp | Mở bản nháp đó |
| Phiên bản mới không được bỏ dòng hoặc giảm dưới khối lượng/giá trị đã nhận, nghiệm thu. | Giảm quá phần đã nhận | Giữ tối thiểu bằng phần đã nhận |
| Chỉ hủy đơn mua nháp hoặc đã duyệt chưa có phiếu nhận, nghiệm thu, hóa đơn. | Đơn đã có giao dịch | Dùng **Đóng** |
| Vượt ngân sách khả dụng… | Ngân sách không đủ khi trình | Điều chỉnh ngân sách hoặc giảm giá trị |
| Vượt số lượng/giá trị còn lại của dòng đơn mua (FR-PUR-005). | Nhận/nghiệm thu quá số đặt | Nhập đúng phần còn lại |
| Dòng nhận có vật tư nhập kho: cần chọn kho nhận (FR-PUR-005, chốt 2026-11-12). | Thiếu kho nhập | Chọn **Kho nhập** |
| Phần đã nhận/nghiệm thu đã được lập hóa đơn… | Hủy phiếu đã có hóa đơn | Hủy hóa đơn trước (nếu được) |
| Nhà cung cấp đã có hóa đơn cùng số (FR-FIN-006…). | Ghi trùng hóa đơn | Kiểm tra hóa đơn đã ghi |
| Hóa đơn phải cùng nhà cung cấp và tiền tệ với đơn mua đang hiệu lực (BR-PUR-01). | Sai tiền tệ | Sửa tiền tệ |
| Chỉ trình ngoại lệ cho hóa đơn đang bị giữ. | Trình ngoại lệ sai trạng thái | Đối chiếu trước |
| Hóa đơn đã chuyển tài chính hoặc đã hủy. | Thao tác trên hóa đơn đã xử lý | Không cần thao tác |
| Đối tác đã ngừng giao dịch. / Nhà cung cấp không ở trạng thái giao dịch. | Dùng đối tác đã ngừng | Kích hoạt lại hoặc chọn khác |
| Đối tác đã có vai trò nhà cung cấp. | Gán vai trò lần hai | Không cần thao tác |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
