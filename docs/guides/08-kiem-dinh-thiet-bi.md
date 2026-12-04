# 08. Kiểm định thiết bị (EQC)

> **Dành cho:** phòng Vật tư – Thiết bị y tế (người khai báo giấy), kỹ sư/người có chuyên môn xác minh giấy kiểm định, lãnh đạo phê duyệt, người quản lý yêu cầu kiểm định. **Menu:** Thiết bị. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Nhiều thiết bị y tế phải có **giấy kiểm định** và/hoặc **giấy hiệu chuẩn** còn hiệu lực mới được sử dụng. Phân hệ này giúp bạn:

- Khai báo **yêu cầu kiểm định** cho từng nhóm thiết bị hoặc từng thiết bị (loại giấy nào, phạm vi, có bắt buộc có thời hạn không).
- Lưu **giấy kiểm định/hiệu chuẩn** từng kỳ kèm phạm vi thông số và tệp bằng chứng, cho người có chuyên môn xác minh rồi trình phê duyệt.
- **Đánh giá điều kiện sử dụng**: hệ thống trả lời thiết bị **Đủ điều kiện**, **Không đủ điều kiện** hay **Chưa xác định** trong một khoảng thời gian. Kết quả này được dùng tự động khi đặt lịch và bắt đầu dùng thiết bị (chương 07).

## Các màn hình

### Giấy kiểm định

![Danh sách giấy kiểm định / hiệu chuẩn](images/eqc-certificates.jpg)

- **Đường dẫn:** Thiết bị → Giấy kiểm định (tiêu đề trang: **Giấy kiểm định / hiệu chuẩn**). Danh sách giấy của một thiết bị cũng có ở thẻ **Giấy kiểm định** trong khung chi tiết thiết bị.
- **Quyền:** `EQC.EquipmentCertificate.Read` (Xem giấy kiểm định / hiệu chuẩn) để xem; `EQC.EquipmentCertificate.Create` (Khai báo giấy kiểm định) để thêm và lập kỳ mới; `EQC.EquipmentCertificate.Update` (Sửa giấy kiểm định) để sửa, thêm phạm vi và tệp; `EQC.EquipmentCertificate.Verify` (Xác nhận giấy kiểm định) để xác minh, kết luận; `EQC.EquipmentCertificate.Submit` (Trình xác nhận giấy kiểm định) để trình duyệt; `EQC.EquipmentCertificate.Revoke` (Thu hồi giấy kiểm định) để thu hồi; `EQC.EquipmentCertificate.Report` (Xem báo cáo kiểm định) để tải báo cáo.
- **Làm gì được:**
  - Lọc theo **Thiết bị**, **Loại giấy** (Kiểm định / Hiệu chuẩn), **Trạng thái giấy**, **Xác minh**.
  - Các cột: Thiết bị, Loại giấy, Số, Hiệu lực, Xác minh, Kết luận kỹ thuật, Trạng thái giấy.
  - Người có quyền báo cáo thấy các nút **Tải CSV · Expiring** (giấy hết hạn trong 30 ngày tới), **Tải CSV · Statuses** (đếm theo trạng thái), **Tải CSV · Unconfigured** (thiết bị chưa cấu hình yêu cầu).

**Quy trình một giấy (khai báo → xác minh → trình duyệt → hiệu lực):**

1. **Khai báo:** bấm **Thêm mới**. Chọn **Thiết bị** (không đổi sau khi lập), **Loại giấy**, nhập **Số**, **Nơi cấp**, **Ngày thực hiện**, **Ngày cấp**.
2. Chọn **Cách tính hiệu lực**:
   - **Theo ngày**: nhập **Hiệu lực từ** và **Hiệu lực đến** (ngày). Giấy có hiệu lực từ 00:00 ngày bắt đầu đến hết ngày kết thúc (giờ Việt Nam).
   - **Theo thời điểm chính xác**: nhập **Hiệu lực từ (thời điểm)** và **Hiệu lực đến (thời điểm)** có giờ phút.
   - Giấy không có hạn: đánh dấu **Không thời hạn** (ô ngày hết hạn bị khóa).
3. Bấm **Lưu**. Giấy ở trạng thái **Nháp**, xác minh **Chờ xử lý**.
4. **Thêm phạm vi:** trong khung chi tiết, thẻ **Phạm vi thông số** → **Thêm phạm vi** → nhập **Thông số**, **Dải đo**, **Đơn vị**, **Đánh giá** → **Lưu**.
5. **Gắn tệp bằng chứng:** thẻ **Tệp bằng chứng** → **Gắn tệp bằng chứng** → chọn **Phiên bản tệp** của văn bản scan giấy (văn bản phải có trong phân hệ Văn bản) → **Lưu**.
6. **Xác minh** (người có chuyên môn): bấm **Xác minh, kết luận**, chọn **Xác minh** (Đã xác minh / Cần bổ sung / Từ chối) và **Kết luận kỹ thuật** (Chấp nhận / Không chấp nhận / Chờ xử lý), ghi **Ghi chú** → **Lưu**.
7. **Trình duyệt:** khi giấy **Đã xác minh** và **Chấp nhận**, bấm **Trình duyệt** → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**; duyệt xong giấy thành **Đang hoạt động** và bắt đầu được tính từ ngày hiệu lực.

Lưu ý: "Chỉ hồ sơ nháp mới được sửa, thêm phạm vi và tệp." Sửa nội dung nháp sau khi đã xác minh sẽ làm kết luận xác minh trước đó mất giá trị – cần xác minh lại.

**Gia hạn (kỳ mới):** mở giấy không còn nháp → **Lập kỳ mới (gia hạn)**. Hệ thống tạo giấy nháp mới liên kết **Kỳ trước** (cùng thiết bị, cùng loại). Làm lại các bước 2–7. Giấy cũ **không** được kéo dài.

**Thu hồi:** mở giấy **Đang hoạt động** → **Thu hồi** → nhập **Lý do** → **Lưu**. "Thu hồi có hiệu lực ngay ở lần kiểm tra điều kiện kế tiếp (API-EQC-09)."

**Trạng thái giấy (vòng đời):**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Đang khai báo/xác minh, chưa được tính khi đánh giá |
| Đang hoạt động | Đã duyệt, được tính trong khoảng hiệu lực |
| Đã thu hồi | Không còn được tính từ lần kiểm tra tiếp theo |

**Xác minh và kết luận kỹ thuật:**

| Cột | Nhãn | Ý nghĩa |
| --- | --- | --- |
| Xác minh | Chờ xử lý | Chưa xác minh (hoặc nháp vừa bị sửa) |
| Xác minh | Đã xác minh | Đã kiểm tra giấy; phải kèm Chấp nhận hoặc Không chấp nhận |
| Xác minh | Cần bổ sung | Thiếu thông tin, người khai báo bổ sung rồi xác minh lại |
| Xác minh | Từ chối | Giấy không hợp lệ |
| Kết luận kỹ thuật | Chấp nhận | Kết quả kiểm định/hiệu chuẩn đạt, được trình duyệt |
| Kết luận kỹ thuật | Không chấp nhận | Kết quả không đạt, không trình duyệt được |

### Yêu cầu kiểm định

![Danh sách yêu cầu kiểm định](images/eqc-requirements.jpg)

- **Đường dẫn:** Thiết bị → Yêu cầu kiểm định
- **Quyền:** `EQC.EquipmentRequirement.Read` (Xem yêu cầu kiểm định) để xem; `EQC.EquipmentRequirement.Manage` (Quản lý yêu cầu kiểm định) để thêm phiên bản, kết thúc áp dụng; `EQC.EquipmentRequirement.Exempt` (Miễn yêu cầu kiểm định) để lập yêu cầu miễn giấy.
- **Làm gì được:**
  - Lọc theo **Nhóm thiết bị**, **Thiết bị**, **Loại giấy**.
  - Các cột: Áp dụng cho, Loại giấy, Phiên bản, Phạm vi yêu cầu, Bắt buộc có giấy (thẻ **Bắt buộc có giấy** hoặc **Miễn**, kèm **Giấy phải có thời hạn**), Hiệu lực từ, Hiệu lực đến, Căn cứ.

**Thêm phiên bản yêu cầu:**

1. Bấm **Thêm phiên bản yêu cầu**.
2. **Áp dụng cho**: chọn **Nhóm thiết bị** (áp cho cả nhóm) hoặc **Thiết bị** (một máy cụ thể), rồi chọn đối tượng.
3. Chọn **Loại giấy**, nhập **Phạm vi yêu cầu** (tối đa 500 ký tự).
4. Đánh dấu **Bắt buộc có giấy** và/hoặc **Giấy phải có thời hạn**. "Bỏ chọn "Bắt buộc" là miễn giấy – cần quyền riêng."
5. Nhập **Hiệu lực từ** (bắt buộc), **Hiệu lực đến** (nếu có), **Căn cứ** (văn bản pháp lý/quy định) → **Lưu**.
6. Phiên bản mới cùng đối tượng và cùng loại giấy tự đóng phiên bản trước.

**Kết thúc áp dụng:** bấm **Kết thúc áp dụng** trên dòng chưa có ngày kết thúc → chọn **Hiệu lực đến** → **Lưu** (chỉ được rút ngắn).

### Đánh giá điều kiện sử dụng (trong khung chi tiết thiết bị)

- **Đường dẫn:** Thiết bị → Thiết bị → **Chi tiết** → thẻ **Điều kiện sử dụng**
- **Quyền:** `EQC.Equipment.Evaluate` (Đánh giá điều kiện sử dụng).
- **Các bước:**
  1. Chọn **Khoảng sử dụng [bắt đầu, kết thúc)** (mặc định từ bây giờ đến 1 giờ sau).
  2. Bấm **Đánh giá điều kiện**.
  3. Đọc kết quả, khoảng đã đánh giá, **Đánh giá lúc** và danh sách **Lý do** (mỗi lý do ghi mã, loại giấy và khoảng thời gian không đáp ứng).
  4. Bảng bên dưới là nhật ký mọi lần đánh giá (kể cả lần tự động khi đặt lịch/bắt đầu dùng): Đánh giá lúc, Bắt đầu, Kết thúc, Kết quả, Lý do.

**Kết quả đánh giá:**

| Nhãn | Ý nghĩa | Được dùng thiết bị? |
| --- | --- | --- |
| Đủ điều kiện | Thiết bị đang hoạt động, hoạt động tốt, và giấy hợp lệ phủ trọn khoảng sử dụng | Có |
| Không đủ điều kiện | Máy hỏng/đang bảo trì/chưa phát hành, hoặc giấy thiếu, hết hạn, bị thu hồi, chưa xác minh, có khoảng trống | Không |
| Chưa xác định | Chưa cấu hình yêu cầu kiểm định cho thiết bị/nhóm trong khoảng đó | Không |

## Quy tắc cần nhớ

- Chỉ **Đủ điều kiện** mới cho phép đặt lịch/bắt đầu dùng; **Không đủ điều kiện** và **Chưa xác định** đều chặn. Kiểm tra lúc đặt lịch **và** lặp lại lúc bắt đầu dùng (FR-EQC-010, BR-EQC-06, SQ06).
- Yêu cầu đặt theo nhóm hoặc theo thiết bị; yêu cầu theo thiết bị **ghi đè** yêu cầu theo nhóm cùng loại giấy. Không có yêu cầu nào áp dụng → **Chưa xác định**, không coi là miễn (FR-EQC-001, D07 chốt 2026-11-11).
- Miễn giấy phải được cấu hình rõ bởi người có quyền `EQC.EquipmentRequirement.Exempt` (BR-EQC-01). Phiên bản yêu cầu nối tiếp nhau, không chồng khoảng (BR-EQC-01).
- Khoảng sử dụng tính **bao gồm** giờ bắt đầu, **không gồm** giờ kết thúc (BR-EQC-03).
- Giấy chỉ ghi ngày có hiệu lực từ 00:00 ngày bắt đầu đến hết ngày kết thúc theo giờ Việt Nam (D16 chốt 2026-11-11).
- Hợp các giấy hợp lệ phải **phủ trọn** khoảng sử dụng; giấy kỳ sau không lấp khoảng trống giữa hai kỳ; giấy có hiệu lực tương lai chỉ được tính từ ngày hiệu lực (BR-EQC-05). Kiểm định và hiệu chuẩn được xét độc lập (FR-EQC-002).
- Ngày hết hạn để trống **không** phải vô thời hạn; muốn không thời hạn phải đánh dấu **Không thời hạn**, và chỉ hợp lệ khi yêu cầu không bắt buộc có thời hạn (FR-EQC-005, BR-EQC-04).
- Giấy chưa có phạm vi thông số hoặc tệp bằng chứng thì không xác minh đạt được (FR-EQC-003, FR-EQC-006). Chỉ giấy **Đã xác minh + Chấp nhận** mới trình duyệt (FR-EQC-006).
- Gia hạn là hồ sơ mới liên kết kỳ trước, **không** kéo dài giấy cũ; đang gia hạn vẫn bị chặn nếu giấy cũ đã hết hạn (FR-EQC-007, FR-EQC-012).
- Thu hồi có hiệu lực ngay từ lần kiểm tra kế tiếp, kể cả lịch đã đặt trước đó (FR-EQC-008).
- Hệ thống gửi nhắc hạn trước ngày hết hiệu lực (mặc định 60/30/7 ngày). Nhắc hạn chỉ để chuẩn bị, không thay cho kiểm tra lúc sử dụng (FR-EQC-011, chốt 2026-11-11).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Ngày hết hiệu lực không được trước ngày bắt đầu hiệu lực (FR-EQC-004). | Nhập ngược ngày | Sửa lại ngày |
| Thiếu ngày/thời điểm bắt đầu hiệu lực theo cách chuẩn hóa đã chọn (D16). | Chọn "Theo thời điểm chính xác" nhưng chỉ nhập ngày (hoặc ngược lại) | Nhập đúng cặp trường của cách tính đã chọn |
| Hồ sơ không thời hạn không ghi ngày hết hiệu lực (BR-EQC-04). | Vừa đánh dấu Không thời hạn vừa có ngày hết hạn | Bỏ một trong hai |
| Thiếu ngày hết hiệu lực: ngày trống không được coi là vô thời hạn (FR-EQC-005, BR-EQC-04). | Bỏ trống ngày hết hạn | Nhập ngày hết hạn hoặc đánh dấu Không thời hạn |
| Giấy đã trình hoặc đã hiệu lực: nội dung dùng để phê duyệt được giữ nguyên (FR-EQC-007). | Sửa giấy không còn nháp | Lập kỳ mới (gia hạn) nếu cần thay đổi |
| Giấy chưa có phạm vi thông số hoặc tệp bằng chứng: không xác minh đạt được (FR-EQC-003, FR-EQC-006). | Thiếu phạm vi/tệp | Thêm phạm vi và gắn tệp rồi xác minh lại |
| Kết luận xác minh không hợp lệ: Verified phải kèm Accepted hoặc Not_Accepted… | Chọn "Đã xác minh" với kết luận "Chờ xử lý", hoặc "Cần bổ sung/Từ chối" với "Chấp nhận" | Chọn lại cặp xác minh – kết luận phù hợp |
| Giấy chưa được xác minh đạt và chấp nhận kết quả (FR-EQC-006). | Trình duyệt khi chưa xác minh đạt | Xác minh và chấp nhận trước |
| Hồ sơ kỳ trước phải cùng thiết bị và cùng loại kiểm định/hiệu chuẩn (FR-EQC-007). | Gia hạn sai thiết bị/loại | Lập kỳ mới từ đúng giấy cũ |
| Phiên bản tệp này đã gắn với giấy. | Gắn trùng tệp | Không cần gắn lại |
| Yêu cầu giấy phải áp cho đúng một nhóm thiết bị … hoặc một thiết bị … | Chọn cả hai hoặc không chọn | Chọn nhóm **hoặc** thiết bị |
| Phiên bản yêu cầu mới phải bắt đầu sau ngày bắt đầu của phiên bản mới nhất cùng loại (BR-EQC-01). | Hiệu lực từ quá sớm | Chọn ngày bắt đầu muộn hơn |
| Ngày kết thúc áp dụng phải sau ngày bắt đầu và chỉ được rút ngắn. | Ngày kết thúc không hợp lệ | Chọn ngày sau ngày bắt đầu, sớm hơn ngày kết thúc cũ |
| Thiết bị chưa đủ điều kiện sử dụng trong khoảng thời gian đề nghị (FR-EQC-010). | Kết quả Không đủ/Chưa xác định | Đọc từng lý do, bổ sung giấy hoặc yêu cầu, rồi đánh giá lại |
| Thời điểm kết thúc phải sau thời điểm bắt đầu (khoảng [đầu, cuối)). | Khoảng đánh giá sai | Chọn lại khoảng |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
