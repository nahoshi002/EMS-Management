# IAM · Người dùng và phân quyền

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Security`
- **Số thực thể / trường:** 7 / 76
- **Giai đoạn triển khai:** GĐ 1
- **Sơ đồ chủ đạo:** CL01, ERD02, SQ00, SQ02, SQ11, AC12
- **Sơ đồ khác có liên quan:** CL00, ERD00, SQ01, SQ06, AC00, AC01, AC08, AC11, AC13
- **Yêu cầu chức năng:** FR-IAM-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-01 đến 03; BR-DOC-01; BR-FIN-01 đến 02; BR-HR-01; BR-IAM-01 đến 02; BR-INT-01; BR-INV-02; BR-ORG-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** KT-01, NV-01 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `User` | Tài khoản độc lập hồ sơ nhân viên | 12 | — | User_Status |
| `Role` | Vai trò nghiệp vụ | 10 | Role_Code | Role_Status |
| `Permission` | Tài nguyên và hành động | 11 | Permission_Code | — |
| `User_Role` | Vai trò người dùng có phạm vi | 13 | — | — |
| `Role_Permission` | Quyền được cấp cho vai trò | 10 | — | — |
| `Delegation` | Ủy quyền xử lý theo thời hạn | 13 | — | Delegation_Status |
| `Session_Revocation` | Dấu thu hồi phiên và quyền | 7 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### User

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `User_Login_Name` | nvarchar(200) | Có |  |  | Tên hoặc địa chỉ đăng nhập |
| `User_Identity_Subject` | nvarchar(300) | Không |  |  | Mã định danh từ hệ thống xác thực |
| `User_Type` | nvarchar(30) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `User_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Role

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Role_Code` | nvarchar(50) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Role_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Role_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Permission

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Permission_Code` | nvarchar(100) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Permission_Resource` | nvarchar(100) | Có |  |  | Tên tài nguyên được cấp quyền |
| `Permission_Action` | nvarchar(50) | Có |  |  | Hành động nghiệp vụ |
| `Permission_Sensitive_Field` | nvarchar(100) | Không |  |  | Trường nhạy cảm cần quyền riêng |

### User_Role

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Role_ID` | uniqueidentifier | Có | FK | Role | Tham chiếu Role |
| `User_Role_Scope_Type` | nvarchar(30) | Có |  |  | Loại phạm vi quyền hoặc ủy quyền |
| `User_Role_Scope_ID` | uniqueidentifier | Không |  |  | Định danh đơn vị hoặc đối tượng giới hạn quyền |
| `User_Role_Effective_From` | datetimeoffset(7) | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `User_Role_Effective_To` | datetimeoffset(7) | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |

### Role_Permission

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Role_ID` | uniqueidentifier | Có | FK | Role | Tham chiếu Role |
| `Permission_ID` | uniqueidentifier | Có | FK | Permission | Tham chiếu Permission |
| `Role_Permission_Scope_Policy` | nvarchar(100) | Có |  |  | Chính sách giới hạn phạm vi quyền |

### Delegation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `From_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `To_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Delegation_Scope_Type` | nvarchar(50) | Có |  |  | Loại phạm vi quyền hoặc ủy quyền |
| `Delegation_Effective_From` | datetimeoffset(7) | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Delegation_Effective_To` | datetimeoffset(7) | Có |  |  | Ngày hoặc thời điểm kết thúc áp dụng |
| `Delegation_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Session_Revocation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Session_Revocation_Revoked_At` | datetimeoffset(7) | Có |  |  | Thời điểm có hiệu lực thu hồi phiên |
| `Session_Revocation_Reason` | nvarchar(500) | Có |  |  | Lý do hoặc căn cứ xử lý |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `User.Employee_ID` | `Employee` (HR) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Employee_Evaluation.Evaluator_User_ID` → `User` | HR | Có |
| `Offboarding_Task.Owner_User_ID` → `User` | HR | Có |
| `Equipment_Booking.Requested_By_User_ID` → `User` | AST | Có |
| `Equipment_Certificate.Reviewer_User_ID` → `User` | EQC | Không |
| `Document_Read.User_ID` → `User` | DOC | Có |
| `Project.Owner_User_ID` → `User` | PRJ | Có |
| `Project_Task.Owner_User_ID` → `User` | PRJ | Có |
| `Risk.Owner_User_ID` → `User` | RSK | Có |
| `Corrective_Action.Owner_User_ID` → `User` | RSK | Có |
| `Customer.Owner_User_ID` → `User` | CRM | Có |
| `Case.Owner_User_ID` → `User` | CASE | Không |
| `Notification.User_ID` → `User` | EML | Có |
| `Workflow_Task.Assigned_User_ID` → `User` | SYS | Có |
| `Workflow_Task.Delegation_ID` → `Delegation` | SYS | Không |
| `Audit_Log.Actor_User_ID` → `User` | SYS | Không |

## Ghi chú từ tài liệu 07

- **CL01:** Quyền hành động được kết hợp phạm vi công ty hồ sơ và trường. Một nhân viên có tối đa một tài khoản đang hoạt động là ràng buộc nghiệp vụ theo thời gian.
- **ERD02:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ00:** API kiểm tra quyền dù người gọi bỏ qua giao diện. 202 chỉ xác nhận tiếp nhận công việc nền.
- **SQ02:** Khóa tài khoản không xóa hồ sơ lao động, công nợ hay lịch sử bàn giao.
- **SQ11:** Bản phát hành giữ nguyên nội dung; thay đổi bằng phiên bản hoặc văn bản thay thế.
- **AC12:** Mỗi nhánh từ chối kết thúc yêu cầu hiện tại. Người quản trị kỹ thuật không mặc nhiên có quyền lương hoặc hồ sơ hạn chế.

## Sơ đồ nguồn

- [CL01 · Tổ chức tài khoản và phân quyền](../diagrams/mermaid/CL01.mmd)
- [ERD02 · Người dùng và quyền](../diagrams/mermaid/ERD02.mmd)
- [SQ00 · Một thao tác nghiệp vụ từ Web hoặc App](../diagrams/mermaid/SQ00.mmd)
- [SQ02 · Nghỉ việc thu hồi quyền và lưu lịch sử](../diagrams/mermaid/SQ02.mmd)
- [SQ11 · Phát hành và tải văn bản đúng quyền](../diagrams/mermaid/SQ11.mmd)
- [AC12 · Kiểm tra quyền tại API và tải dữ liệu](../diagrams/mermaid/AC12.mmd)
