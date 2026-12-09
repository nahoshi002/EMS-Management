# 02. Tài khoản và phân quyền (IAM)

> **Dành cho:** Quản trị hệ thống, người được giao cấp quyền. **Menu:** Phân quyền. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ IAM quản lý **tài khoản đăng nhập** và **ai được làm gì, trên dữ liệu nào**. Mỗi tài khoản được gán một hoặc nhiều **vai trò**; mỗi vai trò là một tập **quyền** (xem, tạo, sửa, trình, duyệt…). Khi gán vai trò cho người dùng, bạn chọn thêm **phạm vi dữ liệu** (toàn công ty, theo đơn vị, chỉ bản thân) và thời hạn hiệu lực. Khóa tài khoản sẽ thu hồi phiên đăng nhập ngay nhưng không xóa hồ sơ nhân viên hay lịch sử. Ủy quyền duyệt (khi đi vắng) nằm ở menu **Quy trình & hệ thống → Ủy quyền**, xem chương SYS.

## Các màn hình

### Tài khoản

![Danh sách tài khoản](images/iam-users.jpg)

- **Đường dẫn:** Phân quyền → Tài khoản
- **Quyền:** `IAM.User.Read` (Xem tài khoản) để xem; `IAM.User.Create` (Tạo tài khoản); `IAM.User.Update` (Sửa tài khoản); `IAM.User.Lock` (Khóa / mở khóa tài khoản – quyền nhạy cảm); `IAM.User.ResetPassword` (Cấp mật khẩu tạm – nhạy cảm); `IAM.UserRole.Read` (Xem phân quyền người dùng) để mở **Vai trò được gán**; `IAM.UserRole.Assign` (Gán vai trò cho người dùng – nhạy cảm) để gán/kết thúc vai trò.
- **Làm gì được:** tìm, lọc theo **Trạng thái** và **Loại tài khoản** (Nhân viên, Đối tác, Dịch vụ); cột **Tên đăng nhập**, **Loại tài khoản**, **Nhân viên**, **Trạng thái**.
- **Các bước tạo tài khoản nhân viên** (chốt 2026-12-10, cần cả `IAM.User.Create` và `IAM.User.ResetPassword`):
  1. Bấm **Thêm mới** → hộp **Tạo tài khoản nhân viên**.
  2. Chọn **Nhân viên** (bắt buộc): gõ ít nhất 2 ký tự của mã hoặc họ tên. Ô này chỉ cần quyền tạo tài khoản, không cần quyền xem hồ sơ nhân viên – kết quả chỉ có mã và họ tên (Quản trị kỹ thuật vẫn không xem được hồ sơ, lương – AC12); nhân viên đã nghỉ không hiện. Mỗi nhân viên chỉ có một tài khoản đang hoạt động: người đã có tài khoản hiện mờ kèm "(đã có tài khoản)", không chọn được.
  3. Nhập **Tên đăng nhập** (không trùng trong công ty).
  4. Chọn **Mật khẩu ban đầu**:
     - **Hệ thống tạo mật khẩu tạm** – mật khẩu ngẫu nhiên 12 ký tự, đạt chính sách;
     - **Tự nhập mật khẩu** – nhập hai lần; phải đạt chính sách: tối thiểu 8 ký tự, có chữ hoa, có ký tự đặc biệt, **không chứa tên đăng nhập**. Máy chủ kiểm lại.
  5. Bấm **Lưu**. Mật khẩu tạm **chỉ hiện một lần** (có nút chép) – trao trực tiếp cho người dùng. Danh sách tự lọc tới tài khoản vừa tạo.
  6. Gán vai trò (xem dưới). Người dùng **buộc đổi mật khẩu** ở lần đăng nhập đầu. Nhật ký ghi việc tạo và cách đặt mật khẩu, không ghi mật khẩu.
- **Tài khoản dịch vụ / đối tác:** bấm nút **Tài khoản dịch vụ / đối tác** ở thanh công cụ, nhập **Tên đăng nhập**, **Loại tài khoản**, **Định danh SSO (subject)** (để trống nếu chưa nối AD – KT-01 phần 2), rồi **Cấp mật khẩu tạm** nếu cần.
- **Các bước khóa tài khoản:** bấm **Khóa** → nhập **Lý do khóa** (bắt buộc) → **Khóa**. Người dùng bị đăng xuất ngay. Mở lại bằng **Mở khóa** → **Xác nhận**. Mở khóa cũng xóa trạng thái khóa do nhập sai mật khẩu (kể cả khóa vĩnh viễn sau cảnh báo), người dùng thử lại từ đầu.
- **Cấp mật khẩu tạm** (KT-01, chốt 2026-11-22): bấm **Cấp mật khẩu tạm** → **Xác nhận**. Hệ thống sinh mật khẩu ngẫu nhiên đạt chính sách và
  **chỉ hiện một lần** (có nút chép) – trao trực tiếp cho người dùng, không gửi qua chat/email công khai. Mật khẩu cũ hết hiệu lực, trạng thái
  tạm khóa do nhập sai được xóa; người dùng **buộc đổi mật khẩu** ở lần đăng nhập kế tiếp. Dùng khi tạo tài khoản mới hoặc khi người dùng quên mật khẩu.
- **Trạng thái:**

| Nhãn | Ý nghĩa |
| --- | --- |
| Đang hoạt động | Đăng nhập và dùng quyền bình thường |
| Đã khóa | Không đăng nhập được; mọi phiên cũ bị thu hồi |

#### Gán vai trò cho người dùng

1. Ở dòng tài khoản, bấm **Vai trò được gán**. Cửa sổ bên phải liệt kê **Vai trò**, **Phạm vi**, **Đối tượng phạm vi**, **Hiệu lực từ**, **Hiệu lực đến**, **Trạng thái** (**Đang hiệu lực** / **Kết thúc**). Tích **Gồm cả vai trò đã kết thúc** để xem lịch sử.
2. Bấm **Gán vai trò**, chọn **Vai trò** (chỉ vai trò đang hoạt động).
3. Chọn **Phạm vi**:
   - **Toàn công ty** – thấy dữ liệu cả bệnh viện;
   - **Theo đơn vị** – chọn thêm **Đối tượng phạm vi** là đơn vị;
   - **Bản thân** – chỉ dữ liệu của chính người đó.

   Phạm vi **Hồ sơ được giao** đã ẩn khỏi danh sách (chốt 2026-11-22); vai trò gán từ trước với phạm vi này vẫn hiện đúng nhãn.
4. Chọn **Hiệu lực từ** (mặc định bây giờ) và **Hiệu lực đến** nếu là phân quyền tạm thời → **OK**.
5. Muốn thu hồi: bấm **Kết thúc** ở dòng vai trò → **Xác nhận**. Dòng cũ vẫn được giữ làm lịch sử.

#### Xem quyền hiệu lực

Trong cửa sổ **Vai trò được gán**, bấm **Quyền hiệu lực** để xem người dùng hiện làm được gì, nhóm theo phân hệ. Mỗi quyền ghi **Phạm vi thực** và **Từ vai trò** nào. Có ô tìm theo tên, mô tả hoặc mã quyền. Nhãn đỏ **Nhạy cảm** và nhãn vàng **Chỉ khi phạm vi toàn công ty** giải thích ở phần Quy tắc.

### Vai trò

![Danh sách vai trò](images/iam-roles.jpg)

- **Đường dẫn:** Phân quyền → Vai trò
- **Quyền:** `IAM.Role.Read` (Xem vai trò) để xem; `IAM.Role.Create` (Tạo vai trò – nhạy cảm); `IAM.Role.Update` (Sửa vai trò và tập quyền – nhạy cảm); `IAM.Permission.Read` (Xem danh mục quyền) để nạp danh sách quyền khi cấu hình.
- **Làm gì được:** lọc theo **Trạng thái**; thêm, **Sửa** (Mã, Tên), **Ngừng sử dụng** / **Kích hoạt**, và **Quyền của vai trò**.
- **Tạo vai trò chuẩn** (chốt 2026-12-10, cần `IAM.Role.Create` + `IAM.Role.Update`): bấm **Tạo vai trò chuẩn** → **Xác nhận**. Hệ thống tạo 20 vai trò theo ma trận
  sổ 06 (Nhân viên, Quản lý đơn vị, Nhân sự, Chuyên viên tiền lương, Tài chính, Mua sắm, Thủ kho, Quản lý thiết bị, Người duyệt thiết bị, Văn thư, Đào tạo,
  Quản lý dự án, Chăm sóc khách hàng, Xử lý yêu cầu, Quản lý rủi ro, Người phê duyệt, Ban lãnh đạo, Quản trị kỹ thuật, Kiểm tra nội bộ, Khách hàng/đối tác).
  Mã đã có thì bỏ qua (không sửa vai trò đang dùng); bấm lại nhiều lần không tạo trùng. Vai trò mới **không có quyền nhạy cảm** – Quản trị kỹ thuật không xem lương
  hay hồ sơ hạn chế (AC12). Ma trận còn ghi "Cần xác nhận chủ nghiệp vụ": xem lại quyền từng vai trò trước khi gán.
- **Các bước cấu hình quyền của vai trò:**
  1. Bấm **Quyền của vai trò** ở dòng vai trò. Quyền được nhóm theo phân hệ (Tổ chức, Nhân sự, Chấm công & phân ca…), mỗi phân hệ có ô **Chọn cả phân hệ** và đếm "x/y quyền".
     Trong mỗi phân hệ, quyền chia tiếp theo chức năng: **Xem** · **Thêm, sửa, trình** · **Xử lý, duyệt** · **Báo cáo, xuất nhập** · **Nhạy cảm**; mỗi nhóm có ô **Chọn cả nhóm**.
     Quyền nhạy cảm luôn nằm ở nhóm **Nhạy cảm** để người cấp thấy rõ.
  2. Tích chọn từng quyền cần cấp. Dùng công tắc **Chỉ quyền đã chọn** / **Chỉ quyền nhạy cảm** và ô tìm để lọc.
  3. (Tùy chọn) Ở cột **Giới hạn phạm vi**, chọn cho từng quyền:
     - **Theo phân công** – dùng đúng phạm vi đặt khi gán vai trò;
     - **Tối đa trong đơn vị** – dù gán toàn công ty vẫn chỉ thấy đơn vị chính của người dùng;
     - **Chỉ bản thân** – chỉ dữ liệu của chính người dùng.
  4. (Tùy chọn) Bấm **Áp dụng mẫu vai trò**, chọn mẫu theo ma trận quyền cơ sở → **Áp dụng**. Mẫu thay lựa chọn hiện tại và không bao giờ chọn sẵn quyền nhạy cảm.
  5. Bấm **Lưu** → cửa sổ **Xem lại trước khi lưu** liệt kê "Thêm n quyền", "Bỏ n quyền", "Đổi giới hạn phạm vi n quyền" và cảnh báo nếu có quyền nhạy cảm.
  6. Bấm **Lưu thay đổi**. Thay đổi có hiệu lực ngay với mọi người đang giữ vai trò.
- **Trạng thái:** **Đang hoạt động** / **Ngừng sử dụng** (vai trò ngừng không gán mới được và không còn tạo quyền).

## Quy tắc cần nhớ

- Mỗi nhân viên chỉ có tối đa **một** tài khoản đang hoạt động (FR-IAM-001, CL01).
- Quyền chỉ có hiệu lực khi tài khoản đang hoạt động, vai trò đang hoạt động và phân quyền còn trong thời hạn (BR-IAM-01).
- **Phạm vi thực** = phạm vi hẹp hơn giữa phạm vi lúc gán vai trò và **Giới hạn phạm vi** của từng quyền (FR-IAM-004).
- **Tách nhiệm vụ:** không tự gán vai trò cho chính mình và không sửa quyền của vai trò mình đang giữ (BR-IAM-02, chốt 2026-11-12).
- Quyền **Nhạy cảm** mở dữ liệu lương, số định danh, hồ sơ hạn chế, quản trị quyền – chỉ cấp khi thật cần (BR-IAM-02, FR-IAM-005). Quản trị kỹ thuật không mặc nhiên có quyền xem lương (AC12).
- Quyền gắn nhãn **Chỉ khi phạm vi toàn công ty** (vd tính lương) bị từ chối nếu người dùng chỉ được gán phạm vi đơn vị.
- Quyền gắn nhãn **Không còn dùng** đã bị bỏ khỏi hệ thống – nên gỡ khỏi vai trò.
- Khóa tài khoản thu hồi phiên ngay, không xóa hồ sơ lao động, công nợ hay lịch sử bàn giao (FR-IAM-007, SQ02). Nhân viên nghỉ việc theo quyết định đã duyệt sẽ tự bị khóa tài khoản vào ngày hiệu lực.
- Lịch sử cấp quyền được giữ: thu hồi bằng **Kết thúc** chứ không xóa (FR-IAM-008).
- Giao diện vẫn kiểm tra quyền ở máy chủ: ẩn nút không có nghĩa là cấp quyền qua đường khác được (SQ00).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Tên đăng nhập đã tồn tại trong công ty. | Trùng tên đăng nhập | Đặt tên khác |
| Nhân viên đã có một tài khoản đang hoạt động (FR-IAM-001). | Gắn nhân viên đã có tài khoản, hoặc mở khóa tài khoản cũ khi nhân viên đã có tài khoản mới | Khóa tài khoản kia trước hoặc dùng tài khoản hiện có |
| Vai trò đã ngừng sử dụng, không thể gán. | Chọn vai trò Ngừng sử dụng | Kích hoạt vai trò hoặc chọn vai trò khác |
| Phạm vi Department hoặc Assigned_Record cần mã đối tượng phạm vi. | Chọn **Theo đơn vị** nhưng chưa chọn đơn vị | Chọn **Đối tượng phạm vi** |
| Không tự gán vai trò cho chính mình hoặc sửa quyền của vai trò mình đang giữ (tách nhiệm vụ, BR-IAM-02). | Tự cấp quyền cho mình | Nhờ một quản trị khác thực hiện |
| Phân quyền đã hết hiệu lực. | Bấm Kết thúc cho dòng đã kết thúc | Tải lại danh sách |
| Hồ sơ đã được người khác thay đổi | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại | Bấm **Lấy bản mới vào biểu mẫu** (hoặc mở lại cửa sổ quyền) rồi làm lại thay đổi |
