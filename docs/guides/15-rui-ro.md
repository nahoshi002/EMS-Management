# 15. Rủi ro (RSK)

> **Dành cho:** phòng Quản lý chất lượng, tổ an toàn người bệnh, trưởng khoa/phòng (chủ sở hữu rủi ro), người được giao hành động khắc phục, lãnh đạo xem báo cáo. **Menu:** Rủi ro. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Rủi ro giúp bệnh viện quản lý rủi ro và sự cố theo vòng khép kín:

- **Sổ rủi ro**: ghi nhận rủi ro có thể xảy ra (bối cảnh, nguyên nhân, hậu quả), **đánh giá** theo bộ tiêu chí hiện hành (khả năng × ảnh hưởng), trình **quyết định** chấp nhận hoặc xử lý, rồi theo dõi định kỳ.
- **Sự cố**: ghi nhận việc **đã xảy ra** (sự cố y khoa, hỏng thiết bị…), điều tra, phân tích nguyên nhân gốc và cho người khác xác nhận.
- **Hành động khắc phục**: giao việc khắc phục/phòng ngừa cho người chủ trì, theo dõi hạn, báo hoàn thành kèm bằng chứng và **kiểm tra hiệu quả**.
- **Báo cáo rủi ro**: tổng hợp theo kỳ.

## Các màn hình

### Sổ rủi ro

![Sổ rủi ro](images/rsk-risks.jpg)

- **Đường dẫn:** Rủi ro → Sổ rủi ro
- **Quyền:** `RSK.Risk.Read` (Xem rủi ro) để xem; `RSK.Risk.Manage` (Quản lý rủi ro) để ghi nhận, sửa, đánh giá, theo dõi, liên kết, đóng; `RSK.Risk.Submit` (Trình quyết định xử lý rủi ro) để trình quyết định.
- **Làm gì được:** lọc theo **Trạng thái** và đánh dấu **Đến hạn xem lại**; cột Mã, Tên, Chủ sở hữu, Trạng thái. Khung **Chi tiết** hiện Trạng thái, Chủ sở hữu, **Ngày xem lại**, **Mức** và **Điểm** (thẻ đỏ **Vượt ngưỡng chấp nhận** nếu vượt), Bối cảnh, Nguyên nhân, Hậu quả; các thẻ **Lịch sử đánh giá**, **Quyết định**, **Hành động khắc phục**, **Liên kết**.

**Ghi nhận rủi ro:**

1. Bấm **Thêm mới**.
2. Nhập **Mã**, **Tên**, chọn **Chủ sở hữu**, nhập **Bối cảnh**, **Nguyên nhân**, **Hậu quả** (đều bắt buộc) → **Lưu**. Rủi ro ở **Đã nhận diện**.

**Đánh giá:**

1. Mở **Chi tiết** → **Đánh giá**.
2. Nhập **Khả năng** và **Ảnh hưởng** (từ 1 đến mức tối đa của thang tiêu chí) → **Lưu**. Hệ thống tính **Điểm**, **Mức** và báo nếu vượt ngưỡng. Rủi ro thành **Đã đánh giá**.

**Trình quyết định:**

1. Nếu chọn xử lý, trước hết lập ít nhất một **hành động khắc phục nháp** gắn rủi ro (màn hình Hành động khắc phục, ô **Sổ rủi ro**).
2. Bấm **Trình quyết định**, chọn **Chấp nhận (có ngày xem lại)** hoặc **Xử lý (kèm hành động nháp)**, nhập **Ngày xem lại** (bắt buộc khi chấp nhận) và **Ghi chú** → **Trình duyệt**.
3. Người duyệt xử lý ở **Việc cần duyệt**. Duyệt Chấp nhận → **Đang theo dõi**; duyệt Xử lý → **Đang xử lý** và các hành động nháp được duyệt cùng.

**Theo dõi sau xử lý:** khi mọi hành động đã kết thúc và có ít nhất một hành động đạt hiệu quả, đánh giá lại rủi ro còn lại, rồi bấm **Đánh giá còn lại / lịch theo dõi**, nhập **Ngày xem lại**, **Ghi chú** → **Lưu**. Rủi ro thành **Đang theo dõi**.

**Liên kết:** **Thêm liên kết** → chọn loại (Thiết bị, Dự án, Đơn vị, Quy trình) rồi gõ mã hoặc tên để tìm rồi chọn hồ sơ → **Lưu**. **Liên kết sự cố** → tìm và chọn sự cố (theo ngày, mô tả). Gỡ bằng nút **Loại**.

**Đóng rủi ro:** bấm **Đóng**, nhập **Lý do** → **Lưu**. Nút chỉ hiện khi rủi ro ở Đã nhận diện, Đã đánh giá hoặc Đang theo dõi (không hiện khi đang chờ quyết định hoặc đang xử lý).

| Trạng thái | Ý nghĩa |
| --- | --- |
| Đã nhận diện | Mới ghi nhận, chưa đánh giá |
| Đã đánh giá | Đã đánh giá, chờ trình quyết định |
| Chờ quyết định | Đang trong quy trình duyệt; không sửa, không đánh giá |
| Đang xử lý | Đang thực hiện các hành động khắc phục |
| Đang theo dõi | Được chấp nhận hoặc đã xử lý xong, theo dõi theo ngày xem lại |
| Đã đóng | Kết thúc |

### Sự cố

![Danh sách sự cố](images/rsk-incidents.jpg)

- **Đường dẫn:** Rủi ro → Sự cố
- **Quyền:** `RSK.Incident.Read` (Xem sự cố) để xem; `RSK.Incident.Report` (Báo cáo sự cố) để ghi nhận sự cố mới (nút **Thêm mới**); `RSK.Incident.Manage` (Điều tra sự cố) để sửa, điều tra, trình phân tích, đóng, hủy; `RSK.Incident.Confirm` (Xác nhận phân tích sự cố) để xác nhận hoặc trả lại phân tích; `RSK.Incident.ReadRestricted` (Xem sự cố hạn chế) để xem sự cố mức hạn chế; `RSK.CorrectiveAction.Manage` để lập hành động khắc phục từ sự cố.
- **Làm gì được:** lọc theo **Trạng thái**; cột Xảy ra lúc, Sự việc, Thiết bị, Trạng thái.

**Ghi nhận sự cố:**

1. Bấm **Thêm mới**.
2. Chọn **Thiết bị** (nếu liên quan), chọn **Từ hồ sơ khiếu nại** (tìm theo số hồ sơ) nếu sự cố phát sinh từ khiếu nại đang xử lý.
3. Chọn **Xảy ra lúc** (không được ở tương lai), nhập **Sự việc**, **Ảnh hưởng**, **Phản ứng ban đầu** → **Lưu**. Sự cố ở **Mới ghi nhận**.

**Điều tra và phân tích:**

1. Mở **Chi tiết** → **Bắt đầu điều tra** → **Xác nhận**. Sự cố thành **Đang điều tra**.
2. Liên kết ít nhất một văn bản bằng chứng với sự cố trong phân hệ Văn bản ("Cần văn bản bằng chứng DOC liên kết với sự cố (FR-RSK-005).").
3. Bấm **Trình phân tích**, nhập **Nguyên nhân gốc** và **Kết luận** → **Lưu**. Sự cố thành **Chờ xác nhận**.
4. Người xác nhận (khác người phân tích) bấm **Xác nhận phân tích** → sự cố thành **Đã giải quyết**; hoặc **Trả lại phân tích** kèm **Lý do** → quay về **Đang điều tra**.
5. Bấm **Đóng** khi đã giải quyết xong.

**Hủy:** sự cố **Mới ghi nhận** ghi nhầm có nút **Hủy** (nhập lý do).
**Lập hành động khắc phục từ sự cố:** bấm **Thêm mới hành động khắc phục** trong khung chi tiết (ô sự cố được điền sẵn).

| Trạng thái | Ý nghĩa |
| --- | --- |
| Mới ghi nhận | Vừa báo, còn sửa được |
| Đang điều tra | Đang tìm nguyên nhân |
| Chờ xác nhận | Đã trình phân tích, chờ người khác xác nhận |
| Đã giải quyết | Phân tích đã được xác nhận |
| Đã đóng | Kết thúc |
| Đã hủy | Ghi nhầm, đã hủy |

### Hành động khắc phục

![Danh sách hành động khắc phục](images/rsk-actions.jpg)

- **Đường dẫn:** Rủi ro → Hành động khắc phục
- **Quyền:** `RSK.CorrectiveAction.Read` (Xem hành động khắc phục) để xem và thực hiện hành động được giao; `RSK.CorrectiveAction.Manage` (Quản lý hành động khắc phục) để tạo, sửa, đổi hạn, hủy; `RSK.CorrectiveAction.Submit` (Trình duyệt hành động khắc phục) để trình duyệt hành động gắn sự cố; `RSK.CorrectiveAction.Verify` (Đánh giá hiệu quả khắc phục) để kiểm tra hiệu quả.
- **Làm gì được:** lọc theo **Trạng thái**, đánh dấu **Của tôi**, **Quá hạn**; cột Tên hành động, Chủ sở hữu, Hạn (đỏ nếu quá hạn), Trạng thái.

**Lập hành động:**

![Lập hành động khắc phục – chọn rủi ro, sự cố, công việc dự án bằng ô tìm theo mã/tên](images/rsk-action-form.jpg)

1. Bấm **Thêm mới**.
2. Chọn **Sổ rủi ro** hoặc **Sự cố** (phải có một trong hai), **Tên hành động**, **Mô tả**, chọn **Chủ sở hữu** (người chủ trì), **Hạn**, nhập **Chi phí dự kiến**, **Tiền tệ**, và **Giao thành công việc dự án** (chọn dự án rồi chọn công việc) nếu có → **Lưu**. Hành động ở **Nháp**.
3. Hành động gắn **sự cố**: bấm **Trình duyệt** (người duyệt xử lý ở **Việc cần duyệt**). Hành động gắn **rủi ro** được duyệt cùng quyết định xử lý của rủi ro (xem Sổ rủi ro).

**Thực hiện (người chủ trì):**

1. Khi hành động **Mở**, bấm **Bắt đầu** → **Đang thực hiện**.
2. Liên kết văn bản bằng chứng trong phân hệ Văn bản ("Đính kèm bằng chứng ở văn bản DOC liên kết hồ sơ nguồn (FR-RSK-006).").
3. Bấm **Báo hoàn thành**, nhập **Ghi chú**, **Chi phí thực tế**, **Tiền tệ** → **Lưu**. Hành động thành **Hoàn tất**.

**Kiểm tra hiệu quả** (người khác chủ trì): bấm **Kiểm tra hiệu quả**, đánh dấu **Đạt hiệu quả** nếu đạt, nhập **Kết quả**; nếu chưa đạt nhập **Hạn mới (nếu chưa đạt)** → **Lưu**. Đạt → **Đã đóng**; chưa đạt → quay lại **Đang thực hiện** với hạn mới.

**Đổi hạn / Hủy:** **Đổi hạn** (nhập Hạn và Lý do) khi hành động Mở/Đang thực hiện; **Hủy** kèm lý do.

| Trạng thái | Ý nghĩa |
| --- | --- |
| Nháp | Đang lập kế hoạch, sửa được |
| Chờ duyệt | Đang trong quy trình duyệt |
| Mở | Đã duyệt, chờ chủ trì bắt đầu |
| Đang thực hiện | Chủ trì đang làm |
| Hoàn tất | Đã báo hoàn thành, chờ kiểm tra hiệu quả |
| Đã đóng | Kiểm tra đạt hiệu quả |
| Đã hủy | Bị hủy |

### Báo cáo rủi ro

![Báo cáo rủi ro](images/rsk-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Rủi ro
- **Quyền:** `RSK.Report.Read` (Xem báo cáo rủi ro).
- **Làm gì được:** chọn khoảng thời gian; xem Sự cố trong kỳ, Hành động đang mở, Hành động quá hạn, Chờ xác minh, Đã đóng, Chi phí (ước tính / thực tế); các bảng Rủi ro theo trạng thái, Rủi ro theo mức, Sự cố theo trạng thái; danh sách **Vượt ngưỡng chưa có quyết định** và **Đến hạn rà soát** (bấm mã để mở rủi ro). Dòng **Cơ sở tính** ghi cách tính số liệu.

## Quy tắc cần nhớ

- Rủi ro phải ghi đủ bối cảnh, nguyên nhân, hậu quả; có thể liên kết thiết bị, dự án, đơn vị, quy trình (FR-RSK-001).
- Đánh giá theo bộ tiêu chí hiện hành; mức tại lúc đánh giá được lưu lại, lịch sử đánh giá chỉ thêm (FR-RSK-002).
- Rủi ro chờ quyết định hoặc đã đóng không sửa, không đánh giá. Chấp nhận rủi ro phải có ngày xem lại; quyết định xử lý phải kèm ít nhất một hành động nháp (FR-RSK-003, AC15).
- Chuyển theo dõi sau xử lý chỉ khi mọi hành động đã kết thúc, có hành động đạt hiệu quả và đã đánh giá rủi ro còn lại (AC15).
- Sự cố là việc **đã xảy ra**: thời điểm xảy ra không ở tương lai; ghi đủ sự việc, ảnh hưởng, phản ứng ban đầu (FR-RSK-004, BR-RSK-01).
- Phân tích nguyên nhân gốc phải có văn bản bằng chứng; người xác nhận phải khác người phân tích (FR-RSK-005).
- Hành động phải gắn rủi ro hoặc sự cố; chỉ chủ trì bắt đầu/báo hoàn thành, và phải có bằng chứng trước khi hoàn thành (FR-RSK-006, BR-RSK-01).
- Không đóng trực tiếp hành động: phải kiểm tra hiệu quả, người kiểm tra khác chủ trì; chưa đạt thì làm lại với hạn mới (FR-RSK-006, BR-RSK-01, chốt 2026-11-12).
- Hoàn thành công việc dự án liên kết không tự đóng hành động (AC15). Chi phí thực tế cùng tiền tệ với chi phí dự kiến, không quy đổi (BR-FIN-02).
- Chỉ lập sự cố từ hồ sơ khiếu nại đang xử lý (SQ10).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Ghi đủ bối cảnh, nguyên nhân và hậu quả của rủi ro (FR-RSK-001). | Thiếu nội dung | Nhập đủ ba ô |
| Rủi ro đã đóng hoặc đang chờ duyệt quyết định: không sửa, không đánh giá. | Sửa khi đang chờ duyệt | Chờ kết quả duyệt |
| Rủi ro chưa được đánh giá theo tiêu chí (AC15). | Trình quyết định khi chưa đánh giá | Bấm **Đánh giá** trước |
| Chưa cấu hình bộ tiêu chí đánh giá hiện hành (Risk:Criteria – FR-RSK-002). | Hệ thống chưa có thang tiêu chí | Báo quản trị hệ thống |
| Điểm phải từ 1 đến N theo thang của phiên bản tiêu chí. | Nhập điểm vượt thang | Nhập trong khoảng cho phép |
| Chấp nhận rủi ro và kết luận theo dõi phải có ngày xem lại kế tiếp (AC15). | Thiếu Ngày xem lại | Nhập Ngày xem lại |
| Ngày xem lại phải từ hôm nay trở đi. / Hạn phải từ hôm nay trở đi. | Chọn ngày quá khứ | Chọn ngày từ hôm nay |
| Quyết định xử lý phải kèm ít nhất một hành động khắc phục nháp của rủi ro (FR-RSK-003). | Chưa có hành động nháp | Lập hành động gắn rủi ro trước |
| Rủi ro còn hành động khắc phục chưa kết thúc… | Theo dõi/đóng khi còn hành động | Hoàn tất hoặc hủy các hành động |
| Chưa có hành động nào được kiểm tra đạt hiệu quả (AC15). | Chưa kiểm tra hiệu quả | Kiểm tra hiệu quả hành động |
| Đánh giá rủi ro còn lại sau khi hành động cuối cùng kết thúc trước khi chuyển theo dõi (AC15). | Chưa đánh giá lại | Bấm **Đánh giá** rồi mới theo dõi |
| Thời điểm xảy ra không được ở tương lai (…BR-RSK-01). | Chọn giờ tương lai | Chọn đúng thời điểm đã xảy ra |
| Sự cố đã trình phân tích hoặc đã kết thúc: không sửa nội dung. | Sửa sự cố đã trình | Nhờ người xác nhận **Trả lại phân tích** |
| Cần ít nhất một văn bản bằng chứng (DOC) liên kết trước khi trình/hoàn thành… | Chưa có bằng chứng | Liên kết văn bản trong phân hệ Văn bản |
| Người ghi phân tích không tự xác nhận phân tích của mình (FR-RSK-005). | Tự xác nhận | Người khác xác nhận |
| Chủ trì hành động không tự kiểm tra hiệu quả (chốt 2026-11-12). | Tự kiểm tra | Người khác kiểm tra |
| Chỉ lập sự cố từ hồ sơ khiếu nại đang xử lý (SQ10). | Hồ sơ khiếu nại không đang xử lý | Chọn hồ sơ khiếu nại đang xử lý |
| Hành động phải gắn với rủi ro hoặc sự cố (FR-RSK-003/006). | Chưa chọn rủi ro hoặc sự cố | Chọn rủi ro hoặc sự cố |
| Hành động đã trình duyệt: không sửa kế hoạch. | Sửa sau khi trình | Dùng **Đổi hạn** hoặc hủy và lập lại |
| Hành động gắn rủi ro được duyệt cùng quyết định xử lý của rủi ro… | Trình riêng hành động gắn rủi ro | Trình quyết định ở Sổ rủi ro |
| Chỉ kiểm tra hiệu quả hành động đã báo hoàn thành; không đóng trực tiếp (FR-RSK-006). | Kiểm tra sớm | Chờ chủ trì báo hoàn thành |
| Hành động chưa đạt phải có hạn thực hiện lại. | Thiếu Hạn mới | Nhập Hạn mới |
| Chỉ chủ trì hành động bắt đầu/báo hoàn thành. | Người khác thao tác | Chủ trì tự thực hiện |
| Chi phí thực tế cùng tiền tệ với chi phí dự kiến (không quy đổi – BR-FIN-02). | Khác tiền tệ | Dùng cùng tiền tệ |
| Công việc thuộc dự án chưa thực hiện hoặc đã kết thúc, hoặc công việc đã đóng. | Giao vào công việc dự án không hợp lệ | Chọn công việc đang mở |
| Thao tác không phù hợp với trạng thái hiện tại. | Bấm nút ở sai trạng thái | Tải lại để xem trạng thái mới nhất |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
