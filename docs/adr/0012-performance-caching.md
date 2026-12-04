# ADR-0012 · Tối ưu hiệu năng, bộ nhớ tạm quyền và trang tổng quan

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-29)
- **Phạm vi:** toàn hệ thống – hợp đồng phân hệ HR/IAM, phạm vi quyền, Worker/Outbox, CSDL (index), API

## Bối cảnh

Chủ dự án yêu cầu rà soát và tối ưu toàn bộ hệ thống. Rà mã cho thấy nhiều chỗ truy vấn lặp theo số người (N+1): phạm vi quyền "Đơn vị", phân ca, tính lương, báo cáo, thông báo. Trang chủ có những chỗ nạp toàn bộ lịch sử. Worker xử lý Outbox chậm khi tồn đọng. Thêm vào đó có vài lỗi thật:
- push bỏ sót thiết bị;
- tin kênh bị gửi lại;
- một công ty lỗi làm dừng việc định kỳ của các công ty sau.

Đã chốt:
- lưu tạm quyền **60 giây**;
- **không xóa** Outbox;
- làm hết, chia đợt.

## Quyết định

| Phần | Cách làm |
| --- | --- |
| Hàm lấy theo lô | `ISecurityModuleApi.GetActiveUserIdsByEmployeesAsync`; `IHumanResourceModuleApi.GetPrimaryPlacementsAsync`, `GetPrimaryEmployeeIdsAsync(nhiều đơn vị)`, `GetDepartmentUserIdsAsync`, `GetPrimaryPlacementTimelineAsync` (+ `PlacementTimeline.At(nhân viên, ngày)`), `GetExistingEmployeeIdsAsync`. Thay vòng lặp truy vấn từng người ở phạm vi Đơn vị (CASE/CRM/PRJ/RSK), PAY/TIME, phân ca, trình duyệt, văn bản, tính lương, báo cáo chi phí dự án, báo cáo quy trình. |
| Phạm vi trong request | `PayAccess`/`TimeAccess.EmployeesAsync` nhớ theo mã quyền trong một request. Vòng kiểm phạm vi / tồn tại (nhập khoản lương, phân ca, người liên hệ) tính một lần. |
| Trang chủ | Báo cáo khiếu nại lọc kỳ trong SQL (không nạp mọi hồ sơ từ trước tới nay). Cảnh báo kho gom `MAX` trong SQL. CRM toàn công ty không gửi danh sách mã. Việc văn bản đếm bằng SQL. Kết quả trang tổng quan giữ **30 giây** theo người dùng (`Dashboard:CacheSeconds`; không giữ kết quả có phân hệ lỗi). |
| Bộ nhớ tạm quyền | `PermissionCache`: quyền đã giải giữ theo (công ty, người dùng) **60 giây** (`Security:PermissionCacheSeconds`). Sau mỗi lần lưu thành công, `EmsDbContext` báo `IEntityChangeListener` những bảng vừa đổi. Đổi `User`, `UserRole`, `Role`, `RolePermission`, `Permission`, `EmployeeAssignment` thì xóa ngay bộ nhớ tạm của cả công ty, bất kể đổi qua màn hình, công cụ vượt quyền hay nhập tệp. Tiến trình khác (nhiều máy chủ API) có thể trễ tối đa 60 giây. **Khóa tài khoản / thu hồi phiên luôn có hiệu lực ngay**, vì kiểm tra phiên không dùng bộ nhớ tạm và nay chỉ còn một truy vấn. |
| Index | Attendance (Company, Work_Date) gồm Status, Employee; Leave_Request (Company, Status, Start_At) gồm End_At, Employee; Workflow_Instance (Company, Created_By) và (Company, Created_At); Signing_Request (Status, Expires_At, Created_At); Case (Company, Status); Customer_Care_Task (Company, Status, Due_At). Migration `PerformanceIndexes` ở 4 phân hệ; script `deploy/sql` 06/09/15/16. |
| Truy vấn khác | Lọc theo cột tham số hóa giá trị, để SQL Server dùng lại kế hoạch. Xuất Excel danh sách lấy một lần `MaxRows+1` dòng (`PageRequest.ForExport`). Hộp duyệt "Đã xong" lọc ủy quyền trong SQL. Trình duyệt không chụp hồ sơ hai lần. Danh sách quy trình bỏ lượt truy vấn phụ. `EmsDbContext` phát hiện thay đổi một lần cho cả nhật ký lẫn sự kiện. |
| Worker / Outbox | Lô đầy thì xử lý tiếp ngay. Đọc cấu hình Outbox mỗi vòng. Chọn bộ xử lý theo bảng tra (không tạo mọi bộ xử lý). Sự kiện không có bộ xử lý được đánh dấu Done theo lô bằng một lệnh. **Không xóa dòng Outbox.** |
| Sửa lỗi | Push chỉ chọn máy có thông báo mới (trước đây máy thứ 1.001 trở đi không bao giờ được đẩy). Tin kênh lưu sau từng tin (trước đây dừng giữa lô thì gửi lại). `CompanyJobs.ForEachCompanyAsync` tách lỗi theo công ty cho 13 việc định kỳ. Phát thông báo lưu cả nhóm người nhận một lần; trùng khóa mới quay về lưu từng dòng, bỏ dòng nhật ký treo. |
| API | Nén phản hồi Brotli/Gzip cho `/api`. Nhật ký use case thành công nhanh ghi mức Debug; chậm ≥ 500 ms ghi Warning. |
| Web | Tách mã theo trang (lazy route): JS tải lần đầu ≈1,72 MB → ≈1,2 MB. Danh mục tham chiếu giữ 10 phút. Tên nhân viên tra theo lô (`GET /Employee?Filter=id=a\|b`), không tra từng ô. Chọn dòng ngân sách chạy song song, hủy được. Lưới phân ca tra ô bằng Map và chỉ hiện ô chọn khi bấm. Ô chọn bỏ dấu cả chữ "đ". Bộ lọc đã lưu tách theo từng bảng. Gộp `required`, `useOpenParamEffect`, `fold`/`UUID_RE`. |
| App | Màn Đổi ca gọi mọi hook trước `return` sớm (L1). Một truy vấn lịch ca 45 ngày dùng chung cho Trang chủ, Chấm công và Đổi ca. App quay lại thì tải lại dữ liệu; khi chạy nền thì dừng hỏi định kỳ (`focusManager` + `AppState`). Thông báo dùng `FlatList`; đánh dấu đã đọc thì sửa thẳng dữ liệu đang có. Push nhận khi app mở → làm mới; chạm push → mở màn Thông báo. Bản đồ chấm công gửi vị trí vào trang đang mở (`setMe`), không tải lại Google Maps (tính phí theo lượt tải). Vòng xoay chỉ hiện khi người dùng kéo. `can()` dùng Set. Màu trạng thái gộp vào `lib/tones.ts`. |

## Không làm (ghi nhận)

- Ký số SmartCA: thư viện PDF ký bất đồng bộ bên trong, nên chuyển sang luồng riêng chưa chắc hết chặn luồng. Không thử được nếu thiếu dịch vụ thật.
- Bộ chạy việc định kỳ vẫn đọc chu kỳ mỗi 30 giây, vì chu kỳ sửa được trên màn Cấu hình hệ thống.
- Đếm lần thử + giãn thời gian thử lại cho Outbox: cần đổi cấu trúc bảng dùng chung.
- "Đánh dấu đã đọc tất cả" bằng `ExecuteUpdate`: CSDL InMemory của test không hỗ trợ, lợi ích nhỏ.
- `Cache-Control` cho danh mục: rủi ro hiển thị cũ, lợi ích nhỏ.

## Số đo (DB đo tải `EMS_LoadTest`: 1.000 nhân viên, 149 API GET, trung bình 3 lần sau 1 lần khởi động)

| Tài khoản | Trước | Sau |
| --- | --- | --- |
| Trưởng khoa (phạm vi Đơn vị) – 34 API trả 200 | 781 ms | 372 ms |
| `GET /Attendance` (trưởng khoa) | 343 ms | 36 ms |
| `GET /Me/Dashboard` (lời gọi lặp) | 96 ms | 27 ms (phần lớn nhờ bộ nhớ tạm 30 giây) |

## Hệ quả

- Số liệu trang chủ có thể trễ tối đa 30 giây. Quyền có thể trễ tối đa 60 giây giữa các tiến trình API khác nhau.
- Test: `BatchLookupTests`, `PermissionCacheTests` (P1–P8), `OutboxProcessorTests` (SQL), push không bỏ sót, kênh không gửi lại.
- Web: `EmployeeName.test` kiểm tra tra theo lô. App: Đổi ca khi chưa gắn nhân viên, đánh dấu đã đọc không tải lại danh sách, `usePullRefresh`, tìm theo nhãn hiển thị, `zoneMapPositionScript`.
- App không tải lại khi có mạng trở lại: cần thêm `@react-native-community/netinfo`, nên chưa làm.
