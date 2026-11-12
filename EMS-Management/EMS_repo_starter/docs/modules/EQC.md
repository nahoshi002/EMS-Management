# EQC · Kiểm định, hiệu chuẩn thiết bị

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Asset`
- **Số thực thể / trường:** 5 / 71
- **Giai đoạn triển khai:** GĐ 2
- **Sơ đồ chủ đạo:** CL08, ERD18, SQ05, SQ06, AC04, AC13
- **Sơ đồ khác có liên quan:** AC00
- **Yêu cầu chức năng:** FR-EQC-001 đến 012 (12 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-01 đến 03; BR-DOC-01; BR-EML-01 đến 05; BR-EQC-01 đến 07; BR-IAM-01 đến 02; BR-INV-02; BR-PUR-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** D07, D16, NV-03 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Equipment_Requirement` | Yêu cầu giấy tờ theo thiết bị nhóm và phiên bản | 17 | Equipment_Requirement_Version_Number | — |
| `Equipment_Certificate` | Giấy kiểm định hoặc hiệu chuẩn từng kỳ | 24 | — | Equipment_Certificate_Verification_Status, Equipment_Certificate_Lifecycle_Status |
| `Equipment_Certificate_Scope` | Phạm vi thông số và giới hạn được chấp nhận | 12 | — | — |
| `Equipment_Certificate_Document` | Phiên bản tệp bằng chứng đã xác nhận | 6 | — | — |
| `Equipment_Eligibility_Log` | Kết quả đánh giá đủ điều kiện tại giao dịch | 12 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Equipment_Requirement

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_Type_ID` | uniqueidentifier | Không | FK | Equipment_Type | Tham chiếu Equipment_Type |
| `Equipment_ID` | uniqueidentifier | Không | FK | Equipment | Tham chiếu Equipment |
| `Equipment_Requirement_Kind` | nvarchar(30) | Có |  |  | Loại kiểm định hoặc hiệu chuẩn |
| `Equipment_Requirement_Scope` | nvarchar(500) | Có |  |  | Phạm vi thông số hoặc điều kiện áp dụng |
| `Equipment_Requirement_Is_Required` | bit | Có |  |  | Yêu cầu bắt buộc để được sử dụng |
| `Equipment_Requirement_Expiry_Required` | bit | Có |  |  | Loại hồ sơ yêu cầu có hạn dùng |
| `Equipment_Requirement_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Equipment_Requirement_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Equipment_Requirement_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |
| `Equipment_Requirement_Basis` | nvarchar(1000) | Có |  |  | Căn cứ xác định yêu cầu hồ sơ |

### Equipment_Certificate

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Có | FK | Equipment | Tham chiếu Equipment |
| `Previous_Certificate_ID` | uniqueidentifier | Không | FK | Equipment_Certificate | Tham chiếu Equipment_Certificate |
| `Equipment_Certificate_Kind` | nvarchar(30) | Có |  |  | Loại kiểm định hoặc hiệu chuẩn |
| `Equipment_Certificate_Number` | nvarchar(150) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Equipment_Certificate_Issuer` | nvarchar(300) | Có |  |  | Tổ chức cấp hoặc thực hiện |
| `Equipment_Certificate_Performed_Date` | date | Có |  |  | Ngày thực hiện kiểm định hoặc hiệu chuẩn |
| `Equipment_Certificate_Issued_Date` | date | Có |  |  | Ngày cấp giấy |
| `Equipment_Certificate_Valid_From` | date | Có |  |  | Ngày bắt đầu hiệu lực ghi trên hồ sơ |
| `Equipment_Certificate_Valid_To` | date | Không |  |  | Ngày kết thúc hiệu lực ghi trên hồ sơ |
| `Equipment_Certificate_Valid_From_At` | datetimeoffset(7) | Có |  |  | Thời điểm hiệu lực bắt đầu đã chuẩn hóa |
| `Equipment_Certificate_Valid_Until_At` | datetimeoffset(7) | Không |  |  | Thời điểm kết thúc loại trừ đã chuẩn hóa |
| `Equipment_Certificate_Time_Basis` | nvarchar(30) | Có |  |  | Cách chuẩn hóa ngày hoặc thời điểm trên giấy |
| `Equipment_Certificate_No_Expiry` | bit | Có |  |  | Hồ sơ không thời hạn khi loại cho phép |
| `Equipment_Certificate_Acceptance_Result` | nvarchar(30) | Có |  |  | Kết luận chấp nhận sau đánh giá |
| `Equipment_Certificate_Verification_Status` | nvarchar(30) | Có |  |  | Trạng thái kiểm tra xác minh hồ sơ |
| `Equipment_Certificate_Lifecycle_Status` | nvarchar(30) | Có |  |  | Trạng thái vòng đời hồ sơ hoặc thiết bị |
| `Reviewer_User_ID` | uniqueidentifier | Không | FK | User | Tham chiếu User |

### Equipment_Certificate_Scope

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_Certificate_ID` | uniqueidentifier | Có | FK | Equipment_Certificate | Tham chiếu Equipment_Certificate |
| `Equipment_Certificate_Scope_Parameter` | nvarchar(200) | Có |  |  | Thông số hoặc đối tượng được kiểm tra |
| `Equipment_Certificate_Scope_Range` | nvarchar(300) | Không |  |  | Giới hạn hoặc khoảng đo được chấp nhận |
| `Equipment_Certificate_Scope_Unit` | nvarchar(50) | Không |  |  | Đơn vị của thông số |
| `Equipment_Certificate_Scope_Assessment` | nvarchar(500) | Có |  |  | Kết luận theo phạm vi thông số |

### Equipment_Certificate_Document

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_Certificate_ID` | uniqueidentifier | Có | FK | Equipment_Certificate | Tham chiếu Equipment_Certificate |
| `Document_Version_ID` | uniqueidentifier | Có | FK | Document_Version | Tham chiếu Document_Version |

### Equipment_Eligibility_Log

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Có | FK | Equipment | Tham chiếu Equipment |
| `Equipment_Booking_ID` | uniqueidentifier | Không | FK | Equipment_Booking | Tham chiếu Equipment_Booking |
| `Equipment_Eligibility_Log_Evaluated_At` | datetimeoffset(7) | Có |  |  | Thời điểm hệ thống đánh giá điều kiện |
| `Equipment_Eligibility_Log_Use_From` | datetimeoffset(7) | Có |  |  | Đầu khoảng sử dụng cần đánh giá |
| `Equipment_Eligibility_Log_Use_To` | datetimeoffset(7) | Có |  |  | Cuối khoảng sử dụng loại trừ |
| `Equipment_Eligibility_Log_Result` | nvarchar(30) | Có |  |  | Kết quả xử lý |
| `Equipment_Eligibility_Log_Reasons` | nvarchar(max) | Có |  |  | Danh sách lý do đánh giá không đáp ứng |
| `Equipment_Eligibility_Log_Evidence_Snapshot` | nvarchar(max) | Có |  |  | Ảnh chụp cấu hình giấy và kết quả làm căn cứ |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Equipment_Requirement.Equipment_Type_ID` | `Equipment_Type` (AST) | Không |
| `Equipment_Requirement.Equipment_ID` | `Equipment` (AST) | Không |
| `Equipment_Certificate.Equipment_ID` | `Equipment` (AST) | Có |
| `Equipment_Certificate.Reviewer_User_ID` | `User` (IAM) | Không |
| `Equipment_Certificate_Document.Document_Version_ID` | `Document_Version` (DOC) | Có |
| `Equipment_Eligibility_Log.Equipment_ID` | `Equipment` (AST) | Có |
| `Equipment_Eligibility_Log.Equipment_Booking_ID` | `Equipment_Booking` (AST) | Không |

## Ghi chú từ tài liệu 07

- **CL08:** Service kiểm tra bộ yêu cầu, phạm vi và hợp các khoảng hiệu lực. Chỉ Eligible cho phép giao dịch; đang gia hạn không kéo dài giấy cũ.
- **ERD18:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Bộ yêu cầu áp dụng cần chốt theo D07; quy tắc ngày hết hạn cần chốt theo D16.
- **SQ05:** Hồ sơ mới hiệu lực tương lai không thay giấy cũ sớm. Phê duyệt hồ sơ và đánh giá sử dụng là hai thao tác riêng.
- **SQ06:** Giấy hết hạn hoặc bị thu hồi sau đặt lịch vẫn làm chặn lúc bắt đầu. Nhắc hạn không thay cho kiểm tra trực tiếp.
- **AC04:** Đang thực hiện lại không kéo dài giấy cũ. Hồ sơ mới hiệu lực tương lai chỉ tham gia đánh giá từ thời điểm hiệu lực.
- **AC13:** Khoảng đầu bao gồm cuối loại trừ theo quy tắc cần chốt D16. Trường hợp bộ yêu cầu rỗng chỉ hợp lệ khi cấu hình xác nhận không bắt buộc giấy. Kiểm tra lại lúc bắt đầu.

## Sơ đồ nguồn

- [CL08 · Đánh giá điều kiện sử dụng thiết bị](../diagrams/mermaid/CL08.mmd)
- [ERD18 · Kiểm định hiệu chuẩn và hiệu lực](../diagrams/mermaid/ERD18.mmd)
- [SQ05 · Tiếp nhận xác minh giấy kiểm định hiệu chuẩn](../diagrams/mermaid/SQ05.mmd)
- [SQ06 · Kiểm tra thiết bị khi đặt lịch và bắt đầu](../diagrams/mermaid/SQ06.mmd)
- [AC04 · Thực hiện lại kiểm định hoặc hiệu chuẩn](../diagrams/mermaid/AC04.mmd)
- [AC13 · Đánh giá hiệu lực giấy tờ và quyền sử dụng](../diagrams/mermaid/AC13.mmd)
