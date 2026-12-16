# 16. Khách hàng (CRM)

> **Dành cho:** phòng Chăm sóc khách hàng / Kế hoạch – kinh doanh, người phụ trách khách hàng (đơn vị, doanh nghiệp ký hợp đồng khám sức khỏe, đối tác dịch vụ), lãnh đạo xem báo cáo. **Menu:** Khách hàng. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Khách hàng lưu **hồ sơ khách hàng** (xây trên danh mục đối tác), **người liên hệ**, **cơ hội**, **tương tác** (gọi điện, gặp mặt, email, khảo sát) và **lịch chăm sóc**. Bạn có thể ghi nhận **đồng ý nhận tin** theo từng kênh (Email, SMS, Zalo OA) và gửi **tin chăm sóc** chỉ cho người đã đồng ý. **Chương trình chăm sóc** chạy tự động theo sinh nhật, theo **nhóm khách hàng động** hoặc sau khi đóng hồ sơ khiếu nại; có thể kèm **khảo sát hài lòng qua đường dẫn**. Người liên hệ có thể được cấp **tài khoản cổng khách hàng** để gửi và theo dõi hồ sơ khiếu nại.

Menu gồm 4 mục: **Khách hàng**, **Lịch chăm sóc**, **Chương trình chăm sóc**, **Báo cáo khách hàng**.

## Các màn hình

### Khách hàng

![Danh sách khách hàng](images/crm-customers.jpg)

- **Đường dẫn:** Khách hàng → Khách hàng
- **Quyền:** `CRM.Customer.Read` (Xem khách hàng) để xem; `CRM.Customer.Create` (Tạo khách hàng); `CRM.Customer.Update` (Sửa khách hàng) để đổi người phụ trách, nhóm, ngừng/kích hoạt; `CRM.Customer.Submit` (Trình duyệt khách hàng); `CRM.Customer.Merge` (Hợp nhất khách hàng trùng); `CRM.Contact.Manage` (Quản lý người liên hệ); `CRM.Opportunity.Manage` (Quản lý cơ hội); `CRM.Interaction.Record` (Ghi tương tác); `CRM.CareTask.Manage` (Quản lý lịch chăm sóc); `CRM.Message.Send` (Gửi tin chăm sóc SMS/Zalo); `CRM.PortalAccount.Manage` (Cấp tài khoản cổng khách hàng).
- **Làm gì được:** tìm kiếm, lọc theo trạng thái; danh sách có cột **Mã**, **Đối tác**, **Nhóm khách hàng**, **Người phụ trách**, **Trạng thái**. Bấm **Chi tiết** để mở hồ sơ.

**Các bước – Tạo khách hàng**

1. Bấm **Thêm mới**.
2. Chọn **Đối tác có sẵn** (chọn trong danh sách) hoặc **Đối tác mới** (nhập Mã, Tên, loại đối tác, mã số thuế, email).
3. Chọn **Người phụ trách** (mặc định là bạn) và nhập **Nhóm khách hàng** nếu có → **Lưu**.
4. Nếu hệ thống phát hiện **Có thể trùng khách hàng** (trùng mã số thuế, email, điện thoại), danh sách hồ sơ nghi trùng hiện ở đầu biểu mẫu. Kiểm tra kỹ; nếu chắc chắn không trùng, tích **Vẫn tạo (đã kiểm tra không trùng)** rồi **Lưu** lại.
5. Hồ sơ mới ở trạng thái **Nháp**. Mở chi tiết, bấm **Trình duyệt**; người duyệt thấy trong **Việc cần duyệt**. Khi duyệt xong, khách hàng chuyển **Đang hoạt động**.

#### Chi tiết khách hàng

Phần đầu hiện trạng thái, người phụ trách, nhóm, mã số thuế, email, số cơ hội mở và số lịch chăm sóc mở. Các nút: **Sửa**, **Trình duyệt** (khi Nháp), **Ngừng sử dụng** / **Kích hoạt** (nhập lý do), **Hợp nhất hồ sơ trùng vào hồ sơ này**. Các thẻ:

| Thẻ | Dùng để |
| --- | --- |
| **Người liên hệ** | Thêm/sửa/ngừng người liên hệ (Tên, Email, Điện thoại); nút **Chăm sóc** mở thông tin chăm sóc và đồng ý nhận tin. |
| **Tương tác** | Xem và **Ghi tương tác**. |
| **Cơ hội** | **Thêm cơ hội**, sửa, **Kết thúc cơ hội**. |
| **Lịch chăm sóc** | **Lập lịch chăm sóc**, sửa, hủy, **Hoàn thành bằng tương tác**. |
| **Tin nhắn** | Tin SMS/Zalo đã gửi cho người liên hệ; nút **Gửi tin chăm sóc**. |
| **Tài khoản cổng** | (chỉ khi có quyền cấp tài khoản cổng) cấp/thu hồi tài khoản cổng khách hàng. |
| **Hợp đồng** | Văn bản hợp đồng liên quan (mã, tên, trạng thái, hiệu lực). |
| **Công nợ phải thu** | Công nợ từ phân hệ Tài chính (nếu bạn có quyền xem). |

**Các bước – Ghi tương tác**

1. Ở thẻ **Tương tác**, bấm **Ghi tương tác**.
2. Chọn **Hình thức** (Gọi điện / Gặp mặt / Email / Khảo sát), người liên hệ, **Thời điểm** (không ở tương lai), nhập **Kết quả**.
3. Muốn hẹn việc tiếp theo: tích **Việc tiếp theo**, nhập tên việc, người phụ trách, hạn → **Lưu**. Hệ thống tạo luôn một việc trong lịch chăm sóc.

> Tương tác loại Email gắn với thư hệ thống do phân hệ Email **tự ghi** khi thư được nhà cung cấp nhận; ghi tay loại Email thì không kèm thư (FR-CRM-006).

**Các bước – Cơ hội**

1. Ở thẻ **Cơ hội**, bấm **Thêm cơ hội**, nhập **Tên**, **Giai đoạn** (theo danh mục giai đoạn cấu hình trên máy chủ), **Giá trị dự kiến**, **Xác suất (%)** (0–100), **Dự kiến chốt** → **Lưu**.
2. Khi có kết quả: bấm **Kết thúc cơ hội**, chọn **Kết quả** (Thắng / Thua / Hủy) và nhập **Lý do**. Cơ hội đã kết thúc không sửa được.

**Các bước – Gộp hồ sơ trùng**

1. Mở hồ sơ **giữ lại** (đang hoạt động), bấm **Hợp nhất hồ sơ trùng vào hồ sơ này**.
2. Chọn **Hồ sơ bị hợp nhất**, nhập **Lý do** → **Lưu**. Cơ hội, tương tác, lịch chăm sóc, người liên hệ chuyển sang hồ sơ giữ lại; hồ sơ kia chuyển **Đã hợp nhất**.

**Các bước – Ghi nhận đồng ý nhận tin (SMS/Zalo/Email)**

1. Ở thẻ **Người liên hệ**, bấm **Chăm sóc** trên dòng người liên hệ.
2. Trong khung **Thông tin chăm sóc**, nhập **Ngày sinh** và **Zalo user id** nếu có → **Lưu**. Ô Zalo user id gõ tay được, hoặc chọn trong danh sách người đã quan tâm OA (tìm theo tên/số đã chia sẻ).
3. Trong khung **Đồng ý nhận tin**, gạt công tắc của kênh (Email / SMS / Zalo OA). Hệ thống hỏi **Căn cứ** (vd phiếu đăng ký tại quầy, cuộc gọi ngày…, khách nhắn trên Zalo) – bắt buộc nhập.
4. Mọi lần **Ghi nhận đồng ý** / **Ghi nhận từ chối** được giữ trong bảng **Lịch sử ghi nhận**. Kênh chưa ghi nhận hiện "Chưa hỏi".

**Các bước – Gửi tin chăm sóc**

1. Ở thẻ **Tin nhắn**, bấm **Gửi tin chăm sóc**.
2. Chọn **Kênh**, chọn **Người nhận** (nhiều người được), nhập **Nội dung** (dùng được biến `{{Contact_Name}}`, `{{Customer_Name}}`) → **Lưu**.
   - **SMS** – gửi tới số điện thoại.
   - **Zalo OA** – tin Tư vấn tới Zalo user id; chỉ tới được người quan tâm OA và có tương tác trong 7 ngày. Nếu quản trị đã đặt mẫu ZBS dự phòng, tin không tới được sẽ tự chuyển sang tin mẫu qua số điện thoại.
   - **Zalo mẫu (ZBS)** – chọn thêm **Mẫu ZBS**; tin gửi tới số điện thoại gắn Zalo và **tính phí theo tin** (đơn giá hiện cạnh tên mẫu). Nội dung (nếu nhập) điền vào biến `{{Message}}` của mẫu. Dùng chung đồng ý kênh **Zalo**.
3. Khung **Kết quả gửi** cho biết từng người: đã xếp hàng gửi / chưa đồng ý kênh này / thiếu số/Zalo id / kênh chưa cấu hình / địa chỉ không hợp lệ / mẫu ZBS chưa dùng được.

**Các bước – Cấp tài khoản cổng khách hàng**

1. Quản trị tạo trước một tài khoản loại **Đối tác (Partner)** ở phân hệ Phân quyền.
2. Mở khách hàng **đang hoạt động**, thẻ **Tài khoản cổng**, bấm **Cấp tài khoản cổng**.
3. Chọn **Người liên hệ**, nhập **Tên đăng nhập** → **Lưu**. Người liên hệ thấy mọi hồ sơ khiếu nại mức thường của khách hàng trên cổng.
4. Muốn ngừng: bấm **Thu hồi**, nhập lý do (lịch sử được giữ). Trạng thái: **Đang dùng**, **Đã thu hồi**; nếu tài khoản bị khóa có nhãn **Tài khoản đã khóa**.

- **Trạng thái khách hàng:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Mới tạo, chưa duyệt; chưa ghi cơ hội/tương tác/việc chăm sóc mới. |
| **Đang hoạt động** | Đã duyệt; dùng đầy đủ. |
| **Ngừng sử dụng** | Tạm ngừng; có thể kích hoạt lại (có lý do). |
| **Đã hợp nhất** | Đã gộp vào hồ sơ khác; chỉ xem. |

- **Trạng thái cơ hội:** **Mở**, **Thắng**, **Thua**, **Đã hủy**.

### Lịch chăm sóc

![Lịch chăm sóc](images/crm-care.jpg)

- **Đường dẫn:** Khách hàng → Lịch chăm sóc
- **Quyền:** `CRM.Customer.Read` (Xem khách hàng) để xem; `CRM.CareTask.Manage` (Quản lý lịch chăm sóc) để sửa, hủy; `CRM.Interaction.Record` (Ghi tương tác) để hoàn thành.
- **Làm gì được:** xem mọi việc chăm sóc; lọc theo khách hàng, trạng thái (mặc định **Mở**), hạn đến ngày, và ô **Của tôi** (mặc định bật). Hạn đã qua mà việc còn mở hiện chữ đỏ.

**Các bước – Hoàn thành việc chăm sóc**

1. Tìm việc **Mở**, bấm **Hoàn thành bằng tương tác**.
2. Nhập thông tin tương tác (hình thức, thời điểm, kết quả) → **Lưu**. Việc chuyển **Xong**.
3. Muốn đổi hạn/người phụ trách: bấm **Sửa**. Không làm nữa: bấm **Hủy**, nhập lý do.

- **Trạng thái:** **Mở**, **Xong**, **Đã hủy**.

> Việc chăm sóc mới được lập ở thẻ **Lịch chăm sóc** trong chi tiết khách hàng (nút **Lập lịch chăm sóc**), hoặc tự động khi ghi tương tác có **Việc tiếp theo**, hoặc do chương trình chăm sóc kênh "Tạo việc chăm sóc".

### Chương trình chăm sóc

![Chương trình chăm sóc](images/crm-care-programs.jpg)

- **Đường dẫn:** Khách hàng → Chương trình chăm sóc
- **Quyền:** `CRM.Customer.Read` (Xem khách hàng) để xem; `CRM.CareProgram.Manage` (Quản lý chương trình chăm sóc) để tạo, sửa nhóm và chương trình, tạm dừng/chạy lại; `CRM.CareProgram.Submit` (Trình duyệt chương trình chăm sóc); thẻ **Khảo sát hài lòng** cần `CRM.Report.Read` (Xem báo cáo khách hàng).
- **Làm gì được:** 3 thẻ **Chương trình**, **Nhóm khách hàng động**, **Khảo sát hài lòng**.

**Các bước – Tạo nhóm khách hàng động**

1. Thẻ **Nhóm khách hàng động** → **Thêm nhóm**.
2. Nhập **Mã**, **Tên** và ít nhất một **Điều kiện** (các điều kiện kết hợp AND):
   - **Phân loại khách hàng** – trùng khớp trường "Nhóm khách hàng" trên hồ sơ;
   - **Không tương tác (ngày)** – không có tương tác trong N ngày gần nhất (1–3650);
   - **Có người liên hệ sinh nhật trong tháng** – Có / Không / Không xét;
   - **Đang có việc chăm sóc mở** – Có / Không / Không xét.
3. **Lưu**. Bấm **Thành viên hiện tại** để xem danh sách người liên hệ đang thỏa điều kiện. **Ngừng nhóm** / **Dùng lại nhóm** để bật tắt.

**Các bước – Tạo và chạy chương trình chăm sóc**

1. Thẻ **Chương trình** → **Thêm chương trình**.
2. Nhập **Mã**, **Tên**, chọn **Kích hoạt**:
   - **Sinh nhật** – gửi trước N ngày;
   - **Định kỳ theo nhóm** – bắt buộc chọn **Nhóm động** và **Chu kỳ (ngày)** 1–366;
   - **Sau khi đóng hồ sơ** – gửi sau N ngày khi hồ sơ khiếu nại đóng.
3. Chọn **Kênh**: Email / SMS / Zalo OA / Zalo mẫu (ZBS) / Tạo việc chăm sóc. Kênh **Zalo mẫu (ZBS)** phải chọn thêm **Mẫu ZBS** đã dùng được (tính phí theo tin; nội dung mẫu điền vào biến `{{Message}}`). Nhập **Số ngày** (0–60).
4. Nhập **Tiêu đề / tên việc** (bắt buộc với Email và Tạo việc chăm sóc) và **Nội dung mẫu** (biến `{{Contact_Name}}`, `{{Customer_Name}}`, `{{Survey_Link}}`) → **Lưu**.
5. Bấm **Trình duyệt**. Chương trình chỉ chạy sau khi nội dung được duyệt (người duyệt xử lý trong **Việc cần duyệt**).
6. Khi đang chạy, có thể **Tạm dừng** / **Chạy lại**. Bấm **Các lần chạy** để xem từng lần: **Ngày chạy**, **Khách hàng**, **Người liên hệ**, **Kết quả** (Đã lên lịch, Đã gửi, Đã tạo việc, Chưa đồng ý kênh, Thiếu địa chỉ, Kênh chưa cấu hình, Lỗi).

- **Trạng thái chương trình:** **Nháp**, **Chờ duyệt**, **Đang hoạt động**, **Tạm dừng**. Sửa nội dung chương trình sẽ đưa về **Nháp** và phải duyệt lại.

**Khảo sát hài lòng qua đường dẫn**

1. Thêm biến `{{Survey_Link}}` vào nội dung chương trình (SMS/Zalo/Email). Mỗi người nhận có **một đường dẫn riêng**.
2. Khách mở đường dẫn trên điện thoại/máy tính, **không cần đăng nhập**, chọn mức hài lòng 1–5 sao (Rất không hài lòng → Rất hài lòng), nhập góp ý (không bắt buộc), bấm **Gửi đánh giá**.
3. Mỗi đường dẫn chỉ trả lời **một lần** và trong thời hạn; câu trả lời được ghi thành tương tác **Khảo sát** của khách hàng.
4. Thẻ **Khảo sát hài lòng** liệt kê: Gửi lúc, Khách hàng, Người liên hệ, Chương trình, Trạng thái (**Chờ trả lời** / **Đã trả lời** / **Hết hạn**), Điểm, Góp ý, Trả lời lúc.

### Người quan tâm Zalo OA

![Người quan tâm Zalo OA](images/crm-zalo-followers.jpg)

- **Đường dẫn:** Khách hàng → Người quan tâm Zalo OA
- **Quyền:** `CRM.Customer.Read` để xem; `CRM.Contact.Manage` để gắn/bỏ gắn người liên hệ và gửi mẫu xin thông tin.
- **Làm gì được:** xem người dùng Zalo đã quan tâm hoặc nhắn tin với OA (cập nhật tự động qua webhook của Zalo): trạng thái quan tâm, **Tương tác gần nhất** (nhãn **trong 7 ngày** = gửi được tin Tư vấn miễn phí; **quá 7 ngày** = cần tin mẫu ZBS), số điện thoại họ đã chia sẻ, người liên hệ đã gắn. Tìm theo id, tên hoặc số đã chia sẻ.

**Các bước – Gắn người dùng Zalo với người liên hệ**

1. Cách tự động: bấm **Xin thông tin** trên dòng người dùng. Zalo gửi họ mẫu "chia sẻ thông tin". Khi họ gửi lại số điện thoại, EMS tự gắn với người liên hệ đang dùng có **cùng số** – chỉ khi đúng một người khớp và người đó chưa gắn Zalo khác.
2. Cách thủ công: bấm **Gắn người liên hệ**, chọn khách hàng rồi người liên hệ → **Lưu**. Một người dùng Zalo chỉ gắn một người liên hệ; muốn đổi thì **Bỏ gắn** trước.
3. Sau khi gắn, người liên hệ dùng được kênh **Zalo OA** khi gửi tin chăm sóc (vẫn cần đồng ý kênh Zalo).

- **Trạng thái:** **Đang quan tâm**, **Đã bỏ quan tâm**, **Chưa rõ** (mới chỉ thấy tin nhắn, chưa thấy sự kiện quan tâm).

### Báo cáo khách hàng

![Báo cáo khách hàng](images/crm-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Khách hàng
- **Quyền:** `CRM.Report.Read` (Xem báo cáo khách hàng).
- **Làm gì được:** chọn kỳ, xem: cơ sở tính, **Khách hàng mới**, **Đang hoạt động**, **Giữ chân**, **Cơ hội mở** (và giá trị), **Giá trị có trọng số**, **Thắng**, **Thua**, số **Tương tác**, **Lịch chăm sóc đến hạn**, **Hoàn thành đúng hạn**, **Quá hạn**, **Đã thu (FIN)**; bảng cơ hội theo giai đoạn, tương tác theo hình thức, và kết quả khảo sát (lời mời, đã trả lời, điểm hài lòng trung bình, phân bố điểm).


> **Số điện thoại** (chốt 2026-12-10): số nhập mới hoặc sửa phải đúng dạng Việt Nam `0xxxxxxxxx` hoặc `+84xxxxxxxxx` (10–11 chữ số); khoảng trắng, dấu chấm,
> gạch ngang được bỏ khi lưu (`0909 000 111` → `0909000111`). Số cũ đã lưu giữ nguyên, sửa trường khác vẫn lưu được.

## Quy tắc cần nhớ

- Kiểm tra trùng theo mã số thuế, email, điện thoại khi tạo khách hàng/người liên hệ; chỉ tạo khi đã xác nhận không trùng (FR-CRM-001).
- Một đối tác chỉ có **một** hồ sơ khách hàng (FR-CRM-002).
- Khách hàng phải được duyệt (BR-WF-01); khách hàng **Nháp** hoặc **Ngừng sử dụng** không ghi cơ hội, tương tác, việc chăm sóc mới.
- Giá trị cơ hội **không phải doanh thu** (CL11); giai đoạn cơ hội theo danh mục cấu hình (FR-CRM-004).
- Chỉ người chịu trách nhiệm việc chăm sóc (hoặc người quản lý hồ sơ khách hàng) mới ghi kết quả việc đó.
- Tin chăm sóc chỉ gửi kênh mà người liên hệ **đã đồng ý**, có căn cứ ghi nhận và lịch sử (NĐ 13/2023, NĐ 91/2020 – chốt 2026-11-14).
- Chương trình chăm sóc chỉ chạy sau khi được duyệt; sửa nội dung phải duyệt lại.
- Khảo sát qua đường dẫn: mỗi người một mã, trả lời một lần, trước hạn; điểm từ 1 đến 5.
- Tài khoản cổng: phải là tài khoản loại **Đối tác** đang hoạt động; một người liên hệ chỉ có một tài khoản cổng đang dùng; thu hồi có lý do, giữ lịch sử (chốt 2026-11-14).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Có hồ sơ có thể trùng (mã số thuế, email, điện thoại)… | Nghi trùng hồ sơ đã có. | Kiểm tra danh sách nghi trùng; nếu không trùng, tích **Vẫn tạo** rồi lưu. |
| Đối tác đã có hồ sơ khách hàng: một đối tác một vai trò khách hàng (FR-CRM-002). | Đối tác đã là khách hàng. | Mở hồ sơ khách hàng sẵn có. |
| Đối tác đã ngừng giao dịch. | Chọn đối tác bị ngừng. | Nhờ bộ phận mua sắm kích hoạt lại hoặc chọn đối tác khác. |
| Khách hàng chưa được duyệt hoặc đã ngừng: không ghi cơ hội, tương tác, việc chăm sóc mới. | Hồ sơ ở Nháp/Ngừng sử dụng. | Trình duyệt hoặc kích hoạt lại hồ sơ. |
| Chỉ trình duyệt hồ sơ khách hàng đang nháp. | Trình lại hồ sơ đã duyệt. | Không cần trình lại. |
| Tương tác đã diễn ra: thời điểm không ở tương lai. | Chọn thời điểm sau hiện tại. | Sửa thời điểm; việc tương lai thì lập **lịch chăm sóc**. |
| Giai đoạn '…' không có trong danh mục cấu hình… | Gõ sai tên giai đoạn. | Nhập đúng giai đoạn theo danh mục. |
| Xác suất từ 0 đến 100 (%). | Xác suất ngoài giới hạn. | Nhập lại giá trị hợp lệ. |
| Cơ hội đã kết thúc: không sửa. | Sửa cơ hội Thắng/Thua/Hủy. | Tạo cơ hội mới nếu cần. |
| Chỉ người chịu trách nhiệm việc chăm sóc… ghi kết quả. | Hoàn thành việc của người khác. | Báo người phụ trách hoặc người quản lý hồ sơ. |
| Việc chăm sóc đã hoàn thành hoặc đã hủy. | Thao tác trên việc đã đóng. | Tải lại danh sách. |
| Chương trình định kỳ cần chọn nhóm khách hàng và chu kỳ 1–366 ngày. | Thiếu nhóm/chu kỳ. | Chọn **Nhóm động** và nhập **Chu kỳ (ngày)**. |
| Email và việc chăm sóc cần tiêu đề. | Bỏ trống **Tiêu đề / tên việc**. | Nhập tiêu đề. |
| Nhóm cần ít nhất một điều kiện. | Nhóm động chưa có điều kiện. | Chọn ít nhất một điều kiện. |
| Tài khoản cổng phải là tài khoản loại đối tác (Partner) đang hoạt động. / Tài khoản này đang gắn với một người liên hệ khác. / Người liên hệ đã có tài khoản cổng đang dùng. | Sai loại tài khoản hoặc đã cấp trước đó. | Nhờ quản trị tạo tài khoản Partner mới; thu hồi liên kết cũ nếu cần. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại. | Bấm **Tải lại** rồi thao tác lại. |
