# SYS · Nền tảng: quy trình duyệt, nhật ký, tích hợp

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Platform`
- **Số thực thể / trường:** 7 / 87
- **Giai đoạn triển khai:** GĐ 1
- **Sơ đồ chủ đạo:** CL09, CL12, ERD21, SQ00, SQ08, SQ11, AC00, AC12
- **Sơ đồ khác có liên quan:** SQ01, SQ02, SQ03, SQ04, SQ05, SQ06, SQ07, SQ09, SQ10, SQ12, SQ13, AC01, AC02, AC03, AC04, AC05, AC06, AC07, AC08, AC09, AC10, AC11, AC13, AC14, AC15
- **Yêu cầu chức năng:** FR-SYS-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CASE-01; BR-CER-01; BR-DATA-01 đến 03; BR-DOC-01; BR-EML-01 đến 05; BR-EQC-01 đến 07; BR-FIN-01 đến 02; BR-HR-01; BR-IAM-01 đến 02; BR-INT-01; BR-INV-01 đến 02; BR-ORG-01; BR-PAY-01; BR-PUR-01; BR-RSK-01; BR-TIME-01 đến 02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-02 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Workflow_Definition` | Loại quy trình và mã nghiệp vụ | 11 | Workflow_Definition_Code | Workflow_Definition_Status |
| `Workflow_Version` | Bản định nghĩa bước và điều kiện | 12 | Workflow_Version_Version_Number | Workflow_Version_Status |
| `Workflow_Instance` | Quy trình đang chạy gắn bản nguồn | 12 | — | Workflow_Instance_Status |
| `Workflow_Task` | Bước giao xử lý và quyết định | 15 | — | Workflow_Task_Status |
| `Audit_Log` | Dấu vết bất biến nghiệp vụ | 11 | — | — |
| `Import_Batch` | Lô nhập và lỗi theo dòng | 13 | — | Import_Batch_Status |
| `Integration_Message` | Trao đổi tích hợp và đối soát | 13 | — | Integration_Message_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Workflow_Definition

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Workflow_Definition_Code` | nvarchar(50) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Workflow_Definition_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Workflow_Definition_Resource_Type` | nvarchar(100) | Có |  |  | Loại hồ sơ nguồn từ danh mục cho phép |
| `Workflow_Definition_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Workflow_Version

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Workflow_Definition_ID` | uniqueidentifier | Có | FK | Workflow_Definition | Tham chiếu Workflow_Definition |
| `Workflow_Version_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Workflow_Version_Definition` | nvarchar(max) | Có |  |  | Nội dung cấu hình có cấu trúc và phiên bản |
| `Workflow_Version_Effective_From` | datetimeoffset(7) | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Workflow_Version_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Workflow_Instance

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Workflow_Version_ID` | uniqueidentifier | Có | FK | Workflow_Version | Tham chiếu Workflow_Version |
| `Workflow_Instance_Resource_Type` | nvarchar(100) | Có |  |  | Loại hồ sơ nguồn từ danh mục cho phép |
| `Workflow_Instance_Resource_ID` | uniqueidentifier | Có |  |  | Định danh hồ sơ nguồn theo loại tài nguyên |
| `Workflow_Instance_Resource_Version` | nvarchar(100) | Có |  |  | Phiên bản hồ sơ được đưa vào quy trình |
| `Workflow_Instance_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Workflow_Task

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Workflow_Instance_ID` | uniqueidentifier | Có | FK | Workflow_Instance | Tham chiếu Workflow_Instance |
| `Assigned_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Delegation_ID` | uniqueidentifier | Không | FK | Delegation | Tham chiếu Delegation |
| `Workflow_Task_Step_Code` | nvarchar(50) | Có |  |  | Mã bước trong phiên bản quy trình |
| `Workflow_Task_Decision` | nvarchar(30) | Không |  |  | Kết quả duyệt từ chối hoặc trả bổ sung |
| `Workflow_Task_Reason` | nvarchar(1000) | Không |  |  | Lý do hoặc căn cứ xử lý |
| `Workflow_Task_Decided_At` | datetimeoffset(7) | Không |  |  | Thời điểm ra quyết định |
| `Workflow_Task_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Audit_Log

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Actor_User_ID` | uniqueidentifier | Không | FK | User | Tham chiếu User |
| `Audit_Log_Resource_Type` | nvarchar(100) | Có |  |  | Loại hồ sơ nguồn từ danh mục cho phép |
| `Audit_Log_Resource_ID` | uniqueidentifier | Không |  |  | Định danh hồ sơ nguồn theo loại tài nguyên |
| `Audit_Log_Action` | nvarchar(100) | Có |  |  | Hành động nghiệp vụ |
| `Audit_Log_Before_After` | nvarchar(max) | Không |  |  | Dữ liệu trước sau thay đổi đã lọc thông tin bí mật |
| `Audit_Log_Correlation_ID` | nvarchar(100) | Có |  |  | Mã đối chiếu chuỗi xử lý |
| `Audit_Log_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |

### Import_Batch

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Import_Batch_Type` | nvarchar(100) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Import_Batch_Source_Hash` | char(64) | Có |  |  | Mã kiểm tra tệp hoặc lô nguồn |
| `Import_Batch_Rows_Total` | int | Có |  |  | Tổng số dòng của lô nhập |
| `Import_Batch_Rows_Accepted` | int | Có |  |  | Số dòng nhập thành công |
| `Import_Batch_Error_File_Key` | nvarchar(500) | Không |  |  | Khóa tệp báo lỗi từng dòng nhập |
| `Import_Batch_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Integration_Message

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Integration_Message_System_Code` | nvarchar(100) | Có |  |  | Mã hệ thống tích hợp |
| `Integration_Message_External_Event_ID` | nvarchar(200) | Có |  |  | Mã sự kiện tại hệ thống ngoài |
| `Integration_Message_Direction` | nvarchar(20) | Có |  |  | Chiều nhận hoặc gửi tích hợp |
| `Integration_Message_Payload_Hash` | char(64) | Có |  |  | Mã kiểm tra nội dung nguồn |
| `Integration_Message_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |
| `Integration_Message_Retry_Count` | int | Có |  |  | Số lần thử lại đã thực hiện |

## Liên kết đa loại (không tạo FK)

- `Workflow_Definition.Workflow_Definition_Resource_Type`
- `Workflow_Instance.Workflow_Instance_Resource_Type`
- `Workflow_Instance.Workflow_Instance_Resource_ID`
- `Audit_Log.Audit_Log_Resource_Type`
- `Audit_Log.Audit_Log_Resource_ID`

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Workflow_Task.Assigned_User_ID` | `User` (IAM) | Có |
| `Workflow_Task.Delegation_ID` | `Delegation` (IAM) | Không |
| `Audit_Log.Actor_User_ID` | `User` (IAM) | Không |

## Ghi chú từ tài liệu 07

- **CL09:** Workflow_Instance.Resource_ID và Document_Link.Source_ID là liên kết đa loại; không phải khóa ngoại cố định tới Document.
- **CL12:** Nội dung và người nhận được chốt khi duyệt. Outbox liên kết nguồn theo loại và mã; lỗi kết quả chưa rõ cần đối soát.
- **ERD21:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ00:** API kiểm tra quyền dù người gọi bỏ qua giao diện. 202 chỉ xác nhận tiếp nhận công việc nền.
- **SQ08:** Tiếp nhận không đồng nghĩa phát thành công hoặc đã đọc. Không bảo đảm tuyệt đối chỉ gửi một lần qua dịch vụ ngoài.
- **SQ11:** Bản phát hành giữ nguyên nội dung; thay đổi bằng phiên bản hoặc văn bản thay thế.
- **AC00:** Ba nhánh là lựa chọn nhóm nghiệp vụ. Một thao tác không bắt buộc chạy qua tất cả phân hệ. ORG IAM là nền tảng quyền và tổ chức.
- **AC12:** Mỗi nhánh từ chối kết thúc yêu cầu hiện tại. Người quản trị kỹ thuật không mặc nhiên có quyền lương hoặc hồ sơ hạn chế.

## Sơ đồ nguồn

- [CL09 · Tài liệu và quy trình phê duyệt](../diagrams/mermaid/CL09.mmd)
- [CL12 · Mẫu email thư cá nhân và xử lý nền](../diagrams/mermaid/CL12.mmd)
- [ERD21 · Phê duyệt nhật ký và tích hợp](../diagrams/mermaid/ERD21.mmd)
- [SQ00 · Một thao tác nghiệp vụ từ Web hoặc App](../diagrams/mermaid/SQ00.mmd)
- [SQ08 · Worker gửi email và xử lý kết quả chưa rõ](../diagrams/mermaid/SQ08.mmd)
- [SQ11 · Phát hành và tải văn bản đúng quyền](../diagrams/mermaid/SQ11.mmd)
- [AC00 · Hoạt động tổng thể và các nhóm nghiệp vụ](../diagrams/mermaid/AC00.mmd)
- [AC12 · Kiểm tra quyền tại API và tải dữ liệu](../diagrams/mermaid/AC12.mmd)
