# 01. Tổ chức (ORG)

> **Dành cho:** Quản trị tổ chức, phòng Tổ chức cán bộ / Nhân sự. **Menu:** Tổ chức. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Tổ chức lưu khung cơ cấu của bệnh viện: các **chi nhánh** (cơ sở, địa điểm), các **đơn vị** (khoa, phòng, tổ) xếp thành cây có cấp trên – cấp dưới, và các **chức danh** (vị trí công việc) kèm định biên. Đây là dữ liệu gốc mà mọi phân hệ khác dùng lại: phân công nhân viên (HR), phạm vi dữ liệu khi phân quyền (IAM), bảng phân ca theo khoa (TIME), yêu cầu chứng chỉ theo vị trí (CER), kho, mua sắm, ngân sách… Vì vậy hãy khai báo Tổ chức trước khi nhập nhân viên. Không có thao tác xóa: đơn vị hay chức danh không dùng nữa thì chuyển **Ngừng sử dụng** để giữ lịch sử.

## Các màn hình

### Chi nhánh

![Danh sách chi nhánh](images/org-branches.jpg)

- **Đường dẫn:** Tổ chức → Chi nhánh
- **Quyền:** `ORG.Branch.Read` (Xem chi nhánh) để xem; `ORG.Branch.Create` (Tạo chi nhánh) để thêm; `ORG.Branch.Update` (Sửa chi nhánh) để sửa và đổi trạng thái.
- **Làm gì được:** tìm theo mã hoặc tên, lọc theo **Trạng thái**, thêm, sửa, **Ngừng sử dụng** / **Kích hoạt** lại chi nhánh. Bảng có các cột **Mã**, **Tên**, **Địa chỉ**, **Trạng thái**, **Thao tác**.
- **Các bước thêm chi nhánh:**
  1. Bấm **Thêm mới**.
  2. Nhập **Mã** (tối đa 50 ký tự, không trùng trong công ty), **Tên**, và **Địa chỉ** nếu có.
  3. Bấm **Lưu**. Chi nhánh mới ở trạng thái **Đang hoạt động**.
- **Các bước ngừng / dùng lại:** ở dòng chi nhánh bấm **Ngừng sử dụng** (hoặc **Kích hoạt**) → **Xác nhận**.
- **Người phụ trách (trưởng chi nhánh):** ở dòng chi nhánh bấm **Người phụ trách** → chọn nhân viên → **OK** (để trống = chưa có). Đây là người duyệt cấp **Trưởng chi nhánh** trong quy trình duyệt theo cấp (chương 19); quy trình đang chạy giữ người duyệt đã xác định.
- **Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Đang hoạt động | Được chọn khi khai báo đơn vị |
| Ngừng sử dụng | Giữ lịch sử, không dùng cho khai báo mới |

### Đơn vị

![Danh sách đơn vị](images/org-departments.jpg)

- **Đường dẫn:** Tổ chức → Đơn vị
- **Quyền:** `ORG.Department.Read` (Xem đơn vị) để xem danh sách và sơ đồ; `ORG.Department.Create` (Tạo đơn vị) để lập phương án đơn vị mới; `ORG.Department.Update` (Sửa đơn vị) để sửa, ngừng, kích hoạt; `ORG.Department.Submit` (Trình duyệt đơn vị) để trình phương án thành lập.
- **Làm gì được:** màn hình có hai thẻ:
  - **Danh sách** – lọc theo **Trạng thái** và **Chi nhánh**; cột **Mã**, **Tên**, **Chi nhánh**, **Đơn vị cấp trên**, **Hiệu lực từ**, **Hiệu lực đến**, **Trạng thái**.
  - **Sơ đồ tổ chức** – cây đơn vị; tích **Gồm cả đơn vị ngừng sử dụng** để xem cả đơn vị đã ngừng. Người có quyền sửa bấm vào một nút trên cây để mở biểu mẫu sửa.
- **Các bước thành lập đơn vị mới:**
  1. Bấm **Thêm mới**.
  2. Nhập **Mã**, **Tên**; chọn **Chi nhánh** và **Đơn vị cấp trên** (bỏ trống nếu là đơn vị cấp cao nhất).
  3. Chọn **Hiệu lực từ** (bắt buộc) và **Hiệu lực đến** (nếu có).
  4. Chọn **Trưởng phòng** (ô này chỉ dùng được khi bạn có quyền xem nhân viên – nếu không sẽ thấy gợi ý "Cần quyền xem nhân viên để chọn trưởng phòng.").
  5. Bấm **Lưu**. Đơn vị được tạo ở trạng thái **Nháp** (phương án chờ duyệt).
  6. Ở dòng đơn vị, bấm **Trình duyệt** → **Xác nhận**. Hệ thống báo "Đã trình duyệt…". Người duyệt nhận việc ở **Việc cần duyệt**.
  7. Khi quy trình được duyệt, đơn vị tự chuyển **Đang hoạt động**, áp dụng từ ngày **Hiệu lực từ**.
- **Sửa đơn vị:** bấm **Sửa** (hoặc bấm nút trên sơ đồ), đổi thông tin, **Lưu**. Đổi **Đơn vị cấp trên** sẽ bị chặn nếu tạo vòng lặp trong cây.
- **Ngừng / dùng lại:** chỉ đơn vị đã thành lập (không phải Nháp) mới có nút **Ngừng sử dụng** / **Kích hoạt**.
- **Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Nháp | Phương án thành lập, chưa duyệt – chưa dùng được cho phân công, phạm vi quyền, chức danh |
| Đang hoạt động | Đã duyệt thành lập, đang dùng |
| Ngừng sử dụng | Đã ngừng, vẫn giữ lịch sử |

### Chức danh

![Danh sách chức danh](images/org-positions.jpg)

- **Đường dẫn:** Tổ chức → Chức danh
- **Quyền:** `ORG.Position.Read` (Xem vị trí công việc) để xem; `ORG.Position.Create` (Tạo vị trí công việc) để thêm; `ORG.Position.Update` (Sửa vị trí công việc) để sửa và đổi trạng thái.
- **Làm gì được:** lọc theo **Trạng thái** và **Đơn vị**; cột **Mã**, **Tên**, **Đơn vị**, **Định biên**, **Trạng thái**.
- **Các bước thêm chức danh:**
  1. Bấm **Thêm mới** (nếu đang lọc một đơn vị, ô **Đơn vị** được điền sẵn).
  2. Chọn **Đơn vị** sở hữu chức danh (bắt buộc, phải là đơn vị đã duyệt thành lập).
  3. Nhập **Mã**, **Tên**, **Định biên** (số vị trí, mặc định 1) và **Mô tả** nếu cần.
  4. Bấm **Lưu**.
- **Ngừng / dùng lại:** bấm **Ngừng sử dụng** hoặc **Kích hoạt** ở dòng chức danh → **Xác nhận**.
- **Trạng thái:** **Đang hoạt động** / **Ngừng sử dụng** (như Chi nhánh).
- **Vai trò lãnh đạo** (chốt 2026-11-28): cột **Vai trò lãnh đạo** chọn **Trưởng**, **Phó** hoặc **Không** (quyền `ORG.Position.Update`; lưu ngay).
  - Ai đang giữ chức danh **Trưởng** trong một đơn vị (phân công chính hoặc kiêm nhiệm) là trưởng đơn vị. Người đó nhận các bước duyệt theo cấp của đơn vị.
  - **Phó** chỉ nhận bước duyệt khi trưởng **vắng**: không có trưởng, trưởng không có tài khoản hoạt động, hoặc trưởng có đơn nghỉ đã duyệt trong ngày trình. Một phó duyệt là xong bước.
  - Đơn vị chưa ai giữ chức danh Trưởng thì dùng **Người phụ trách** của đơn vị như trước.
  - Trưởng/phó tự trình hồ sơ của đơn vị mình thì hồ sơ được **duyệt luôn**, trừ bước có đánh dấu **Bắt buộc cả khi lãnh đạo trình** (xem Quản trị quy trình).
  - Đổi vai trò chỉ áp dụng cho hồ sơ trình sau đó.

## Quy tắc cần nhớ

- Mã chi nhánh, đơn vị, chức danh là duy nhất trong công ty; trùng mã bị từ chối (FR-ORG-001).
- Ngừng sử dụng không xóa dữ liệu; lịch sử và chứng từ cũ vẫn giữ tên đơn vị cũ (FR-ORG-001, AC11).
- Đơn vị không được là cấp trên của chính nó và không được tạo vòng lặp trong cây (BR-ORG-01).
- Đơn vị mới chỉ có hiệu lực sau khi được duyệt thành lập qua quy trình (FR-ORG-005, AC11). Phương án Nháp chưa dùng được cho phân công, phạm vi quyền hay chức danh.
- Nếu sửa phương án sau khi đã trình, kết quả duyệt cũ không được áp dụng – cần trình lại.
- Điều chuyển, sáp nhập, ngừng đơn vị hiện chưa qua quy trình duyệt – người có quyền sửa thao tác trực tiếp.
- Mỗi chức danh thuộc đúng một đơn vị và có định biên (FR-ORG-003, FR-ORG-004).
- Ngày hiệu lực tính theo khoảng **[Hiệu lực từ, Hiệu lực đến)**: ngày "đến" là ngày đầu tiên không còn hiệu lực.

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Mã '…' đã tồn tại trong công ty. | Mã bị trùng với bản ghi khác (kể cả bản đã ngừng) | Đặt mã khác |
| Đơn vị không thể là cấp trên của chính nó (BR-ORG-01). | Chọn chính đơn vị làm Đơn vị cấp trên | Chọn đơn vị khác |
| Thay đổi tạo vòng lặp trong cây đơn vị (BR-ORG-01). | Đơn vị cấp trên mới đang là cấp dưới của đơn vị này | Kiểm tra lại cây ở thẻ Sơ đồ tổ chức |
| Phương án thành lập đơn vị chỉ có hiệu lực sau khi được duyệt (FR-ORG-005); hãy trình duyệt. | Bấm Kích hoạt cho đơn vị đang Nháp | Dùng nút **Trình duyệt** |
| Đơn vị chưa được duyệt thành lập (FR-ORG-005). | Chọn đơn vị Nháp khi tạo chức danh, phân công… | Chờ duyệt xong rồi chọn lại |
| Đơn vị không ở trạng thái phương án chờ duyệt. | Trình duyệt đơn vị đã thành lập | Không cần trình |
| Ngày kết thúc phải sau ngày bắt đầu. | Hiệu lực đến ≤ Hiệu lực từ | Sửa lại ngày |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa trong lúc bạn đang sửa | Bấm **Lấy bản mới vào biểu mẫu**, xem lại rồi sửa lại và Lưu (chỉ dùng **Lưu đè bằng nội dung của tôi** khi chắc chắn) |
