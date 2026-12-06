# 14. Dự án (PRJ)

> **Dành cho:** chủ trì dự án/đề án (cải tiến chất lượng, nghiên cứu, triển khai kỹ thuật mới…), thành viên được giao việc, lãnh đạo theo dõi tiến độ. **Menu:** Dự án. Bạn chỉ thấy các mục mà vai trò của bạn có quyền.

## Phân hệ dùng để làm gì

Phân hệ Dự án giúp lập và theo dõi các dự án, đề án của bệnh viện. Mỗi dự án có **kế hoạch theo phiên bản** (mục tiêu, phạm vi, đầu ra, thời gian, kinh phí, các **mốc nghiệm thu**). Dự án đề xuất chỉ chuyển sang thực hiện khi kế hoạch gốc được duyệt; mọi thay đổi thời hạn, kinh phí sau đó đều phải lập phiên bản kế hoạch mới. Chủ trì chia **công việc**, giao người phụ trách, đặt phụ thuộc; thành viên cập nhật tiến độ, vướng mắc và ghi **thời gian làm việc** (timesheet). Lãnh đạo xem **báo cáo tiến độ**, tải nguồn lực, rủi ro và chi phí của từng dự án.

## Các màn hình

### Dự án

![Danh sách dự án](images/prj-projects.jpg)

- **Đường dẫn:** Dự án → Dự án
- **Quyền:** `PRJ.Project.Read` (Xem dự án) để xem; `PRJ.Project.Create` (Lập dự án) để thêm; `PRJ.Project.Manage` (Điều hành dự án) để sửa, lập bản thay đổi kế hoạch, quản lý công việc, hủy; `PRJ.Project.Submit` (Trình duyệt dự án) để trình kế hoạch, trình nghiệm thu mốc, đóng dự án; `PRJ.ProjectTask.Update` (Cập nhật tiến độ công việc) để cập nhật và hoàn thành việc được giao; `PRJ.Cost.Read` (Xem chi phí dự án) để xem thẻ Chi phí.
- **Làm gì được:** lọc theo **Trạng thái**; cột Mã, Tên, Chủ trì, Từ ngày, Đến ngày, Phiên bản, Trạng thái. Khung **Chi tiết** có các thẻ: **Kế hoạch đang hiệu lực** (kèm **Bản kế hoạch đang soạn/trình** nếu có), **Mốc**, **Công việc**, **Rủi ro** (cần quyền xem rủi ro hoặc hành động khắc phục), **Chi phí** (cần `PRJ.Cost.Read`).

**Lập đề xuất dự án:**

1. Bấm **Thêm mới**.
2. Nhập **Mã**, **Tên**, chọn **Chủ trì**.
3. Nhập kế hoạch: **Mục tiêu**, **Phạm vi**, **Đầu ra**, **Từ ngày – đến ngày (gồm hai đầu)**, **Kinh phí** và **Tiền tệ** (nếu có).
4. Thêm ít nhất một mốc bằng **Thêm mốc** (tên mốc và hạn).
5. Bấm **Lưu**. Dự án ở **Nháp** (đề xuất), kế hoạch là phiên bản 1.
6. Mở **Chi tiết** → **Trình duyệt** ("Trình kế hoạch đang soạn: bản 1 là đề xuất, bản sau là thay đổi (API-PRJ-05).") → **Xác nhận**. Người duyệt xử lý ở **Việc cần duyệt**; duyệt xong dự án thành **Đang hoạt động** (thực hiện).

**Thay đổi kế hoạch khi đang thực hiện:**

1. Mở dự án → **Lập bản thay đổi kế hoạch**.
2. Sửa thời gian, kinh phí, mốc… và nhập **Lý do thay đổi (phạm vi, thời hạn, kinh phí)** (bắt buộc) → **Lưu**.
3. Bấm **Trình duyệt**. Khi duyệt xong, bản mới thành kế hoạch hiện hành, bản cũ thành **Đã thay thế**. Muốn bỏ bản đang soạn: **Hủy bản thay đổi**.

**Nghiệm thu mốc:** thẻ **Mốc** → trên mốc **Đã lên kế hoạch** bấm **Trình nghiệm thu mốc** → chọn **Tài liệu bằng chứng** (bắt buộc), nhập **Kết luận** → **Trình duyệt**. Duyệt xong mốc thành **Chấp nhận**.

**Đóng dự án:** bấm **Đóng** ("Trình đóng dự án – chỉ khi mọi mốc đã nghiệm thu (FR-PRJ-007).") → **Xác nhận**. Yêu cầu đóng đi qua **Việc cần duyệt**.

**Sửa / hủy:** **Sửa** đổi tên (và chủ trì khi còn là đề xuất: "Đổi chủ trì chỉ khi dự án còn là đề xuất."). **Hủy** chỉ có khi dự án còn **Nháp**.

| Trạng thái dự án | Ý nghĩa |
| --- | --- |
| Nháp | Đề xuất, chờ duyệt kế hoạch gốc |
| Đang hoạt động | Đang thực hiện |
| Đã đóng | Đã được duyệt đóng |
| Đã hủy | Đề xuất bị hủy |

| Trạng thái mốc | Ý nghĩa |
| --- | --- |
| Đã lên kế hoạch | Chờ nghiệm thu |
| Đã trình | Đang chờ duyệt nghiệm thu |
| Chấp nhận | Đã nghiệm thu |
| Đã hủy | Bị bỏ theo phiên bản kế hoạch được duyệt |

#### Thẻ Công việc

- Bảng: Tên, Công việc cha, Chủ trì (người phụ trách), Hạn, Tiến độ (%), Trạng thái.
- **Thêm công việc** (quyền `PRJ.Project.Manage`): bấm **Thêm mới** → nhập **Tên**, chọn **Công việc cha** (nếu là việc con), **Chủ trì**, **Hạn** → **Lưu**. Khi sửa hạn của dự án đang thực hiện phải ghi **Lý do đổi hạn (bắt buộc khi dự án đang thực hiện)**.
- **Chi tiết công việc:**
  1. **Cập nhật tiến độ / trao đổi / vướng mắc**: chọn **Loại** (Tiến độ, Trao đổi, Vướng mắc, Đã gỡ vướng mắc). Với Tiến độ nhập **Tiến độ (%)**; với Đã gỡ vướng mắc chọn vướng mắc được gỡ; nhập **Ghi chú** → **Lưu**. Số vướng mắc chưa gỡ hiện ở thẻ đỏ **Vướng mắc đang mở**.
  2. **Thêm phụ thuộc**: chọn công việc phải xong trước → **Lưu**. Gỡ bằng nút **Loại** trên dòng phụ thuộc.
  3. **Hoàn thành** khi xong việc ("Hoàn thành công việc? (không đồng nghĩa nghiệm thu – FR-PRJ-007)"); **Mở lại** nếu cần làm tiếp; **Hủy** (kèm lý do) nếu bỏ việc.

| Trạng thái công việc | Ý nghĩa |
| --- | --- |
| Chưa bắt đầu | Chưa có tiến độ |
| Đang thực hiện | Đã có tiến độ > 0 hoặc được mở lại |
| Hoàn tất | Đã hoàn thành |
| Đã hủy | Bị hủy |

#### Thẻ Rủi ro và Chi phí

- **Rủi ro**: danh sách rủi ro gắn dự án (Mã, Tên, Mức, Trạng thái) và hành động khắc phục (Tên hành động, Chủ sở hữu, Hạn – đỏ nếu quá hạn, Trạng thái). Bấm mã/tên để mở sang phân hệ Rủi ro (chương 15).
- **Chi phí**: tổng theo tiền tệ; bảng ngân sách dự án (Tổng, Cam kết, Đã chi), vật tư xuất cho dự án, nhân công (Phút đã duyệt, **Phút chưa có đơn giá**, Số tiền).

### Thời gian làm việc

![Thời gian làm việc dự án](images/prj-timesheets.jpg)

- **Đường dẫn:** Dự án → Thời gian làm việc
- **Quyền:** `PRJ.Timesheet.Read` (Xem chấm công dự án) để xem; `PRJ.Timesheet.Record` (Ghi giờ công dự án) để ghi, sửa, trình, hủy giờ của mình; `PRJ.Timesheet.Approve` (Duyệt giờ công dự án) để duyệt hoặc trả lại.
- Lưu ý trên màn hình: "Thời gian dự án không cộng vào chấm công/lương (BR-TIME-02)."
- **Làm gì được:** lọc theo **Dự án**, **Trạng thái** và khoảng ngày; cột Ngày làm, Nhân viên, Công việc, Số phút, Trạng thái, Thao tác.
- **Ghi thời gian:**
  1. Chọn dự án ở bộ lọc trước ("Chọn dự án ở bộ lọc để liệt kê công việc.").
  2. Bấm **Thêm mới**, chọn **Công việc** (chưa đóng), **Ngày làm**, nhập **Số phút** (1–1.440) → **Lưu**. Bản ghi ở **Nháp**.
  3. Bấm **Trình duyệt** → xác nhận. Ghi nhầm thì **Hủy** khi còn nháp.
- **Duyệt (người phụ trách công việc hoặc chủ dự án):** trên dòng **Đã trình** bấm **Duyệt**, hoặc **Trả lại** kèm lý do (bản ghi quay về Nháp để người ghi sửa).

| Trạng thái | Ý nghĩa |
| --- | --- |
| Nháp | Đang ghi, sửa được |
| Đã trình | Chờ duyệt |
| Đã duyệt | Được tính vào chi phí nhân công dự án; không sửa |
| Đã hủy | Bị hủy |

### Báo cáo tiến độ

![Báo cáo tiến độ dự án](images/prj-report.jpg)

- **Đường dẫn:** Báo cáo & thống kê → Tiến độ dự án
- **Quyền:** `PRJ.Project.Report` (Xem báo cáo dự án) cho thẻ **Báo cáo tiến độ**; `PRJ.LaborRate.Manage` (Quản lý đơn giá nhân công) cho thẻ **Đơn giá nhân công**.
- **Báo cáo tiến độ:** mỗi dự án hiện Mã, Tên, Tiến độ (%), Công việc (xong/tổng), **Quá hạn**, Mốc (đã nghiệm thu/tổng), **Vướng mắc đang mở**, Trạng thái; bảng **Tải nguồn lực** (số dự án mỗi nhân viên tham gia); dòng **Cơ sở tính %** ghi cách tính.
- **Đơn giá nhân công:**
  1. Bấm **Thêm mới**, chọn **Chức danh**, nhập **Đơn giá giờ**, chọn **Tiền tệ** (VND/USD), **Hiệu lực từ** → **Lưu**.
  2. Đổi đơn giá: bấm **Kết thúc** ở dòng cũ, chọn **Ngày cuối hiệu lực**, rồi thêm dòng mới.

## Quy tắc cần nhớ

- Đề xuất chỉ chuyển thực hiện khi kế hoạch gốc (phiên bản 1) được duyệt; kế hoạch cần ít nhất một mốc nghiệm thu (FR-PRJ-001).
- Dự án đã duyệt: thời hạn, đầu ra, kinh phí chỉ đổi bằng phiên bản kế hoạch mới có lý do; mỗi dự án chỉ có một bản đang soạn/trình (FR-PRJ-005, chốt 2026-11-12).
- Công việc có người phụ trách và hạn; dự án đang thực hiện đổi hạn công việc phải ghi lý do; không tạo vòng lặp công việc cha – con hoặc phụ thuộc (FR-PRJ-002).
- Công việc phụ thuộc kiểu kết thúc → bắt đầu: việc trước chưa xong thì việc sau chưa bắt đầu được (NV-08, chốt 2026-11-12).
- Người phối hợp chỉ cập nhật công việc mình phụ trách và việc con; cập nhật là nhật ký chỉ thêm (FR-PRJ-003).
- Timesheet: chỉ ghi cho công việc chưa đóng của dự án đang thực hiện, không ghi cho ngày chưa tới, tổng mỗi ngày ≤ 1.440 phút. Người phụ trách công việc hoặc chủ dự án duyệt, không tự duyệt của mình; đã duyệt không sửa (FR-PRJ-004, chốt 2026-11-12).
- Thời gian dự án là đại lượng riêng, không cộng vào chấm công hay lương (BR-TIME-02).
- Chi phí dự án truy về nguồn: ngân sách (FIN), nhu cầu mua (PUR), vật tư (INV), nhân công theo đơn giá chức danh (FR-PRJ-006, chốt 2026-11-12).
- Hoàn thành công việc **không** phải nghiệm thu; mốc nghiệm thu qua duyệt kèm tài liệu bằng chứng. Đóng dự án qua duyệt, chỉ khi mọi mốc đã nghiệm thu và không còn kế hoạch hay timesheet chờ duyệt (FR-PRJ-007).

## Lỗi thường gặp

| Thông báo | Nguyên nhân | Cách xử lý |
| --- | --- | --- |
| Kế hoạch cần ít nhất một mốc nghiệm thu (đầu ra – FR-PRJ-001). | Chưa có mốc | Bấm **Thêm mốc** |
| Phiên bản thay đổi phải ghi lý do và ảnh hưởng (FR-PRJ-005). | Thiếu lý do thay đổi | Nhập lý do |
| Dự án đã duyệt: thời hạn, đầu ra, kinh phí đổi bằng phiên bản kế hoạch mới (FR-PRJ-005)… | Sửa trực tiếp dự án đã duyệt | Dùng **Lập bản thay đổi kế hoạch** |
| Dự án đã có phiên bản kế hoạch đang soạn hoặc đang trình. | Lập bản thay đổi thứ hai | Sửa/trình hoặc hủy bản đang có |
| Không có phiên bản kế hoạch nháp để trình… (FR-PRJ-005). | Trình khi không có bản nháp | Lập bản thay đổi trước |
| Mốc đã trình hoặc đã nghiệm thu: phiên bản kế hoạch không bỏ hay đổi mốc đó. | Sửa mốc đã nghiệm thu | Giữ nguyên mốc đó |
| Dự án chưa chuyển thực hiện (…) hoặc đã đóng. | Thao tác trên dự án chưa duyệt | Chờ kế hoạch gốc được duyệt |
| Dự án đang thực hiện: đổi thời hạn công việc phải ghi lý do (FR-PRJ-002). | Thiếu lý do đổi hạn | Nhập lý do đổi hạn |
| Công việc trước (phụ thuộc kết thúc → bắt đầu) chưa hoàn thành… (NV-08). | Cập nhật việc sau khi việc trước chưa xong | Hoàn thành việc trước |
| Phụ thuộc tạo vòng lặp giữa các công việc (FR-PRJ-002, UAT-094). | Phụ thuộc vòng tròn | Chọn công việc khác |
| Cập nhật tiến độ cần số %, giải quyết vướng mắc cần vướng mắc liên quan… | Thiếu trường theo loại cập nhật | Nhập % hoặc chọn vướng mắc |
| Người phối hợp chỉ cập nhật công việc mình phụ trách và công việc con (FR-PRJ-003, UAT-095). | Cập nhật việc của người khác | Nhờ người phụ trách cập nhật |
| Chưa đủ điều kiện đóng: mọi mốc phải đã nghiệm thu… | Còn mốc/kế hoạch/timesheet chờ | Nghiệm thu mốc, xử lý timesheet chờ duyệt |
| Không ghi thời gian cho ngày chưa tới. | Ngày làm ở tương lai | Chọn ngày hôm nay hoặc trước |
| Tổng thời gian ghi trong ngày của nhân viên vượt 1.440 phút. | Ghi quá 24 giờ | Kiểm tra lại số phút |
| Chỉ ghi thời gian cho công việc chưa đóng của dự án đang thực hiện (FR-PRJ-004). | Công việc đã đóng | Chọn công việc khác |
| Tài khoản chưa gắn hồ sơ nhân viên: không ghi được timesheet. | Tài khoản thiếu liên kết nhân viên | Báo quản trị gắn hồ sơ nhân viên |
| Không tự duyệt timesheet của chính mình. | Tự duyệt | Nhờ người khác duyệt |
| Chỉ người phụ trách công việc hoặc chủ dự án duyệt timesheet (chốt 2026-11-12). | Không đúng người duyệt | Chuyển cho người phụ trách/chủ dự án |
| Timesheet đã trình/duyệt/hủy: không sửa. | Sửa bản đã trình | Nhờ người duyệt **Trả lại** |
| Chức danh đã có đơn giá còn hiệu lực trùng khoảng… | Đơn giá chồng thời gian | Kết thúc đơn giá cũ trước |
| Phiên bản hồ sơ đã thay đổi | Dữ liệu đã bị người khác sửa | Dữ liệu đã bị người khác sửa – tải lại rồi sửa lại |
