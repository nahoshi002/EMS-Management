# TIME · Chấm công và nghỉ phép

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Attendance`
- **Số thực thể / trường:** 7 / 84
- **Giai đoạn triển khai:** GĐ 4
- **Sơ đồ chủ đạo:** CL03, ERD04, SQ03, AC02
- **Sơ đồ khác có liên quan:** AC00
- **Yêu cầu chức năng:** FR-TIME-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-FIN-01 đến 02; BR-INT-01; BR-PAY-01; BR-TIME-01 đến 02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-05 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Work_Shift` | Định nghĩa ca làm việc | 13 | Work_Shift_Code | — |
| `Shift_Assignment` | Phân ca theo người ngày | 11 | — | Shift_Assignment_Status |
| `Attendance_Raw` | Lượt máy chấm công gốc | 9 | — | — |
| `Attendance` | Kết quả tính công ngày | 15 | — | Attendance_Status |
| `Attendance_Adjustment` | Giải trình và điều chỉnh công | 11 | — | Attendance_Adjustment_Status |
| `Leave_Request` | Đơn nghỉ và quỹ phép liên quan | 13 | — | Leave_Request_Status |
| `Attendance_Period` | Kỳ công và phiên bản chốt | 12 | Attendance_Period_Code, Attendance_Period_Version_Number | Attendance_Period_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Work_Shift

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Work_Shift_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Work_Shift_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Work_Shift_Start_Time` | time(0) | Có |  |  | Giờ bắt đầu ca |
| `Work_Shift_End_Time` | time(0) | Có |  |  | Giờ kết thúc ca |
| `Work_Shift_Crosses_Midnight` | bit | Có |  |  | Ca kết thúc vào ngày tiếp theo |
| `Work_Shift_Break_Minutes` | int | Có |  |  | Số phút nghỉ trong ca |

### Shift_Assignment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Work_Shift_ID` | uniqueidentifier | Có | FK | Work_Shift | Tham chiếu Work_Shift |
| `Shift_Assignment_Work_Date` | date | Có |  |  | Ngày công theo lịch làm việc |
| `Shift_Assignment_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Attendance_Raw

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Attendance_Raw_Source` | nvarchar(100) | Có |  |  | Mã nguồn nhận dữ liệu |
| `Attendance_Raw_Source_Event_ID` | nvarchar(150) | Có |  |  | Mã sự kiện nguồn dùng chống trùng |
| `Attendance_Raw_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Attendance_Raw_Payload_Hash` | char(64) | Không |  |  | Mã kiểm tra nội dung nguồn |

### Attendance

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Shift_Assignment_ID` | uniqueidentifier | Không | FK | Shift_Assignment | Tham chiếu Shift_Assignment |
| `Attendance_Period_ID` | uniqueidentifier | Có | FK | Attendance_Period | Tham chiếu Attendance_Period |
| `Attendance_Work_Date` | date | Có |  |  | Ngày công theo lịch làm việc |
| `Attendance_Worked_Minutes` | int | Có |  |  | Thời lượng hiện diện đã tính theo ca |
| `Attendance_Approved_Overtime_Minutes` | int | Có |  |  | Số phút làm thêm đã được duyệt |
| `Attendance_Rule_Version` | nvarchar(50) | Có |  |  | Phiên bản quy tắc tính công |
| `Attendance_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Attendance_Adjustment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Attendance_ID` | uniqueidentifier | Có | FK | Attendance | Tham chiếu Attendance |
| `Attendance_Adjustment_Reason` | nvarchar(1000) | Có |  |  | Lý do hoặc căn cứ xử lý |
| `Attendance_Adjustment_Proposed_Value` | nvarchar(max) | Có |  |  | Giá trị đề nghị điều chỉnh |
| `Attendance_Adjustment_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Leave_Request

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Leave_Request_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Leave_Request_Start_At` | datetimeoffset(7) | Có |  |  | Thời điểm bắt đầu |
| `Leave_Request_End_At` | datetimeoffset(7) | Có |  |  | Thời điểm kết thúc |
| `Leave_Request_Reason` | nvarchar(1000) | Không |  |  | Lý do hoặc căn cứ xử lý |
| `Leave_Request_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Attendance_Period

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Attendance_Period_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Attendance_Period_Start_Date` | date | Có |  |  | Ngày bắt đầu |
| `Attendance_Period_End_Date` | date | Có |  |  | Ngày kết thúc |
| `Attendance_Period_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Attendance_Period_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Shift_Assignment.Employee_ID` | `Employee` (HR) | Có |
| `Attendance_Raw.Employee_ID` | `Employee` (HR) | Có |
| `Attendance.Employee_ID` | `Employee` (HR) | Có |
| `Leave_Request.Employee_ID` | `Employee` (HR) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Payroll_Period.Attendance_Period_ID` → `Attendance_Period` | PAY | Có |

## Ghi chú từ tài liệu 07

- **CL03:** Kỳ lương giữ phiên bản công và công thức. Kỳ đã khóa được điều chỉnh bằng hồ sơ riêng.
- **ERD04:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ03:** Giờ hiện diện, giờ làm thêm đã duyệt và giờ phân bổ dự án là các đại lượng khác nhau.
- **AC02:** Kỳ đã khóa giữ nguyên. Giờ ngoài ca không tự trở thành làm thêm được tính lương.

## Sơ đồ nguồn

- [CL03 · Chấm công và tính lương](../diagrams/mermaid/CL03.mmd)
- [ERD04 · Ca công và nghỉ phép](../diagrams/mermaid/ERD04.mmd)
- [SQ03 · Chốt công tính lương và chi trả](../diagrams/mermaid/SQ03.mmd)
- [AC02 · Từ lượt công tới lương và chi trả](../diagrams/mermaid/AC02.mmd)
