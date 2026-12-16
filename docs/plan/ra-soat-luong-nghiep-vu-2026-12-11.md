# Rà soát luồng nghiệp vụ so với sơ đồ tài liệu 07 – 2026-12-11

Phạm vi: 13 sơ đồ tuần tự (SQ00–SQ13) và 15 sơ đồ hoạt động (AC00–AC15), đối chiếu với mã nguồn, test và các quyết định đã chốt
trong `docs/decisions/open-decisions.md` (các mục chủ dự án chốt khác sơ đồ không tính là lỗi).

## 1. Kết luận chung

Phần lớn các bước và nhánh trên sơ đồ đã có mã và test. Các quy tắc nền đều đạt:

- ghi dữ liệu + Audit_Log + Outbox_Event cùng một lần lưu;
- lọc theo công ty ở mọi truy vấn;
- chặn xóa cứng, chặn sửa bảng chỉ thêm;
- chuyển trạng thái phần lớn qua máy trạng thái;
- điều kiện sử dụng thiết bị kiểm lúc đặt lịch và lúc bắt đầu dùng;
- email không tự gửi lại khi kết quả `Unknown`.

Điểm chưa chuẩn chia làm 3 nhóm:

- **A – Lỗi cài đặt có rủi ro tiền hoặc mất dữ liệu:** sửa được ngay, không cần quyết định mới (mục 2).
- **B – Lỗi cài đặt mức vừa/thấp và nhánh chưa có test** (mục 3).
- **C – Bước trên sơ đồ chưa làm hoặc làm khác:** cần chủ nghiệp vụ quyết (mục 4).

## 2. Nhóm A – sửa ngay (rủi ro tiền, mất dữ liệu)

| # | Luồng | Vấn đề | Sửa |
| --- | --- | --- | --- |
| A1 | SQ03 Lương | Đợt chi bổ sung (tệp CSV, tệp ngân hàng) lấy **mọi** dòng lương thực lĩnh > 0, chỉ loại người đã chi qua lệnh API ngân hàng → người đã chi ở đợt trước (đối soát tay) có thể được chi lần hai | Lưu kết quả chi theo từng dòng lương; đợt sau chỉ lấy dòng chưa chi; tổng các đợt không vượt thực lĩnh |
| A2 | SQ03 Lương | Hủy hoặc đối soát tay đợt chi khi còn lệnh ngân hàng `Chờ ngân hàng duyệt`/`Unknown`; lệnh hủy đợt chi không kiểm phạm vi toàn công ty | Chặn khi còn lệnh mở; thêm kiểm phạm vi |
| A3 | SQ03 Lương | Hai kỳ lương dùng chung một kỳ công đã khóa → trả lương hai lần | Một kỳ công đã khóa chỉ gắn một kỳ lương còn hiệu lực (trừ kỳ đã hủy) |
| A4 | SQ03 Lương | Ghi kết quả chi trên kỳ lương không có máy trạng thái | Chỉ cho ghi khi kỳ đã duyệt / đang chi |
| A5 | SQ04 Mua sắm | Đối chiếu hai hóa đơn cùng lúc cho một đơn mua chỉ khóa hóa đơn, không khóa đơn mua → tổng hóa đơn có thể vượt giá trị đã nhận | Khóa dòng đơn mua khi đối chiếu |
| A6 | SQ04 Mua sắm | Hóa đơn `Tạm giữ` không đối chiếu lại được khi hàng về thêm | Cho đối chiếu lại từ `Tạm giữ` |
| A7 | SQ08 Email | Thư hẹn gửi trước hơn 24 giờ gặp lỗi tạm thời → sự kiện Outbox thành `Failed` ngay (cửa sổ thử lại tính từ lúc tạo, không từ giờ hẹn); thư kẹt ở `Retry_Scheduled`/`Sending`, không đối soát được, đợt gửi kẹt ở `Đã hẹn` mãi | Tính cửa sổ từ giờ hẹn; thư hết lượt chuyển `Failed`/`Unknown` để đối soát |
| A8 | SQ08 Outbox | Ghi hoàn tất Outbox không kiểm Worker còn giữ khóa nhận việc (lease); không kiểm thời gian xử lý < thời gian lease | Kiểm lease khi hoàn tất; kiểm cấu hình lúc khởi động |
| A9 | SQ12 Kho | Lỗi khi ghi điều chỉnh sau duyệt kiểm kê làm kho bị đóng băng, không có cách gỡ | Ghi lỗi lên đợt kiểm kê, trả về trạng thái xử lý được, kho không bị khóa |

## 3. Nhóm B – lỗi mức vừa/thấp, sửa được ngay

| # | Luồng | Vấn đề | Sửa |
| --- | --- | --- | --- |
| B1 | SQ03 Chấm công | Khóa/mở khóa kỳ công không kiểm phạm vi khoa | Kiểm phạm vi toàn công ty |
| B2 | SQ00 Chung | Trình duyệt = 2 lần lưu riêng (hồ sơ rồi quy trình), lỗi giữa chừng để hồ sơ kẹt `Chờ duyệt` không có quy trình (HR, CASE, RSK, PRJ, TRN) | Gộp vào một giao dịch dùng chung hoặc tạo quy trình qua Outbox |
| B3 | SQ09 Đào tạo | Ghi chứng chỉ từ đào tạo = 2 lần lưu riêng → chứng chỉ mồ côi / trùng khi thử lại | Ghi một lần, có khóa chống trùng |
| B4 | SQ10, SQ11 | Thông báo giao văn bản / yêu cầu đọc, kích hoạt chăm sóc khách hàng khi đóng khiếu nại lưu **sau** giao dịch nghiệp vụ → mất khi lỗi | Đưa vào cùng giao dịch qua Outbox |
| B5 | SQ11 Văn bản | Yêu cầu đọc nhắm phiên bản số lớn nhất, không phải bản đang hiệu lực | Nhắm bản đang hiệu lực |
| B6 | Quy tắc 9 | Các lệnh trình không nhận If-Match: trình kết quả khiếu nại, trình quyết định rủi ro, trình mốc/đóng dự án, trình khóa học/ghi danh, rút ghi danh | Thêm If-Match → 409 |
| B7 | AST | Trạng thái kỹ thuật thiết bị đổi tự do (quy tắc 3) | Máy trạng thái + test chuyển hợp lệ/bị chặn |
| B8 | SQ05 | Hồ sơ giấy kiểm định bị từ chối không đóng/hủy được | Thêm hủy hồ sơ nháp bị từ chối |
| B9 | SQ12 | Sau điều chỉnh kiểm kê, số giữ chỗ có thể vượt tồn thực mà không cảnh báo | Cảnh báo + liệt kê phiếu giữ chỗ cần xử lý |
| B10 | SQ02 | Việc bàn giao khi nghỉ việc bị bỏ qua im lặng khi không tìm được người phụ trách | Báo lỗi/ghi nhật ký, gán người lập quyết định |
| B11 | SQ10 | Chưa gửi xác nhận tiếp nhận cho người khiếu nại (bước trên SQ10) | Gửi qua cổng đối tác/email theo kênh sẵn có |
| B12 | Nhỏ | Số lần thử email khi `Unknown` sau sự cố bị trùng; câu khóa tài khoản và thông báo lỗi tính lương chưa đa ngôn ngữ; tài liệu `equipment-eligibility.md` §6 ghi thứ tự kết quả khác mã | Sửa trực tiếp |
| B13 | Test | Nhánh chưa có test (quy tắc 2): hồ sơ nhân viên bị từ chối; quyết định nghỉ việc bị từ chối; tính lại lương sau mở/khóa lại kỳ công; email lỗi vĩnh viễn, phân loại lỗi SMTP, tệp đính kèm không đọc được; đợt gửi bị từ chối/trả lại, sai mã băm khi hẹn; lease 2 Worker; kiểm kê không chênh lệch/hủy/bị từ chối; `BookingWindowOver`, `BookingInPast`; đào tạo không đạt; khiếu nại không có chính sách SLA; đóng dự án bị từ chối; đóng rủi ro từ `Đã đánh giá` | Viết test |

### Ca kiểm thử nhóm A (chạm tiền – cần duyệt)

| Ca | Kỳ vọng |
| --- | --- |
| A1-1 | Đợt 1 chi 3/5 người (đối soát tay: 2 người chưa chi) → đợt 2 chỉ có 2 người, tổng = thực lĩnh 2 người |
| A1-2 | Tổng các đợt đã chi + đợt mới vượt thực lĩnh kỳ → chặn |
| A1-3 | Người đã chi qua lệnh API ngân hàng → không có trong đợt sau (giữ hành vi cũ) |
| A2-1 | Hủy đợt chi còn lệnh `Chờ ngân hàng duyệt` hoặc `Unknown` → 409, đợt không đổi |
| A2-2 | Đối soát tay đợt còn lệnh mở → 409 |
| A2-3 | Người chỉ có quyền theo khoa hủy đợt chi → 403 |
| A3-1 | Tạo kỳ lương thứ hai cho kỳ công đã có kỳ lương đang hiệu lực → 409 |
| A3-2 | Kỳ lương cũ đã hủy → tạo kỳ mới cho cùng kỳ công được |
| A4-1 | Ghi kết quả chi khi kỳ lương còn Nháp/Chờ duyệt → chặn |
| A5-1 | Hai hóa đơn đối chiếu đồng thời, tổng vượt giá trị đã nhận → một cái qua, một cái `Tạm giữ` (test SQL Server thật) |
| A6-1 | Hóa đơn `Tạm giữ` → nhận thêm hàng → đối chiếu lại → khớp → chờ thanh toán |
| A7-1 | Thư hẹn sau 48 giờ, lỗi tạm thời → được thử lại tới hết cửa sổ tính từ giờ hẹn |
| A7-2 | Hết lượt thử → thư `Failed`, đợt gửi kết thúc được; không gửi lại |
| A8-1 | Worker A hết lease, Worker B nhận việc → A ghi hoàn tất bị từ chối, trạng thái giữ theo B |
| A9-1 | Điều chỉnh kiểm kê lỗi (serial đã có ở kho khác) → đợt kiểm kê báo lỗi, kho không còn bị khóa, sửa xong duyệt lại được |

## 4. Nhóm C – cần chủ nghiệp vụ quyết

| # | Luồng | Hiện trạng | Câu hỏi |
| --- | --- | --- | --- |
| C1 | SQ00 | Xung đột phiên bản trả **412**; AGENTS.md và quy ước ghi **409**, ADR-0009 ghi 412 – hai tài liệu mâu thuẫn | Giữ 412 (sửa AGENTS.md) hay đổi 409? |
| C2 | SQ01/AC01 | Duyệt tiếp nhận nhân viên không tự tạo việc cấp tài khoản, bàn giao thiết bị, đào tạo hội nhập | Duyệt hồ sơ/hợp đồng có tự tạo các việc này không, giao cho ai? |
| C3 | SQ02 | Hồ sơ nghỉ việc "hoàn tất" chỉ là cờ tính toán, bỏ qua thiết bị chưa thu và tạm ứng chưa quyết toán; không gửi yêu cầu sang Tài sản/Tài chính | Thiết bị/tạm ứng còn tồn có chặn đóng không? Đóng hồ sơ thành bước có ghi nhật ký? |
| C4 | AC11 | Sửa đơn vị đang có (đổi cấp trên, đổi tên, ngừng) áp dụng ngay, không duyệt, không ngày hiệu lực, ghi đè lịch sử; ngừng đơn vị không kiểm nhân sự đang gán | Có làm "phương án thay đổi cơ cấu" có duyệt + ngày hiệu lực (bảng mở rộng mới) không? |
| C5 | SQ03 | Lương duyệt xong không chuyển sang Tài chính (đề nghị chi, ghi chi phí) – NV-05 còn mở phần kế toán | Có tạo đề nghị chi trong FIN từ đợt chi lương không? |
| C6 | SQ03 | Kỳ công mở khóa được sau khi lương đã duyệt; ngày `Thiếu lượt` chưa giải trình không chặn khóa kỳ | Chặn mở khóa khi lương đã duyệt? Ngày thiếu lượt có chặn khóa kỳ không? |
| C7 | SQ03 | Thực lĩnh âm bị bỏ khỏi đợt chi, không chuyển kỳ sau; điều chỉnh của người không còn kỳ sau không được trả | Xử lý thế nào? |
| C8 | SQ04/AC03 | Nhận hàng là thiết bị không tạo hồ sơ thiết bị (sơ đồ yêu cầu liên kết nguồn) | Tự tạo hồ sơ thiết bị nháp từ phiếu nhận? |
| C9 | SQ12/AC09 | Giá trị chênh lệch kiểm kê không chuyển sang Tài chính | Cách đối chiếu: sự kiện, báo cáo hay chứng từ FIN? Kiểm kê không chênh lệch có đóng thẳng không cần duyệt? |
| C10 | SQ06 | Bàn giao thiết bị không kiểm điều kiện sử dụng; thu hồi giấy/báo hỏng không báo người đã đặt lịch | Bàn giao có tính là giao dịch phải `Eligible`? Có báo người đặt lịch? |
| C11 | AC04 | Thực hiện lại kiểm định không nối sang Mua sắm (thuê dịch vụ); giấy bị từ chối không mở hồ sơ xử lý | Có nối không? |
| C12 | AC15 | Rủi ro trên ngưỡng đóng được từ `Đã xác định/Đã đánh giá` chỉ cần lý do | Bắt buộc có quyết định được duyệt? |
| C13 | AC10 | Đóng dự án không kiểm việc còn mở, hành động khắc phục còn mở, đối soát chi phí | Thêm điều kiện nào? |
| C14 | SQ10 | Quá hạn SLA khiếu nại chỉ tính khi xem, không có cảnh báo | Worker cảnh báo/leo thang khi sắp và đã quá hạn? |
| C15 | AC08 | Phát hành văn bản không tự thông báo; văn bản thay thế không liên kết văn bản cũ, hai bản cùng `Đã phát hành` | Tự thông báo cho ai? Có liên kết thay thế và tự thay thế bản cũ? |
| C16 | SQ09 | Chứng chỉ từ đào tạo bị từ chối thì không ghi lại được từ ghi danh; đào tạo không giới hạn theo khoa | Cho ghi lại? Có giới hạn phạm vi khoa? |
| C17 | AC12 | Truy cập bản ghi ngoài phạm vi trả 404 nhưng không ghi nhật ký `Từ chối truy cập` | Có ghi nhật ký? |

## 5. Thứ tự thực hiện đề xuất

1. **Đợt 1 – nhóm A** (A1–A9) kèm test ở mục 3, mỗi phân hệ một commit: Lương → Mua sắm → Email/Outbox → Kho.
2. **Đợt 2 – nhóm B** (B1–B13).
3. **Đợt 3 – nhóm C** theo câu trả lời của chủ nghiệp vụ; mỗi mục chốt ghi vào `open-decisions.md`, mục đổi mô hình
   (C4, C8) qua ModelGen + migration + script `deploy/sql`.

Sau mỗi đợt: `dotnet build` + Architecture/Unit/Integration, web tsc + Vitest + Playwright liên quan, app tsc + Jest.

## 6. Quyết định của chủ nghiệp vụ (2026-12-12)

Nhóm A (gồm danh sách ca kiểm thử A1-1…A9-1) và nhóm B được duyệt thực hiện. Nhóm C chọn toàn bộ phương án đề xuất:

| # | Chốt |
| --- | --- |
| C1 | Giữ **412** khi xung đột phiên bản (theo ADR-0009); sửa AGENTS.md quy tắc 9 cho khớp |
| C2 | Duyệt tiếp nhận nhân viên → tự tạo 3 việc cần làm: cấp tài khoản (người có quyền tạo tài khoản), bàn giao thiết bị (quản lý tài sản của khoa), đào tạo hội nhập (phụ trách đào tạo) |
| C3 | Nghỉ việc: còn thiết bị chưa thu hoặc tạm ứng chưa quyết toán → chặn đóng hồ sơ; đóng hồ sơ là một bước có ghi nhật ký và tự khóa tài khoản |
| C4 | Thay đổi đơn vị đang có (đổi cấp trên, đổi tên, ngừng) → phương án thay đổi cơ cấu có duyệt + ngày hiệu lực, giữ lịch sử; ngừng đơn vị còn nhân sự → chặn |
| C5 | Đợt chi lương đã duyệt → tự tạo đề nghị chi nháp bên Tài chính |
| C6 | Lương đã duyệt → chặn mở khóa kỳ công; ngày thiếu lượt chưa giải trình chỉ cảnh báo khi khóa kỳ |
| C7 | Thực lĩnh âm → chuyển thành khoản trừ kỳ sau |
| C8 | Nhận hàng là thiết bị → tự tạo hồ sơ thiết bị nháp có liên kết phiếu nhận |
| C9 | Chênh lệch kiểm kê → gửi giá trị sang Tài chính dạng sự kiện + báo cáo đối chiếu (không tự ghi chứng từ); kiểm kê không chênh lệch đóng thẳng, không cần duyệt |
| C10 | Bàn giao thiết bị phải kiểm định → bắt buộc `Eligible`; thu hồi giấy kiểm định / báo hỏng → báo người đã đặt lịch |
| C11 | Giấy kiểm định bị từ chối → mở hồ sơ xử lý; chưa nối sang Mua sắm |
| C12 | Rủi ro trên ngưỡng → đóng phải có quyết định đã duyệt |
| C13 | Đóng dự án → chặn khi còn việc / hành động khắc phục đang mở |
| C14 | Khiếu nại → Worker cảnh báo sắp quá hạn và leo thang khi quá hạn SLA |
| C15 | Phát hành văn bản → tự báo cho người trong phạm vi phân phối; văn bản thay thế liên kết bản cũ và tự chuyển bản cũ sang `Bị thay thế` |
| C16 | Chứng chỉ từ đào tạo bị từ chối → ghi lại được; đào tạo lọc theo phạm vi khoa |
| C17 | Truy cập bản ghi ngoài phạm vi → ghi nhật ký `Từ chối truy cập` |

## 7. Trạng thái (2026-12-12)

Đã làm toàn bộ nhóm A, B và C (C1–C17) theo mục 6; mỗi mục có test ghi mã A#/B#/C# trong tên test. Các điểm tự chọn bảo thủ khi nguồn chưa nói rõ:

- **C5:** đề nghị chi FIN tạo khi lập đợt chi (đợt chi không có bước duyệt riêng); khóa ổn định theo đợt chi, hủy đợt thì hủy đề nghị còn Nháp/đã duyệt chưa chi.
- **C9:** giá trị chênh lệch tính theo **giá nhập bình quân gia quyền** (phương pháp tính giá kho chưa chốt); dòng không có giá được đánh dấu để đối chiếu tay.
- **C10:** người đặt lịch chỉ được báo, lịch không tự hủy.
- **C11:** hồ sơ xử lý = yêu cầu bảo trì loại `Recertification`, báo vai trò EQM.
- **C12:** "quyết định đã duyệt" = rủi ro ở `Monitoring` và có quyết định được duyệt.
- **C13:** hành động khắc phục Nháp tính là đang mở.
- **C14:** hồ sơ hạn chế (AC12) chỉ báo người phụ trách, không báo vai trò leo thang.
- **C15:** phạm vi phân phối = nhân sự chính của đơn vị quản lý + người được giao / phải đọc văn bản mới và văn bản bị thay thế.
- **C17:** đã nối cho Văn bản và Email; phân hệ khác bật dần bằng `IScopeDenials.OutOfScope`.
