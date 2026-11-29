# ORG · Cơ cấu tổ chức

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Organization`
- **Số thực thể / trường:** 4 / 49
- **Giai đoạn triển khai:** GĐ 1
- **Sơ đồ chủ đạo:** CL01, ERD01, SQ01, SQ02, AC11
- **Sơ đồ khác có liên quan:** CL00, ERD00, AC00, AC01
- **Yêu cầu chức năng:** FR-ORG-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CER-01; BR-DATA-01 đến 03; BR-FIN-01 đến 02; BR-HR-01; BR-IAM-01 đến 02; BR-INT-01; BR-INV-02; BR-ORG-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-01 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Company` | Pháp nhân và phạm vi quản lý | 10 | Company_Code | Company_Status |
| `Branch` | Chi nhánh và địa điểm | 11 | Branch_Code | Branch_Status |
| `Department` | Cơ cấu tổ chức có hiệu lực | 15 | Department_Code | Department_Status |
| `Position` | Vị trí và định biên | 13 | Position_Code | Position_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Company

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Company_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Company_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Company_Time_Zone` | nvarchar(80) | Có |  |  | Múi giờ hiển thị và chuẩn hóa ngày |
| `Company_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Branch

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Branch_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Branch_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Branch_Address` | nvarchar(500) | Không |  |  | Địa chỉ liên hệ |
| `Branch_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Department

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Branch_ID` | uniqueidentifier | Không | FK | Branch | Tham chiếu Branch |
| `Parent_Department_ID` | uniqueidentifier | Không | FK | Department | Tham chiếu Department |
| `Department_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Department_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Department_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Department_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |
| `Manager_Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `Department_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Position

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Department_ID` | uniqueidentifier | Có | FK | Department | Tham chiếu Department |
| `Position_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Position_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Position_Headcount` | int | Có |  |  | Số vị trí định biên |
| `Position_Description` | nvarchar(max) | Không |  |  | Mô tả nghiệp vụ |
| `Position_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Department.Manager_Employee_ID` | `Employee` (HR) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Employee_Assignment.Position_ID` → `Position` | HR | Có |
| `Employee_Assignment.Department_ID` → `Department` | HR | Có |
| `Budget.Department_ID` → `Department` | FIN | Không |
| `Equipment_Assignment.Department_ID` → `Department` | AST | Có |
| `Warehouse.Department_ID` → `Department` | INV | Có |
| `Purchase_Request.Department_ID` → `Department` | PUR | Có |
| `Position_Requirement.Position_ID` → `Position` | CER | Có |

## Ghi chú từ tài liệu 07

- **CL01:** Quyền hành động được kết hợp phạm vi công ty hồ sơ và trường. Một nhân viên có tối đa một tài khoản đang hoạt động là ràng buộc nghiệp vụ theo thời gian.
- **ERD01:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ01:** Việc cấp quyền và giao thiết bị do vai trò được giao thực hiện theo checklist; không tự mở toàn bộ quyền của nhân viên.
- **SQ02:** Khóa tài khoản không xóa hồ sơ lao động, công nợ hay lịch sử bàn giao.
- **AC11:** Không sửa tên đơn vị lịch sử của chứng từ phát hành; quy trình đang chạy giữ phiên bản đã xác định.

## Sơ đồ nguồn

- [CL01 · Tổ chức tài khoản và phân quyền](../diagrams/mermaid/CL01.mmd)
- [ERD01 · Cơ cấu tổ chức](../diagrams/mermaid/ERD01.mmd)
- [SQ01 · Tiếp nhận nhân viên và giao nguồn lực](../diagrams/mermaid/SQ01.mmd)
- [SQ02 · Nghỉ việc thu hồi quyền và lưu lịch sử](../diagrams/mermaid/SQ02.mmd)
- [AC11 · Thay đổi cơ cấu có ngày hiệu lực](../diagrams/mermaid/AC11.mmd)
