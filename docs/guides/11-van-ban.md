# 11. Văn bản (DOC)

> **Dành cho:** văn thư, cán bộ soạn thảo văn bản, lãnh đạo ký/phát hành, mọi nhân viên nhận văn bản cần xử lý hoặc cần đọc. **Menu:** Văn bản. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Văn bản là **sổ văn bản điện tử** của bệnh viện: ghi nhận văn bản đến, văn bản đi và văn bản nội bộ, xếp theo **đơn vị quản lý** và **loại văn bản**. Mỗi văn bản luôn kèm **tệp gốc**; mỗi lần đổi tệp tạo một **phiên bản** mới, bản cũ vẫn xem lại được. Văn bản đi qua các bước **trình duyệt → ký → phát hành**, sau đó có thể **giao xử lý** cho nhân viên/đơn vị và **yêu cầu xác nhận đã đọc**. Khi đến hạn lưu, hệ thống tự chuyển văn bản sang **Lưu trữ**.

Menu gồm 4 mục: **Sổ văn bản**, **Việc văn bản của tôi**, **Loại văn bản**, **Báo cáo văn bản**.

## Các màn hình

### Sổ văn bản

![Sổ văn bản – cây đơn vị/loại bên trái, danh sách văn bản bên phải](images/doc-documents.jpg)

- **Đường dẫn:** Văn bản → Sổ văn bản
- **Quyền:** `DOC.Document.Read` (Xem văn bản) để xem; `DOC.Document.Create` (Tạo văn bản) để thêm; `DOC.Document.Update` (Soạn văn bản) để sửa thông tin, tải phiên bản, thêm liên kết; `DOC.Document.Submit` (Trình duyệt văn bản); `DOC.Document.Sign` (Ký văn bản); `DOC.Document.Publish` (Phát hành văn bản); `DOC.Document.Archive` (Thay thế / lưu trữ văn bản); `DOC.Document.Download` (Tải tệp văn bản); `DOC.DocumentAssignment.Manage` (Giao xử lý văn bản); `DOC.ReadRequirement.Manage` (Yêu cầu xác nhận đã đọc).
- **Làm gì được:**
  - Bên trái là khung **Sổ văn bản** với hai thẻ **Theo đơn vị** và **Theo loại**; mỗi dòng có số văn bản trong phạm vi bạn được xem. Ngoài **Tất cả văn bản** còn có thể xuất hiện **Chưa phân loại** (văn bản cũ hoặc do phân hệ khác tạo, chưa có đơn vị/loại) và **Đến hạn lưu trữ**.
  - Bên phải là danh sách với các cột **Số, ký hiệu**, **Ngày văn bản**, **Tên / tiêu đề / Trích yếu**, **Loại văn bản**, **Đơn vị quản lý**, **Hướng**, **Trạng thái**. Văn bản đang có việc giao chưa xong hiện dòng chữ cam "… việc đang xử lý".
  - Lọc bằng ô **Tìm kiếm** (mã, số, tên, trích yếu, nơi gửi/nhận), **Hướng** (Văn bản đến / Văn bản đi / Nội bộ), **Độ khẩn** (Thường / Khẩn / Hỏa tốc), **Trạng thái**, khoảng **Ngày văn bản**. Bấm nút tải lại để cập nhật số liệu.
  - Bấm vào một dòng để mở **chi tiết văn bản**.

**Các bước – Thêm văn bản kèm tệp**

1. Bấm **Thêm văn bản** (góc trên bên phải).
2. Kéo thả hoặc bấm vào ô **Tệp văn bản** để chọn tệp (PDF, DOCX, XLSX, PNG, JPG; tối đa 25 MB). Bắt buộc có tệp.
3. Nhập **Tên / tiêu đề**. Ô **Mã** có thể để trống – hệ thống tự cấp dạng VB-ngày-số thứ tự. Ô **Độ mật** mặc định "Thường".
4. Chọn **Hướng**: Văn bản đi / Văn bản đến / Nội bộ, và **Độ khẩn**.
5. Chọn **Loại văn bản** và **Đơn vị quản lý** (đơn vị phải thuộc phạm vi của bạn).
6. Nhập **Số, ký hiệu** (vd `12/QĐ-BV`) và **Ngày văn bản** – chỉ với loại **Nhập tay** (hoặc văn bản đến). Loại **Tự động theo mẫu** hiện ô số mờ "Cấp tự động khi phát hành"; loại **Không đánh số** không có số:
   - Văn bản đến: bắt buộc số, ngày văn bản và **Nơi gửi**; có thể nhập thêm **Ngày đến** (không được trước ngày văn bản).
   - Văn bản đi: có thể ghi số sau, nhưng phải có số và ngày **trước khi phát hành**. Có số thì phải có ngày.
7. Nhập **Trích yếu** (nếu có) rồi bấm **Lưu**. Hệ thống báo "Đã thêm văn bản kèm tệp." và mở ngay chi tiết văn bản.

> Nếu chưa có loại văn bản nào, màn hình cảnh báo: người có quyền "Quản lý loại văn bản" cần khai báo danh mục trước (xem mục **Loại văn bản**).

#### Chi tiết văn bản

Khung chi tiết gồm phần thông tin sổ văn bản (số, ngày, loại, đơn vị, hướng, độ khẩn, nơi gửi/nhận, **Hạn lưu** – hoặc "Vĩnh viễn"), thông tin chung (mã, trạng thái, độ mật) và các nút thao tác theo trạng thái. Bên dưới có 4 thẻ:

| Thẻ | Nội dung |
| --- | --- |
| **Phiên bản tệp** | Danh sách phiên bản: Phiên bản, Tên tệp, Dung lượng, Hiệu lực từ/đến, SHA-256, nút **Tải về**. Khi văn bản còn **Nháp** có thêm ô chọn tệp + **Tải lên phiên bản**. |
| **Liên kết hồ sơ** | Gắn văn bản với hồ sơ nghiệp vụ khác (chọn **Loại hồ sơ nguồn**, rồi tìm và chọn hồ sơ theo mã/tên; nhập **Chính sách truy cập**). Chỉ thêm được khi còn **Nháp**. |
| **Giao xử lý** | Giao văn bản cho nhân viên hoặc đơn vị, theo dõi hạn và kết quả. |
| **Yêu cầu đọc** | Yêu cầu nhân viên/đơn vị xác nhận đã đọc, xem tiến độ từng người. |

- **Sửa thông tin văn bản**: bấm nút cùng tên ở phần thông tin sổ. Trước khi phát hành vẫn sửa được; **sau khi duyệt** chỉ sửa được số, ngày, nơi gửi/nhận, độ khẩn, trích yếu (loại và đơn vị đã khóa). Văn bản đã phát hành thì không sửa.
- **Phân loại văn bản**: với văn bản **Chưa phân loại**, bấm nút này để bổ sung đơn vị quản lý và loại.

**Các bước – Trình duyệt, ký, phát hành**

1. Mở văn bản đang **Nháp**, kiểm tra đã có ít nhất một phiên bản tệp.
2. Bấm **Trình duyệt** → xác nhận. Hồ sơ được chuyển vào quy trình duyệt; người duyệt thấy trong **Việc cần duyệt**. Dòng **Quy trình duyệt** trong chi tiết cho biết văn bản **đang chờ ai** (bước n/N); duyệt theo cấp thì cấp dưới duyệt xong mới tới cấp trên.
3. Khi quy trình duyệt xong, văn bản chuyển sang **Đã duyệt**.
4. Nếu văn bản cần chữ ký: người có quyền ký bấm **Ghi nhận đã ký** → trạng thái **Đã ký**. Văn bản không cần ký có thể phát hành thẳng từ **Đã duyệt**.

**Rút gọn theo cấu hình** (Cấu hình hệ thống → Trình duyệt & trình ký; Quy trình duyệt → Chế độ duyệt):

| Cấu hình | Luồng văn bản |
| --- | --- |
| Duyệt bật, **Trình ký văn bản = Optional** (mặc định) | Như trên: Trình duyệt → Đã duyệt → (Ghi nhận đã ký / Ký số tùy chọn) → Phát hành. |
| Trình ký = **Required** | Phải **Đã ký** (ghi nhận hoặc ký số) mới **Phát hành** được. |
| Trình ký = **Off** | Không có nút Ghi nhận đã ký, Ký số; Đã duyệt → Phát hành. |
| Chế độ duyệt Văn bản = **Tắt duyệt** | Nút **Xác nhận** thay cho Trình duyệt; văn bản thành **Đã duyệt** ngay. |
| Tắt duyệt **và** Trình ký = Off | Một nút **Phát hành** ngay từ Nháp (hệ thống tự ghi bước duyệt và phát hành). |
5. Bấm **Phát hành** → **Đã phát hành**. Văn bản đi phải có số và ngày văn bản trước bước này.

**Các bước – Ký số VNPT SmartCA** (khi quản trị đã bật ở Cấu hình hệ thống → Ký số VNPT SmartCA)

1. Văn bản phải **Đã duyệt** (hoặc **Đã ký** ghi nhận tay), chưa phát hành, và phiên bản mới nhất là **tệp PDF**. Tệp Word phải chuyển sang PDF và tải lên khi văn bản còn nháp.
2. Người có quyền ký bấm **Ký số SmartCA**; từ 2026-12-06 **số định danh SmartCA được điền sẵn bằng số CCCD trên hồ sơ nhân viên của chính người ký
   và không sửa được** (chỉ ký bằng chứng thư của mình; tài khoản không gắn nhân viên có CCCD thì không ký được) – trước đây nhập **số định danh SmartCA** của mình (số CCCD/CMND/hộ chiếu đã đăng ký VNPT SmartCA) → **Gửi yêu cầu ký**. EMS chỉ dùng số này trong lượt ký, không lưu lại.
3. Màn hình hiện **mã giao dịch** (vd `EMS-7KQ2MD`). Mở app **VNPT SmartCA** trên điện thoại, kiểm tra đúng mã đó rồi **xác nhận**. Giao dịch hết hạn sau khoảng 5 phút.
4. Ký xong: bản đã ký (có khung "Ký bởi … – Ngày ký …" ở góc dưới bên phải trang cuối) được lưu thành **phiên bản mới** `…-da-ky-so.pdf`; bản gốc vẫn giữ nguyên. Trạng thái quy trình **không đổi** – văn bản có thêm dòng **Ký số** (Chờ xác nhận trên app / Đã ký số / Người ký từ chối / Hết hạn xác nhận / Lỗi ký số).
5. Tiếp tục **Phát hành** như bình thường; bản phát hành hiện hành là phiên bản đã ký.

Trình đọc PDF (Adobe, Foxit…) kiểm được chữ ký số ở bảng **Chữ ký/Signatures**.
6. Khi có văn bản mới thay thế: bấm **Đánh dấu bị thay thế** (→ **Đã thay thế**). Khi hết dùng: bấm **Lưu trữ**.

**Các bước – Giao xử lý**

1. Trong thẻ **Giao xử lý**, bấm **Giao xử lý**.
2. Chọn **Giao cho**: **Nhân viên** hoặc **Đơn vị**, rồi chọn người/đơn vị.
3. Nhập **Nội dung, ý kiến chỉ đạo**, chọn **Hạn** (không được trước hôm nay) → **Lưu**. Người được giao nhận thông báo.
4. Người giao có thể **Hủy việc** (bắt buộc nhập **Lý do**) khi việc còn **Đang xử lý**.

**Các bước – Yêu cầu xác nhận đã đọc**

1. Chỉ làm được với văn bản **Đã phát hành** (nếu chưa, màn hình báo "Chỉ yêu cầu đọc văn bản đã phát hành.").
2. Trong thẻ **Yêu cầu đọc**, bấm **Yêu cầu xác nhận đã đọc**.
3. Chọn **Nhân viên** và/hoặc **Đơn vị** (mọi người có phân công chính tại đơn vị), chọn **Hạn** nếu cần → **Lưu**.
4. Theo dõi thanh **tiến độ** (đã đọc/tổng số) và danh sách từng người: thời điểm đã đọc hoặc "Chưa đọc".

- **Trạng thái văn bản:**

| Trạng thái | Ý nghĩa |
| --- | --- |
| **Nháp** | Đang soạn; sửa được thông tin, tải phiên bản, thêm liên kết; có thể trình duyệt. |
| **Đã duyệt** | Quy trình duyệt đã xong; chờ ký hoặc phát hành. |
| **Đã ký** | Đã ghi nhận chữ ký; chờ phát hành. |
| **Đã phát hành** | Có hiệu lực, giao xử lý và yêu cầu đọc được. |
| **Đã thay thế** | Bị văn bản khác thay thế; vẫn xem được, có thể chuyển lưu trữ. |
| **Lưu trữ** | Hết hiệu lực/đã đến hạn lưu; chỉ xem. |

- **Trạng thái việc giao xử lý:** **Đang xử lý** (có thể kèm nhãn đỏ **Quá hạn**), **Hoàn thành**, **Đã hủy**.

### Việc văn bản của tôi

![Việc văn bản của tôi](images/doc-my.jpg)

- **Đường dẫn:** Văn bản → Việc văn bản của tôi
- **Quyền:** `DOC.Document.Read` (Xem văn bản) để thấy mục trên menu.
- **Làm gì được:** xem hai thẻ
  - **Được giao xử lý**: văn bản giao cho bạn hoặc đơn vị của bạn (số trên thẻ là số việc đang xử lý). Bấm tên văn bản để mở chi tiết.
  - **Cần đọc và xác nhận**: văn bản bạn được yêu cầu đọc, kèm phiên bản và hạn.

**Các bước – Báo kết quả xử lý**

1. Ở thẻ **Được giao xử lý**, tìm việc còn **Đang xử lý**.
2. Bấm **Báo kết quả**, nhập **Kết quả** → **Lưu**. Việc chuyển **Hoàn thành**, ghi tên người báo và thời điểm.

**Các bước – Xác nhận đã đọc**

1. Ở thẻ **Cần đọc và xác nhận**, bấm tên văn bản để mở và đọc tệp.
2. Bấm **Tôi đã đọc**. Hệ thống báo "Đã xác nhận đã đọc."

> Lưu ý: xác nhận gắn với **đúng phiên bản**. Đọc bản cũ không tính cho bản mới.

### Loại văn bản

![Danh mục loại văn bản](images/doc-types.jpg)

- **Đường dẫn:** Văn bản → Loại văn bản
- **Quyền:** `DOC.Document.Read` (Xem văn bản) để xem; `DOC.DocumentType.Manage` (Quản lý loại văn bản) để thêm, sửa, ngừng.
- **Làm gì được:** khai báo danh mục loại với các cột **Mã loại**, **Ký hiệu**, **Tên loại**, **Cách đánh số**, **Duyệt**, **Thời hạn lưu (năm)**, **Trạng thái**; cấu hình **Nơi đính kèm** ở bảng thứ hai.

**Các bước – Thêm loại văn bản**

1. Bấm **Thêm loại**.
2. Nhập **Mã loại** (không đổi được sau khi tạo), **Tên loại**, **Ký hiệu** (dùng trong số văn bản, vd QĐ, CV, TTr).
3. Nhập **Thời hạn lưu (năm)** từ 1 đến 100; để trống nếu lưu vĩnh viễn. Hạn lưu = ngày văn bản + số năm.
4. Chọn **Cách đánh số**:
   - **Nhập tay** (mặc định): người soạn nhập số như trước.
   - **Tự động theo mẫu**: chọn **Đơn vị ban hành** rồi nhập **Mẫu số**.
     - Đơn vị ban hành: **Bệnh viện** (quyết định, công văn của viện), **Một phòng/khoa cố định** (vd thông báo chỉ Phòng TCCB ban hành) hoặc **Theo đơn vị của văn bản** (biên bản do từng khoa tự ban hành).
     - Mẫu ghép từ `{so}` (số thứ tự, bắt buộc), `{nam}`, `{thang}`, `{ky_hieu}` (ký hiệu loại), `{co_quan}` (ký hiệu đơn vị ban hành), `{don_vi_soan}` (mã đơn vị quản lý văn bản – tùy chọn). Ví dụ `{so}/{ky_hieu}-{co_quan}` → `12/QĐ-BVHN`; ô **Ví dụ** hiện ngay bên dưới.
     - Với Bệnh viện, `{co_quan}` lấy từ **Cấu hình hệ thống → Văn bản báo cáo → Chữ viết tắt trong ký hiệu** (vd BVHN) – khai trước khi phát hành. Với phòng/khoa, `{co_quan}` là mã đơn vị ở Tổ chức.
     - Quyết định cho nhân viên Khoa Cấp cứu do bệnh viện ban hành vẫn mang `-BVHN`; khoa của nhân viên chỉ để xếp văn bản và giới hạn người xem.
     - Số tăng dần theo **sổ của đơn vị ban hành trong năm, dùng chung mọi loại** (vd QĐ số 1, CV số 2), văn bản đi và nội bộ chung một dãy, về 1 mỗi năm và **chỉ cấp lúc phát hành**, nên văn bản nháp bị bỏ không làm hở số. Văn bản đến vẫn nhập số gốc tay.
   - **Không đánh số**: dùng cho biểu mẫu, bằng chứng không cần số.
5. Chọn **Duyệt**: **Theo cấu hình chung** (như cấu hình duyệt văn bản ở Quản trị), **Luôn duyệt**, hoặc **Không duyệt** (trình là được duyệt và phát hành ngay). Nếu quản trị đã tắt duyệt toàn hệ thống thì không loại nào phải duyệt.
6. Bấm **Lưu**. Muốn ngừng dùng một loại, gạt công tắc ở cuối dòng (không xóa loại). Đổi mẫu số không làm đổi số của văn bản đã phát hành.

**Các bước – Cấu hình nơi đính kèm**

Nơi đính kèm là ô **Văn bản** trong các biểu mẫu nghiệp vụ (hợp đồng, quyết định nhân sự, bằng cấp chứng chỉ, bằng chứng thử việc/thôi việc, đào tạo, báo giá, hợp đồng mua sắm, nghiệm thu, kiểm kê, mốc dự án).

1. Ở bảng **Nơi đính kèm**, bấm **Thêm nơi đính kèm**.
2. Chọn **Nơi đính kèm**, **Loại văn bản mặc định**, **Hướng** và nhập **Mẫu tên**, vd `Chứng chỉ – {ma_nv} {ten_nv}` (dùng được `{ma_nv}`, `{ten_nv}`, `{ma_ho_so}`, `{ngay}`).
3. Bấm **Lưu**. Từ giờ, bấm **Tải tệp mới** ở nơi đó chỉ cần chọn tệp – xem mục *Tải tệp đính kèm* bên dưới. Gạt công tắc để ngừng; nơi ngừng hoặc chưa cấu hình dùng lại hộp thêm văn bản đầy đủ.

### Tải tệp đính kèm từ biểu mẫu nghiệp vụ

1. Trong biểu mẫu (vd thêm chứng chỉ), bấm **Tải tệp mới** cạnh ô **Văn bản**.
2. Hộp **Tải tệp đính kèm** cho biết loại văn bản, hướng và cách đánh số sẽ dùng. Chọn tệp; **Tên / tiêu đề** gợi ý sẵn theo mẫu tên (để trống là dùng gợi ý). Mục **Thông tin khác** (thu gọn) cho nhập ngày văn bản, trích yếu, và số nếu loại là Nhập tay.
3. Bấm **Lưu**. Hệ thống lưu văn bản vào Sổ văn bản (đơn vị quản lý = đơn vị chính của nhân viên của hồ sơ, không có thì đơn vị của bạn), tự trình duyệt và chọn luôn vào ô:
   - **Không cần duyệt** → "Đã lưu và phát hành văn bản 12/CC-KCC." (có số nếu loại tự động).
   - **Cần duyệt** → "Đã lưu và trình duyệt văn bản…"; duyệt xong văn bản tự phát hành và được cấp số.
   - **Trình ký bắt buộc** → văn bản dừng ở Đã duyệt chờ ký số.
   - Loại Nhập tay mà văn bản đi chưa có số → văn bản dừng ở Đã duyệt; nhập số ở Sổ văn bản rồi phát hành.

Bạn chỉ cần quyền `DOC.Document.Create` (Tạo văn bản); việc trình và phát hành do hệ thống làm theo cấu hình.

- **Trạng thái:** **Đang hoạt động**, **Ngừng sử dụng** (không chọn được khi thêm văn bản mới).

### Tải tệp đính kèm trên app

Người có quyền tạo văn bản chụp giấy tờ bằng app điện thoại (Cá nhân → **Tải tệp đính kèm**): chọn nơi đính kèm, nhân viên của hồ sơ, chụp trang giấy rồi lưu.
Văn bản được tạo, trình duyệt và đánh số y như khi tải trên web; xem chương 20.

### Báo cáo văn bản

![Báo cáo văn bản](images/doc-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Văn bản
- **Quyền:** `DOC.Report.Read` (Xem báo cáo văn bản).
- **Làm gì được:** chọn khoảng ngày (mặc định từ đầu năm đến hôm nay) và đơn vị. Báo cáo hiện **Tổng văn bản** (kèm số chưa phân loại), số **Đến hạn lưu trữ**, tiến độ **Giao xử lý** (số hoàn thành, số đúng hạn, số quá hạn), **Xác nhận đã đọc** (số người đã đọc/số người phải đọc), và các bảng đếm theo đơn vị, loại, hướng, trạng thái, độ khẩn.
- Văn bản được tính theo **ngày văn bản** trong kỳ; văn bản chưa có ngày thì tính theo ngày tạo.

## Quy tắc cần nhớ

- Chỉ văn bản **Nháp** mới được sửa, thêm phiên bản và liên kết. Sau khi trình duyệt, nội dung và tệp đã duyệt được giữ nguyên; muốn đổi phải làm **văn bản thay thế** (BR-DOC-01, FR-DOC-002).
- Phải có ít nhất **một phiên bản tệp** mới trình duyệt được (AC08).
- Nếu văn bản bị sửa sau khi đã duyệt, hệ thống không chuyển sang **Đã duyệt** – cần **trình lại**.
- Duyệt, ký và phát hành là **các bước riêng**; ký là tùy chọn (AC08, BR-WF-02).
- **Số, ký hiệu** không trùng trong sổ (loại × hướng) của cùng năm (năm lấy theo ngày văn bản) (FR-DOC-001). Loại **Nhập tay** do người soạn nhập; loại **Tự động theo mẫu** do hệ thống cấp lúc phát hành, liên tiếp và không trùng kể cả khi nhiều người phát hành cùng lúc (TN-12).
- Văn bản đến cần số, ngày văn bản và nơi gửi; văn bản đi cần số và ngày văn bản trước khi phát hành.
- Tại một thời điểm chỉ có **một phiên bản hiện hành** – phiên bản số lớn nhất đang trong khoảng hiệu lực (FR-DOC-004).
- Hệ thống kiểm tra mã toàn vẹn SHA-256 khi tải tệp; nếu tệp trong kho bị lệch, việc tải bị chặn (FR-DOC-005).
- Xác nhận đã đọc chỉ áp dụng cho văn bản **đang phát hành** và tính theo **đúng phiên bản** (FR-DOC-008).
- **Tự lưu trữ khi hết hạn lưu:** văn bản đến hạn lưu được hệ thống tự chuyển **Lưu trữ** (kể cả văn bản đến chưa từng phát hành) và báo cho đơn vị quản lý. Loại lưu vĩnh viễn còn hiệu lực tới khi được đánh dấu hết hiệu lực (FR-DOC-007).
- Bạn chỉ xem được văn bản liên kết với hồ sơ nghiệp vụ mà bạn có quyền (FR-DOC-006).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Văn bản không còn ở trạng thái nháp: nội dung, tệp và liên kết đã dùng để duyệt được giữ nguyên… | Sửa/tải phiên bản/thêm liên kết khi văn bản đã trình hoặc đã duyệt. | Tạo văn bản mới thay thế; sau khi phát hành bản mới, đánh dấu bản cũ **bị thay thế**. |
| Văn bản chưa có phiên bản tệp nào để trình duyệt (AC08). | Trình duyệt khi chưa có tệp. | Tải lên phiên bản tệp rồi trình lại. |
| Số văn bản đã có trong sổ của loại này năm nay. | Trùng số trong cùng loại, cùng hướng, cùng năm. | Kiểm tra lại số, ký hiệu. |
| Văn bản đến cần số, ngày văn bản và nơi gửi. | Thiếu thông tin bắt buộc của văn bản đến. | Bổ sung đủ ba trường. |
| Văn bản đi cần số và ngày văn bản trước khi phát hành. | Phát hành văn bản đi chưa có số/ngày (loại Nhập tay). | Bấm **Sửa thông tin văn bản**, nhập số và ngày, rồi phát hành; hoặc đổi loại sang đánh số tự động. |
| Mẫu số phải có {so} và chỉ dùng {so}, {nam}, {thang}, {ky_hieu}, {co_quan}, {don_vi_soan}. | Mẫu số thiếu `{so}` hoặc có ký hiệu lạ (kể cả `{don_vi}` cũ). | Sửa mẫu, vd `{so}/{ky_hieu}-{co_quan}`. |
| Chưa khai ký hiệu cơ quan… | Loại do bệnh viện ban hành, mẫu có `{co_quan}` nhưng chưa khai "Chữ viết tắt trong ký hiệu". | Quản trị khai ở Cấu hình hệ thống → Văn bản báo cáo, rồi phát hành lại. |
| Nơi đính kèm này đã có cấu hình. | Thêm lần hai cùng một nơi đính kèm. | Sửa dòng đã có ở bảng Nơi đính kèm. |
| Có số văn bản thì cần ngày văn bản (để xác định năm của sổ). | Nhập số nhưng bỏ trống ngày. | Nhập ngày văn bản. |
| Chỉ ký số văn bản đã duyệt và chưa phát hành. | Bấm Ký số SmartCA khi văn bản còn nháp hoặc đã phát hành. | Trình duyệt xong rồi ký; văn bản đã phát hành muốn ký phải làm văn bản thay thế. |
| Phiên bản mới nhất không phải PDF… | Tệp văn bản là Word/ảnh. | Chuyển sang PDF, tải lên khi văn bản còn nháp. |
| Không tìm thấy chứng thư số SmartCA còn hiệu lực cho số định danh đã nhập. | Nhập sai số, chưa kích hoạt SmartCA, hoặc chứng thư hết hạn/thu hồi. | Kiểm tra số định danh và tài khoản trên app VNPT SmartCA. |
| Hết hạn xác nhận / Người ký từ chối | Không xác nhận trong khoảng 5 phút hoặc bấm từ chối trên app. | Bấm **Ký số SmartCA** lại. |
| Đang có một lượt ký số chờ xác nhận cho hồ sơ này | Đã gửi một lượt chưa kết thúc. | Xác nhận trên app hoặc chờ lượt đó hết hạn. |
| Ngày đến không được trước ngày văn bản. | Ngày đến sai. | Sửa lại ngày đến. |
| Loại tệp không được phép / Tệp vượt dung lượng cho phép. | Tệp sai định dạng hoặc quá 25 MB. | Dùng PDF, DOCX, XLSX, PNG, JPG; nén hoặc tách tệp. |
| Loại văn bản đã ngừng sử dụng. | Chọn loại đã bị ngừng. | Chọn loại khác hoặc nhờ người quản lý danh mục kích hoạt lại. |
| Đơn vị quản lý phải thuộc phạm vi của bạn. | Chọn đơn vị ngoài phạm vi dữ liệu của bạn. | Chọn đơn vị của mình hoặc nhờ người có phạm vi phù hợp. |
| Chỉ yêu cầu đọc văn bản đã phát hành. / Chỉ xác nhận đã đọc văn bản đang phát hành (AC08). | Văn bản chưa phát hành hoặc đã thay thế/lưu trữ. | Phát hành trước; với bản đã thay thế, đọc bản mới. |
| Hạn không được trước hôm nay. | Chọn hạn giao xử lý trong quá khứ. | Chọn hạn từ hôm nay trở đi. |
| Chỉ người hoặc đơn vị được giao mới báo kết quả. | Báo kết quả việc không giao cho bạn. | Để người được giao báo kết quả. |
| Việc giao xử lý đã hoàn thành hoặc đã hủy. | Thao tác trên việc đã đóng. | Bấm tải lại để xem trạng thái mới. |
| Tệp trong kho không khớp checksum đã lưu; đã chặn tải… | Tệp lưu trữ bị hỏng/bị thay đổi. | Báo bộ phận CNTT kiểm tra kho tệp. |
| Hồ sơ đã được người khác thay đổi. Hãy tải lại và so sánh trước khi lưu. | Dữ liệu đã bị người khác sửa trong lúc bạn đang thao tác. | Tải lại rồi sửa lại. Ở biểu mẫu sửa, bạn có thể chọn **Lấy bản mới vào biểu mẫu** hoặc **Lưu đè bằng nội dung của tôi**. |
| Bạn không có quyền thực hiện thao tác này. | Vai trò thiếu quyền tương ứng. | Liên hệ quản trị để được cấp quyền. |
