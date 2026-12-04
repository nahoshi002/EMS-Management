# DOC · Tài liệu và văn bản

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Document`
- **Số thực thể / trường:** 4 / 43
- **Giai đoạn triển khai:** GĐ 1
- **Sơ đồ chủ đạo:** CL09, ERD11, SQ11, AC08
- **Sơ đồ khác có liên quan:** CL00, CL08, SQ05, SQ07, SQ12, SQ13, AC00, AC04, AC05, AC07, AC09, AC10, AC12, AC13, AC15
- **Yêu cầu chức năng:** FR-DOC-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-01 đến 03; BR-DOC-01; BR-IAM-01 đến 02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-03, KT-04 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Document` | Siêu dữ liệu văn bản tài liệu | 12 | Document_Code | Document_Status |
| `Document_Version` | Phiên bản bất biến của tệp | 13 | Document_Version_Version_Number | — |
| `Document_Link` | Liên kết hồ sơ nghiệp vụ theo danh mục tài nguyên | 11 | — | — |
| `Document_Read` | Xác nhận đã đọc đúng phiên bản | 7 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Document

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Document_Code` | nvarchar(80) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Document_Name` | nvarchar(300) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Document_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Document_Classification` | nvarchar(30) | Có |  |  | Mức phân loại và phạm vi hạn chế |
| `Document_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Document_Version

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Document_ID` | uniqueidentifier | Có | FK | Document | Tham chiếu Document |
| `Document_Version_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Document_Version_Storage_Key` | nvarchar(500) | Có |  |  | Khóa đối tượng tại kho tệp riêng |
| `Document_Version_File_Name` | nvarchar(300) | Có |  |  | Tên tệp gốc |
| `Document_Version_Mime_Type` | nvarchar(150) | Có |  |  | Loại nội dung tệp đã xác thực |
| `Document_Version_Size_Bytes` | bigint | Có |  |  | Kích thước tệp theo byte |
| `Document_Version_Checksum` | char(64) | Có |  |  | Mã kiểm tra toàn vẹn SHA256 |
| `Document_Version_Effective_From` | date | Không |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Document_Version_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |

### Document_Link

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Document_ID` | uniqueidentifier | Có | FK | Document | Tham chiếu Document |
| `Document_Link_Source_Type` | nvarchar(100) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Document_Link_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Document_Link_Access_Policy` | nvarchar(100) | Có |  |  | Chính sách truy cập liên kết hồ sơ |

### Document_Read

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Document_Version_ID` | uniqueidentifier | Có | FK | Document_Version | Tham chiếu Document_Version |
| `User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Document_Read_Read_At` | datetimeoffset(7) | Có |  |  | Thời điểm xác nhận đã đọc trong EMS |

## Liên kết đa loại (không tạo FK)

- `Document_Link.Document_Link_Source_Type`
- `Document_Link.Document_Link_Source_ID`

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Document_Read.User_ID` | `User` (IAM) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Employee_Contract.Document_ID` → `Document` | HR | Không |
| `Employee_Decision.Document_ID` → `Document` | HR | Không |
| `Offboarding_Task.Evidence_Document_ID` → `Document` | HR | Không |
| `Equipment_Certificate_Document.Document_Version_ID` → `Document_Version` | EQC | Có |
| `Stock_Count.Result_Document_ID` → `Document` | INV | Không |
| `Supplier_Quotation.Document_ID` → `Document` | PUR | Không |
| `Purchase_Order.Contract_Document_ID` → `Document` | PUR | Không |
| `Service_Acceptance.Document_ID` → `Document` | PUR | Có |
| `Employee_Credential.Document_ID` → `Document` | CER | Không |
| `Project_Milestone.Document_ID` → `Document` | PRJ | Không |

## Ghi chú từ tài liệu 07

- **CL09:** Workflow_Instance.Resource_ID và Document_Link.Source_ID là liên kết đa loại; không phải khóa ngoại cố định tới Document.
- **ERD11:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ11:** Bản phát hành giữ nguyên nội dung; thay đổi bằng phiên bản hoặc văn bản thay thế.
- **AC08:** Phê duyệt nghiệp vụ, ký và phát hành có trạng thái riêng. Bản cũ vẫn truy xuất được.

## Sơ đồ nguồn

- [CL09 · Tài liệu và quy trình phê duyệt](../diagrams/mermaid/CL09.mmd)
- [ERD11 · Tài liệu và bằng chứng](../diagrams/mermaid/ERD11.mmd)
- [SQ11 · Phát hành và tải văn bản đúng quyền](../diagrams/mermaid/SQ11.mmd)
- [AC08 · Phát hành văn bản và xác nhận đã đọc](../diagrams/mermaid/AC08.mmd)
