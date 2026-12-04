# HR · Hồ sơ nhân sự

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Human_Resource`
- **Số thực thể / trường:** 6 / 81
- **Giai đoạn triển khai:** GĐ 1 (Employee, Employee_Assignment) và GĐ 3 (phần còn lại)
- **Sơ đồ chủ đạo:** CL02, ERD03, SQ01, SQ02, AC01
- **Sơ đồ khác có liên quan:** CL00, ERD00, SQ07, SQ09, AC00, AC05, AC06, AC11
- **Yêu cầu chức năng:** FR-HR-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CER-01; BR-DATA-01 đến 03; BR-FIN-01 đến 02; BR-HR-01; BR-IAM-01 đến 02; BR-INT-01; BR-INV-02; BR-ORG-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-01 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Employee` | Hồ sơ nhân viên | 15 | Employee_Code | Employee_Status |
| `Employee_Assignment` | Phân công vị trí theo thời gian | 13 | — | — |
| `Employee_Contract` | Hợp đồng lao động và phụ lục | 15 | — | Employee_Contract_Status |
| `Employee_Decision` | Quyết định liên quan nhân sự | 13 | — | Employee_Decision_Status |
| `Employee_Evaluation` | Đánh giá và bằng chứng | 12 | — | Employee_Evaluation_Status |
| `Offboarding_Task` | Công việc bàn giao nghỉ việc | 13 | — | Offboarding_Task_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Employee

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Employee_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Employee_Birth_Date` | date | Không |  |  | Ngày sinh |
| `Employee_Email` | nvarchar(320) | Không |  |  | Địa chỉ thư điện tử |
| `Employee_Phone` | nvarchar(30) | Không |  |  | Số điện thoại |
| `Employee_Identity_Number` | nvarchar(50) | Không |  |  | Số định danh cá nhân hạn chế truy cập |
| `Employee_Hire_Date` | date | Không |  |  | Ngày vào làm |
| `Employee_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Employee_Assignment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Position_ID` | uniqueidentifier | Có | FK | Position | Tham chiếu Position |
| `Department_ID` | uniqueidentifier | Có | FK | Department | Tham chiếu Department |
| `Employee_Assignment_Is_Primary` | bit | Có |  |  | Phân công công tác chính |
| `Employee_Assignment_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Employee_Assignment_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |

### Employee_Contract

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Parent_Contract_ID` | uniqueidentifier | Không | FK | Employee_Contract | Tham chiếu Employee_Contract |
| `Employee_Contract_Number` | nvarchar(80) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Employee_Contract_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Employee_Contract_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Employee_Contract_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |
| `Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |
| `Employee_Contract_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Employee_Decision

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Employee_Decision_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Employee_Decision_Number` | nvarchar(80) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Employee_Decision_Effective_Date` | date | Có |  |  | Ngày quyết định bắt đầu áp dụng |
| `Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |
| `Employee_Decision_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Employee_Evaluation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Employee_Evaluation_Period` | nvarchar(50) | Có |  |  | Kỳ nghiệp vụ |
| `Evaluator_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Employee_Evaluation_Result` | nvarchar(max) | Không |  |  | Kết quả xử lý |
| `Employee_Evaluation_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Offboarding_Task

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Offboarding_Task_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Offboarding_Task_Due_Date` | date | Không |  |  | Ngày đến hạn |
| `Offboarding_Task_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |
| `Evidence_Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Employee_Assignment.Position_ID` | `Position` (ORG) | Có |
| `Employee_Assignment.Department_ID` | `Department` (ORG) | Có |
| `Employee_Contract.Document_ID` | `Document` (DOC) | Không |
| `Employee_Decision.Document_ID` | `Document` (DOC) | Không |
| `Employee_Evaluation.Evaluator_User_ID` | `User` (IAM) | Có |
| `Offboarding_Task.Owner_User_ID` | `User` (IAM) | Có |
| `Offboarding_Task.Evidence_Document_ID` | `Document` (DOC) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Department.Manager_Employee_ID` → `Employee` | ORG | Không |
| `User.Employee_ID` → `Employee` | IAM | Không |
| `Shift_Assignment.Employee_ID` → `Employee` | TIME | Có |
| `Attendance_Raw.Employee_ID` → `Employee` | TIME | Có |
| `Attendance.Employee_ID` → `Employee` | TIME | Có |
| `Leave_Request.Employee_ID` → `Employee` | TIME | Có |
| `Payroll_Line.Employee_ID` → `Employee` | PAY | Có |
| `Finance_Request.Employee_ID` → `Employee` | FIN | Không |
| `Equipment_Assignment.Employee_ID` → `Employee` | AST | Không |
| `Employee_Credential.Employee_ID` → `Employee` | CER | Có |
| `Training_Enrollment.Employee_ID` → `Employee` | TRN | Có |
| `Timesheet.Employee_ID` → `Employee` | PRJ | Có |
| `Case.Employee_ID` → `Employee` | CASE | Không |
| `Email_Recipient.Employee_ID` → `Employee` | EML | Không |

## Ghi chú từ tài liệu 07

- **CL02:** Tham gia, hoàn thành, đạt kết quả và có chứng chỉ hợp lệ là các kết quả khác nhau.
- **ERD03:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ01:** Việc cấp quyền và giao thiết bị do vai trò được giao thực hiện theo checklist; không tự mở toàn bộ quyền của nhân viên.
- **SQ02:** Khóa tài khoản không xóa hồ sơ lao động, công nợ hay lịch sử bàn giao.
- **AC01:** Fork thể hiện các đầu việc có thể chạy song song. Việc thu hồi quyền tuân ngày hiệu lực và không chờ xóa hồ sơ lao động.

## Sơ đồ nguồn

- [CL02 · Nhân sự năng lực và đào tạo](../diagrams/mermaid/CL02.mmd)
- [ERD03 · Hồ sơ nhân sự](../diagrams/mermaid/ERD03.mmd)
- [SQ01 · Tiếp nhận nhân viên và giao nguồn lực](../diagrams/mermaid/SQ01.mmd)
- [SQ02 · Nghỉ việc thu hồi quyền và lưu lịch sử](../diagrams/mermaid/SQ02.mmd)
- [AC01 · Tiếp nhận và nghỉ việc](../diagrams/mermaid/AC01.mmd)
