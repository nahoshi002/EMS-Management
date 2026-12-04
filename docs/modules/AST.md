# AST · Tài sản và thiết bị

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Asset`
- **Số thực thể / trường:** 5 / 63
- **Giai đoạn triển khai:** GĐ 2
- **Sơ đồ chủ đạo:** CL07, CL08, ERD07, ERD18, SQ05, SQ06, AC04, AC13
- **Sơ đồ khác có liên quan:** CL00, ERD00, SQ01, SQ02, SQ04, AC00, AC01, AC03
- **Yêu cầu chức năng:** FR-AST-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-01 đến 03; BR-DOC-01; BR-EML-01 đến 05; BR-EQC-01 đến 07; BR-IAM-01 đến 02; BR-INV-02; BR-PUR-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** D07, D16 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Equipment_Type` | Nhóm thiết bị và yêu cầu cơ sở | 10 | Equipment_Type_Code | Equipment_Type_Policy_Status |
| `Equipment` | Thiết bị cá thể và trạng thái kỹ thuật | 15 | Equipment_Code | Equipment_Technical_Status, Equipment_Lifecycle_Status |
| `Equipment_Assignment` | Bàn giao và điều chuyển thiết bị | 13 | — | Equipment_Assignment_Status |
| `Maintenance_Request` | Bảo trì và sửa chữa | 13 | — | Maintenance_Request_Status |
| `Equipment_Booking` | Khoảng sử dụng và kiểm tra lại | 12 | — | Equipment_Booking_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Equipment_Type

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_Type_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Equipment_Type_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Equipment_Type_Policy_Status` | nvarchar(30) | Có |  |  | Trạng thái xác định bộ yêu cầu thiết bị |

### Equipment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_Type_ID` | uniqueidentifier | Có | FK | Equipment_Type | Tham chiếu Equipment_Type |
| `Item_ID` | uniqueidentifier | Không | FK | Item | Tham chiếu Item |
| `Equipment_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Equipment_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Equipment_Model` | nvarchar(100) | Không |  |  | Model thiết bị |
| `Equipment_Serial_Number` | nvarchar(150) | Không |  |  | Số sê-ri thiết bị |
| `Equipment_Technical_Status` | nvarchar(30) | Có |  |  | Tình trạng kỹ thuật của thiết bị |
| `Equipment_Lifecycle_Status` | nvarchar(30) | Có |  |  | Trạng thái vòng đời hồ sơ hoặc thiết bị |

### Equipment_Assignment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Có | FK | Equipment | Tham chiếu Equipment |
| `Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `Department_ID` | uniqueidentifier | Có | FK | Department | Tham chiếu Department |
| `Equipment_Assignment_Start_At` | datetimeoffset(7) | Có |  |  | Thời điểm bắt đầu |
| `Equipment_Assignment_End_At` | datetimeoffset(7) | Không |  |  | Thời điểm kết thúc |
| `Equipment_Assignment_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Maintenance_Request

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Có | FK | Equipment | Tham chiếu Equipment |
| `Maintenance_Request_Type` | nvarchar(30) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Maintenance_Request_Due_Date` | date | Không |  |  | Ngày đến hạn |
| `Maintenance_Request_Cost` | decimal(19,4) | Không |  |  | Chi phí thực hiện |
| `Maintenance_Request_Result` | nvarchar(max) | Không |  |  | Kết quả xử lý |
| `Maintenance_Request_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Equipment_Booking

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Có | FK | Equipment | Tham chiếu Equipment |
| `Requested_By_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Equipment_Booking_Start_At` | datetimeoffset(7) | Có |  |  | Thời điểm bắt đầu |
| `Equipment_Booking_End_At` | datetimeoffset(7) | Có |  |  | Thời điểm kết thúc |
| `Equipment_Booking_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Equipment.Item_ID` | `Item` (INV) | Không |
| `Equipment_Assignment.Employee_ID` | `Employee` (HR) | Không |
| `Equipment_Assignment.Department_ID` | `Department` (ORG) | Có |
| `Equipment_Booking.Requested_By_User_ID` | `User` (IAM) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Equipment_Requirement.Equipment_Type_ID` → `Equipment_Type` | EQC | Không |
| `Equipment_Requirement.Equipment_ID` → `Equipment` | EQC | Không |
| `Equipment_Certificate.Equipment_ID` → `Equipment` | EQC | Có |
| `Equipment_Eligibility_Log.Equipment_ID` → `Equipment` | EQC | Có |
| `Equipment_Eligibility_Log.Equipment_Booking_ID` → `Equipment_Booking` | EQC | Không |
| `Incident.Equipment_ID` → `Equipment` | RSK | Không |

## Ghi chú từ tài liệu 07

- **CL07:** Bàn giao, kỹ thuật, bảo trì và điều kiện hồ sơ là các khía cạnh riêng. Chặn giao dịch EMS không tự khóa máy vật lý.
- **CL08:** Service kiểm tra bộ yêu cầu, phạm vi và hợp các khoảng hiệu lực. Chỉ Eligible cho phép giao dịch; đang gia hạn không kéo dài giấy cũ.
- **ERD07:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **ERD18:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Bộ yêu cầu áp dụng cần chốt theo D07; quy tắc ngày hết hạn cần chốt theo D16.
- **SQ05:** Hồ sơ mới hiệu lực tương lai không thay giấy cũ sớm. Phê duyệt hồ sơ và đánh giá sử dụng là hai thao tác riêng.
- **SQ06:** Giấy hết hạn hoặc bị thu hồi sau đặt lịch vẫn làm chặn lúc bắt đầu. Nhắc hạn không thay cho kiểm tra trực tiếp.
- **AC04:** Đang thực hiện lại không kéo dài giấy cũ. Hồ sơ mới hiệu lực tương lai chỉ tham gia đánh giá từ thời điểm hiệu lực.
- **AC13:** Khoảng đầu bao gồm cuối loại trừ theo quy tắc cần chốt D16. Trường hợp bộ yêu cầu rỗng chỉ hợp lệ khi cấu hình xác nhận không bắt buộc giấy. Kiểm tra lại lúc bắt đầu.

## Sơ đồ nguồn

- [CL07 · Vòng đời tài sản và thiết bị](../diagrams/mermaid/CL07.mmd)
- [CL08 · Đánh giá điều kiện sử dụng thiết bị](../diagrams/mermaid/CL08.mmd)
- [ERD07 · Thiết bị bàn giao và bảo trì](../diagrams/mermaid/ERD07.mmd)
- [ERD18 · Kiểm định hiệu chuẩn và hiệu lực](../diagrams/mermaid/ERD18.mmd)
- [SQ05 · Tiếp nhận xác minh giấy kiểm định hiệu chuẩn](../diagrams/mermaid/SQ05.mmd)
- [SQ06 · Kiểm tra thiết bị khi đặt lịch và bắt đầu](../diagrams/mermaid/SQ06.mmd)
- [AC04 · Thực hiện lại kiểm định hoặc hiệu chuẩn](../diagrams/mermaid/AC04.mmd)
- [AC13 · Đánh giá hiệu lực giấy tờ và quyền sử dụng](../diagrams/mermaid/AC13.mmd)
