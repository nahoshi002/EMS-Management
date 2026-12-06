# 17. Khiếu nại (CASE)

> **Dành cho:** bộ phận Chăm sóc khách hàng / Quản lý chất lượng (tiếp nhận, xử lý), người chủ trì và người phối hợp xử lý, nhân viên tự gửi phản ánh nội bộ, khách hàng/đối tác dùng cổng khách hàng. **Menu:** Khiếu nại. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Khiếu nại quản lý **hồ sơ khiếu nại, phản ánh, yêu cầu** từ nhân viên (nội bộ) hoặc từ khách hàng bên ngoài. Hồ sơ được **tiếp nhận** (bắt đầu tính **SLA** – thời hạn phản hồi và giải quyết), **giao người chủ trì**, trao đổi công khai với người gửi hoặc **ghi chú nội bộ**, **yêu cầu bổ sung**, **trình kết quả xử lý** vào quy trình duyệt, rồi **đóng hồ sơ** kèm phản hồi cho người gửi. Sau khi đóng, người gửi đánh giá **mức hài lòng**. Khách hàng có tài khoản cổng có thể tự gửi và theo dõi hồ sơ tại **cổng khách hàng** (`/portal`).

Menu gồm 3 mục: **Hồ sơ khiếu nại**, **Chính sách SLA**, **Báo cáo khiếu nại**.

## Các màn hình

### Hồ sơ khiếu nại

![Danh sách hồ sơ khiếu nại](images/case-cases.jpg)

- **Đường dẫn:** Khiếu nại → Hồ sơ khiếu nại
- **Quyền:** `CASE.Case.Read` (Xem hồ sơ khiếu nại) để xem – cần cho mọi thao tác khác; `CASE.Case.Create` (Gửi hồ sơ nội bộ) để nhân viên tự lập hồ sơ, gửi bổ sung, đánh giá; `CASE.Case.Receive` (Tiếp nhận hồ sơ) để ghi hồ sơ thay khách hàng và tiếp nhận (kể cả hồ sơ từ cổng); `CASE.Case.Process` (Xử lý hồ sơ) để phân loại, giao chủ trì, thêm người phối hợp, trao đổi, yêu cầu bổ sung, liên kết; `CASE.Case.Submit` (Trình kết quả xử lý); `CASE.Case.Close` (Đóng / mở lại hồ sơ); `CASE.CaseActivity.ReadInternal` (Xem ghi chú nội bộ của hồ sơ); `CASE.Case.ReadRestricted` (Xem hồ sơ khiếu nại hạn chế) để xem hồ sơ mức **Hạn chế** dù không tham gia xử lý.
- **Làm gì được:** tìm kiếm, lọc theo trạng thái, tích **Hàng đợi của tôi** để chỉ xem hồ sơ của mình. Cột: **Số hồ sơ**, **Loại**, **Ưu tiên**, **Khách hàng** (hoặc "Nội bộ"), **Chủ trì**, **Bảo mật**, **Trạng thái**, **Tạo lúc**. Bấm **Chi tiết** để mở hồ sơ.

**Các bước – Lập hồ sơ mới**

1. Bấm **Thêm mới**.
2. Người có quyền tiếp nhận có thêm ô **Khách hàng (bỏ trống = nội bộ)**: chọn khách hàng khi ghi thay khách hàng bên ngoài; bỏ trống khi là hồ sơ nội bộ của chính mình.
3. Nhập **Loại**, **Ưu tiên** (theo danh mục cấu hình – sai sẽ bị từ chối), chọn **Bảo mật** (Thường / Hạn chế), nhập **Nội dung** → **Lưu**. Hồ sơ có số tự sinh và ở trạng thái **Nháp**.
4. Mở chi tiết, kiểm tra/bấm **Sửa** nếu cần, rồi bấm **Tiếp nhận (bắt đầu SLA)**. Từ lúc này SLA bắt đầu tính theo chính sách của mức ưu tiên.

**Các bước – Tiếp nhận hồ sơ khách hàng gửi qua cổng**

1. Hồ sơ từ cổng có dòng **Khách hàng gửi qua cổng** (tên người liên hệ). Người phụ trách khách hàng nhận thông báo khi có hồ sơ mới.
2. Bấm **Tiếp nhận hồ sơ từ cổng**, kiểm tra loại, mức ưu tiên và mức bảo mật → bấm **Tiếp nhận (bắt đầu SLA)**.

**Các bước – Xử lý hồ sơ**

1. **Giao chủ trì**: chọn người chủ trì; nếu đổi chủ trì thì bắt buộc nhập lý do.
2. **Phân loại**: đổi loại, mức ưu tiên, mức bảo mật (đổi ưu tiên/phân loại phải ghi lý do).
3. Thẻ **Người phối hợp** → **Thêm người phối hợp** (chọn nhân viên); bấm **Gỡ** để bỏ.
4. **Trao đổi công khai**: nội dung người gửi xem được. **Ghi chú nội bộ**: chỉ người có quyền xem ghi chú nội bộ thấy, **không bao giờ** hiện cho người gửi.
5. **Yêu cầu bổ sung**: nhập nội dung cần bổ sung → hồ sơ chuyển **Chờ bổ sung**; SLA tạm dừng nếu chính sách cho phép.
6. Khi người gửi bổ sung (hoặc nhân viên **Gửi bổ sung** thay khách hàng), hồ sơ tự tiếp tục xử lý, SLA chạy lại. Có thể bấm **Tiếp tục xử lý** để chạy lại mà không chờ bổ sung.
7. Thẻ **Tệp** → chọn **Hiển thị với người gửi** (Công khai / Nội bộ) rồi **Tải tệp lên**. Tệp người gửi tải lên luôn công khai.
8. Thẻ **Liên kết** → **Liên kết yêu cầu gốc**: chọn loại hồ sơ nguồn, nhập ID, chọn vai trò **Gốc** hoặc **Liên quan**.

**Các bước – Trình kết quả và đóng hồ sơ**

1. Khi hồ sơ **Đã tiếp nhận** hoặc **Đang thực hiện**, bấm **Trình kết quả xử lý**, nhập nội dung kết quả. Hồ sơ vào quy trình duyệt (**Chờ duyệt**); người duyệt thấy trong **Việc cần duyệt**.
2. Nếu được duyệt → **Đã giải quyết**. Nếu bị từ chối/trả lại → hồ sơ quay về xử lý tiếp.
3. Bấm **Đóng hồ sơ (phản hồi)**, nhập nội dung phản hồi gửi người gửi → **Đã đóng**. Người gửi qua cổng nhận email và thông báo.
4. Sau khi đóng, bấm **Nguyên nhân / mức hài lòng** để ghi **Nhóm nguyên nhân** (người đóng hồ sơ), **Mức hài lòng (1–5)** và ghi chú. Người gửi nội bộ tự đánh giá mức hài lòng.
5. Cần làm lại: bấm **Mở lại**, nhập lý do.

#### Thẻ trong chi tiết hồ sơ

| Thẻ | Nội dung |
| --- | --- |
| **Diễn biến** | Dòng thời gian mọi trao đổi; ghi chú nội bộ có nhãn "Nội bộ"; nội dung từ người gửi có nhãn xanh. |
| **Tệp** | Tệp của hồ sơ, hiển thị Công khai/Nội bộ, nguồn Người gửi/Bên xử lý; bấm tên tệp để tải. |
| **SLA** | Chính sách và phiên bản áp dụng, **Hạn phản hồi**, **Hạn giải quyết**, mục tiêu (phút), **Đã chạy (phút)** và số phút dừng, nhật ký sự kiện SLA; bảng **Sự cố liên quan** (từ phân hệ Rủi ro) kèm hành động khắc phục. |
| **Người phối hợp** | Người dùng, vai trò, trạng thái. |
| **Liên kết** | Hồ sơ nguồn, vai trò Gốc/Liên quan. |

- **Trạng thái hồ sơ:**

| Trạng thái (nội bộ) | Trên cổng khách hàng | Ý nghĩa |
| --- | --- | --- |
| **Nháp** | Chờ tiếp nhận | Mới lập/mới gửi, chưa tiếp nhận, SLA chưa chạy. |
| **Đã nhận** | Đã tiếp nhận | Đã tiếp nhận, SLA bắt đầu. |
| **Đang thực hiện** | Đang xử lý | Đang xử lý. |
| **Chờ bổ sung** | Cần quý khách bổ sung | Chờ người gửi bổ sung; SLA có thể tạm dừng. |
| **Chờ duyệt** | Đang xử lý | Kết quả đang trong quy trình duyệt. |
| **Đã giải quyết** | Đã có kết quả | Kết quả đã duyệt, chờ đóng và phản hồi. |
| **Đã đóng** | Đã đóng | Đã phản hồi người gửi; không gửi thêm trao đổi hoặc tệp. |

### Chính sách SLA

![Chính sách SLA](images/case-sla.jpg)

- **Đường dẫn:** Khiếu nại → Chính sách SLA
- **Quyền:** `CASE.SlaPolicy.Manage` (Quản lý chính sách SLA) để xem, tạo, sửa; `CASE.SlaPolicy.Submit` (Trình chính sách SLA).
- **Làm gì được:** xem cột **Mã** (kèm số phiên bản), **Phản hồi trong (phút)**, **Giải quyết trong (phút)**, **Trạng thái được dừng SLA**, **Trạng thái**, **Duyệt lúc**.

**Các bước – Tạo/sửa chính sách**

![Biểu mẫu chính sách SLA – lịch làm việc theo ngày và khung giờ](images/case-sla-form.jpg)

1. Bấm **Thêm mới** (hoặc **Sửa** trên phiên bản nháp).
2. Nhập **Mã**, **Phản hồi trong (phút)**, **Giải quyết trong (phút)** (giải quyết không ngắn hơn phản hồi).
3. Ở **Lịch làm việc**, mỗi ngày Thứ Hai…Chủ nhật có các khung giờ (mặc định T2–T6: 7:30–11:30 và 13:00–17:00): bấm **Thêm khung giờ** hoặc nút **−** để bớt; ngày không có khung giờ là ngày nghỉ. Chọn **Ngày nghỉ lễ** trong ô lịch. Khung giờ phải có giờ kết thúc sau giờ bắt đầu và không chồng lấn.
4. Chọn **Trạng thái được dừng SLA** (thường là **Chờ bổ sung**) → **Lưu**.
5. Bấm **Trình duyệt**; người duyệt xử lý trong **Việc cần duyệt**. Khi duyệt, phiên bản mới **Đang hoạt động** và phiên bản trước cùng mã chuyển **Ngừng dùng**.

- **Trạng thái:** **Nháp**, **Đang hoạt động**, **Ngừng dùng**.
- Mỗi mức ưu tiên được cấu hình gắn với một mã chính sách SLA. Hồ sơ đã tiếp nhận **giữ nguyên phiên bản** chính sách đã áp dụng.

### Báo cáo khiếu nại

![Báo cáo khiếu nại](images/case-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Khiếu nại
- **Quyền:** `CASE.Report.Read` (Xem báo cáo khiếu nại).
- **Làm gì được:** chọn kỳ, xem **Tiếp nhận**, **Đã đóng**, **Mở lại**, **TB phản hồi**, **TB giải quyết**, **Quá hạn đang mở**, **Vi phạm hạn phản hồi**, **Vi phạm hạn giải quyết**, **Chờ người gửi** (số hồ sơ, số phút), **Mức hài lòng TB**, **Không có SLA**; bảng đếm theo loại, ưu tiên, trạng thái, nhóm nguyên nhân, mức hài lòng.

### Cổng khách hàng (dành cho người gửi bên ngoài)

Không có ảnh chụp màn hình. Khách hàng/đối tác đăng nhập bằng tài khoản cổng được cấp (xem chương 16, mục **Tài khoản cổng**), hệ thống mở khu **Cổng khách hàng** tại địa chỉ `/portal`.

- **Quyền:** `CASE.Portal.Use` (Dùng cổng khách hàng – hồ sơ) để gửi và xem hồ sơ; `CRM.Portal.Read` (Dùng cổng khách hàng – thông tin tổ chức) để xem thông tin tổ chức.
- **Menu cổng:** **Hồ sơ của tổ chức**, **Thông tin tổ chức**, chuông **Thông báo**, nút đăng xuất.
- Nếu tài khoản chưa được gắn người liên hệ, cổng báo "Tài khoản chưa được cấp quyền dùng cổng. Vui lòng liên hệ đơn vị."

**Các bước cho khách hàng**

1. Mở **Hồ sơ của tổ chức**: thấy mọi hồ sơ mức thường của tổ chức; hồ sơ **Hạn chế** chỉ thấy hồ sơ mình gửi (có nhãn **Tôi gửi**).
2. Bấm **Gửi hồ sơ mới**, chọn **Loại hồ sơ**, nhập **Nội dung** (mô tả sự việc, thời gian, địa điểm, yêu cầu), đính kèm tệp nếu cần → **Gửi**. Hệ thống báo "Đã gửi hồ sơ. Đơn vị sẽ tiếp nhận và phản hồi."
3. Bấm vào hồ sơ để xem **Diễn biến** (Quý khách / Đơn vị xử lý), gửi **Gửi trao đổi / bổ sung** và **Gửi tệp**.
4. Khi đơn vị yêu cầu bổ sung, cổng hiện cảnh báo vàng; gửi nội dung bổ sung để hồ sơ được tiếp tục xử lý.
5. Sau khi hồ sơ đóng, bấm **Đánh giá mức hài lòng** (chọn số sao, nhập nhận xét).
6. **Thông tin tổ chức** chỉ để xem; cần cập nhật thì gửi hồ sơ cho đơn vị.

## Quy tắc cần nhớ

- Hồ sơ có đúng một người gửi: nhân viên (nội bộ) hoặc khách hàng (bên ngoài) (FR-CASE-001).
- SLA bắt đầu tính từ lúc **tiếp nhận**, theo lịch làm việc; chỉ tạm dừng ở trạng thái chính sách cho phép và phải có lý do (FR-CASE-004).
- Chính sách SLA đã duyệt không sửa; sửa sẽ tạo phiên bản mới; hồ sơ cũ giữ phiên bản đã áp dụng (BR-CASE-01).
- Đổi chủ trì, đổi mức ưu tiên/phân loại và mở lại phải ghi lý do (FR-CASE-003/004/006).
- Người gửi không tự thay kết luận xử lý hồ sơ của mình; sau khi gửi chỉ được gửi bổ sung, không sửa nội dung đã gửi (FR-CASE-003).
- Ghi chú nội bộ không bao giờ hiển thị cho người gửi (SQ10, CL11).
- Kết quả xử lý phải được duyệt trước khi đóng; chỉ đóng/mở lại hồ sơ có kết quả đã duyệt hoặc đã đóng (SQ10 – chốt 2026-11-12).
- Một yêu cầu nguồn chỉ là nguồn phát sinh của một hồ sơ đang mở – không lập hai hồ sơ tính SLA cho một yêu cầu (FR-CASE-007).
- Đóng khiếu nại và đóng hành động khắc phục (phân hệ Rủi ro) là hai kết quả riêng (AC07).
- Cổng khách hàng: trao đổi công khai, yêu cầu bổ sung, phản hồi đóng hồ sơ được gửi email tự động và thông báo trên cổng tới người liên hệ (chốt 2026-11-14).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Loại hồ sơ '…' không có trong danh mục cấu hình Case:Types. / Mức ưu tiên '…' không có trong danh mục… | Gõ sai loại/ưu tiên. | Nhập đúng giá trị theo danh mục; hỏi quản trị nếu không rõ. |
| Đổi chủ trì, đổi mức ưu tiên/phân loại và mở lại phải ghi lý do… | Bỏ trống lý do. | Nhập lý do. |
| Hồ sơ chưa có chủ trì. | Trình kết quả khi chưa giao chủ trì. | Bấm **Giao chủ trì** trước. |
| Hồ sơ không ở giai đoạn xử lý. | Thao tác không đúng trạng thái. | Tải lại để xem trạng thái hiện tại. |
| Hồ sơ đã đóng: mở lại có lý do trước khi thay đổi (FR-CASE-006). / Hồ sơ đã đóng: không gửi thêm trao đổi hoặc tệp. | Thao tác trên hồ sơ đã đóng. | Bấm **Mở lại** (có lý do) nếu thực sự cần. |
| Chỉ đóng/mở lại hồ sơ có kết quả đã được duyệt hoặc đã đóng. | Đóng khi kết quả chưa duyệt. | Trình kết quả và chờ duyệt. |
| Người gửi không tự thay kết luận xử lý hồ sơ của mình (FR-CASE-003). | Người gửi tự xử lý hồ sơ của mình. | Giao người khác chủ trì. |
| Chỉ người gửi hồ sơ gửi bổ sung. | Người khác bấm gửi bổ sung hồ sơ nội bộ. | Để người gửi tự bổ sung. |
| Tài khoản chưa gắn hồ sơ nhân viên: không gửi hồ sơ nội bộ được. | Tài khoản không có hồ sơ nhân viên. | Liên hệ quản trị gắn tài khoản với nhân viên. |
| Khách hàng chưa được duyệt hoặc đã ngừng. | Chọn khách hàng Nháp/Ngừng. | Duyệt hoặc kích hoạt khách hàng ở phân hệ Khách hàng. |
| Yêu cầu nguồn đã là nguồn phát sinh của hồ sơ … chưa đóng… | Liên kết gốc trùng. | Dùng hồ sơ đang mở hoặc chọn vai trò **Liên quan**. |
| Mức hài lòng từ 1 đến 5. | Nhập sai điểm. | Nhập 1–5. |
| Thời hạn phản hồi/giải quyết phải dương, giải quyết không ngắn hơn phản hồi. / Lịch làm việc không hợp lệ: … | Sai số phút hoặc khung giờ trong lịch. | Sửa theo ví dụ trong biểu mẫu. |
| Chính sách SLA đã duyệt: không sửa, lập phiên bản mới (BR-CASE-01). / Mã chính sách đã có phiên bản nháp. | Sửa bản đã duyệt hoặc đã có bản nháp. | Sửa phiên bản nháp đang có. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại. | Đóng chi tiết, mở lại hồ sơ rồi thao tác lại. |
