# PRJ · Dự án, đề án

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Project`
- **Số thực thể / trường:** 4 / 53
- **Giai đoạn triển khai:** GĐ 6
- **Sơ đồ chủ đạo:** CL10, ERD14, SQ13, AC10
- **Sơ đồ khác có liên quan:** CL00, SQ10, AC00, AC07, AC15
- **Yêu cầu chức năng:** FR-PRJ-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-DOC-01; BR-FIN-01 đến 02; BR-INT-01; BR-PUR-01; BR-RSK-01; BR-TIME-02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-08 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Project` | Dự án đề án và kế hoạch đã duyệt | 14 | Project_Code | Project_Status |
| `Project_Task` | Công việc và người chịu trách nhiệm | 14 | — | Project_Task_Status |
| `Project_Milestone` | Mốc và sản phẩm nghiệm thu | 13 | — | Project_Milestone_Status |
| `Timesheet` | Thời gian phân bổ vào công việc | 12 | — | Timesheet_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Project

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Project_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Project_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Project_Start_Date` | date | Có |  |  | Ngày bắt đầu |
| `Project_End_Date` | date | Không |  |  | Ngày kết thúc |
| `Project_Baseline_Version` | int | Có |  |  | Phiên bản kế hoạch gốc được duyệt |
| `Project_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Project_Task

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Project_ID` | uniqueidentifier | Không | FK | Project | Tham chiếu Project |
| `Parent_Task_ID` | uniqueidentifier | Không | FK | Project_Task | Tham chiếu Project_Task |
| `Project_Task_Name` | nvarchar(300) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Project_Task_Due_At` | datetimeoffset(7) | Không |  |  | Thời điểm đến hạn |
| `Project_Task_Progress` | decimal(5,2) | Có |  |  | Tiến độ theo phần trăm |
| `Project_Task_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Project_Milestone

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Project_ID` | uniqueidentifier | Có | FK | Project | Tham chiếu Project |
| `Project_Milestone_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Project_Milestone_Due_Date` | date | Có |  |  | Ngày đến hạn |
| `Project_Milestone_Acceptance_Result` | nvarchar(100) | Không |  |  | Kết luận chấp nhận sau đánh giá |
| `Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |
| `Project_Milestone_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Timesheet

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Project_Task_ID` | uniqueidentifier | Có | FK | Project_Task | Tham chiếu Project_Task |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Timesheet_Work_Date` | date | Có |  |  | Ngày công theo lịch làm việc |
| `Timesheet_Minutes` | int | Có |  |  | Số phút thực hiện |
| `Timesheet_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Project.Owner_User_ID` | `User` (IAM) | Có |
| `Project_Task.Owner_User_ID` | `User` (IAM) | Có |
| `Project_Milestone.Document_ID` | `Document` (DOC) | Không |
| `Timesheet.Employee_ID` | `Employee` (HR) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Budget.Project_ID` → `Project` | FIN | Không |
| `Purchase_Request.Project_ID` → `Project` | PUR | Không |
| `Corrective_Action.Project_Task_ID` → `Project_Task` | RSK | Không |

## Ghi chú từ tài liệu 07

- **CL10:** Liên kết Risk với Incident theo nhiều nhiều là yêu cầu logic; danh mục hiện có chưa có bảng nối trực tiếp.
- **ERD14:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ13:** Hoàn thành công việc không tự đồng nghĩa đã nghiệm thu dự án. Phụ thuộc công việc cần bảng liên kết riêng.
- **AC10:** Quan hệ phụ thuộc công việc không đồng nhất với quan hệ công việc cha con; cần thiết kế bảng phụ thuộc riêng.

## Sơ đồ nguồn

- [CL10 · Dự án rủi ro và khắc phục](../diagrams/mermaid/CL10.mmd)
- [ERD14 · Dự án công việc và thời gian](../diagrams/mermaid/ERD14.mmd)
- [SQ13 · Dự án thay đổi phạm vi và nghiệm thu](../diagrams/mermaid/SQ13.mmd)
- [AC10 · Dự án đề án và nghiệm thu](../diagrams/mermaid/AC10.mmd)
