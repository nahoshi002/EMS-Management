# CER · Bằng cấp, chứng chỉ

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Human_Resource`
- **Số thực thể / trường:** 3 / 39
- **Giai đoạn triển khai:** GĐ 3
- **Sơ đồ chủ đạo:** CL02, ERD12, SQ09, AC06
- **Sơ đồ khác có liên quan:** AC00
- **Yêu cầu chức năng:** FR-CER-001 đến 006 (6 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CER-01; BR-DATA-03; BR-FIN-01 đến 02; BR-HR-01; BR-INT-01; BR-WF-01 đến 02

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Credential_Type` | Loại bằng cấp và quy tắc hiệu lực | 11 | Credential_Type_Code | Credential_Type_Status |
| `Employee_Credential` | Văn bằng và chứng chỉ cá nhân | 16 | — | Employee_Credential_Verification_Status |
| `Position_Requirement` | Yêu cầu năng lực theo vị trí | 12 | Position_Requirement_Version_Number | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Credential_Type

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Credential_Type_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Credential_Type_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Credential_Type_Expiry_Required` | bit | Có |  |  | Loại hồ sơ yêu cầu có hạn dùng |
| `Credential_Type_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Employee_Credential

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Credential_Type_ID` | uniqueidentifier | Có | FK | Credential_Type | Tham chiếu Credential_Type |
| `Employee_Credential_Number` | nvarchar(150) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Employee_Credential_Issuer` | nvarchar(300) | Có |  |  | Tổ chức cấp hoặc thực hiện |
| `Employee_Credential_Valid_From` | date | Có |  |  | Ngày bắt đầu hiệu lực ghi trên hồ sơ |
| `Employee_Credential_Valid_To` | date | Không |  |  | Ngày kết thúc hiệu lực ghi trên hồ sơ |
| `Employee_Credential_No_Expiry` | bit | Có |  |  | Hồ sơ không thời hạn khi loại cho phép |
| `Employee_Credential_Verification_Status` | nvarchar(30) | Có |  |  | Trạng thái kiểm tra xác minh hồ sơ |
| `Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |

### Position_Requirement

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Position_ID` | uniqueidentifier | Có | FK | Position | Tham chiếu Position |
| `Credential_Type_ID` | uniqueidentifier | Có | FK | Credential_Type | Tham chiếu Credential_Type |
| `Position_Requirement_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Position_Requirement_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Position_Requirement_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Employee_Credential.Employee_ID` | `Employee` (HR) | Có |
| `Employee_Credential.Document_ID` | `Document` (DOC) | Không |
| `Position_Requirement.Position_ID` | `Position` (ORG) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Training_Enrollment.Employee_Credential_ID` → `Employee_Credential` | TRN | Không |

## Ghi chú từ tài liệu 07

- **CL02:** Tham gia, hoàn thành, đạt kết quả và có chứng chỉ hợp lệ là các kết quả khác nhau.
- **ERD12:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ09:** Người kiêm nhiệm được đánh giá theo từng vị trí và thời điểm tham chiếu.
- **AC06:** Ghi nhận giờ học hoặc hoàn thành khóa không tự xác nhận chứng chỉ hợp lệ.

## Sơ đồ nguồn

- [CL02 · Nhân sự năng lực và đào tạo](../diagrams/mermaid/CL02.mmd)
- [ERD12 · Bằng cấp và yêu cầu vị trí](../diagrams/mermaid/ERD12.mmd)
- [SQ09 · Đào tạo và ghi nhận chứng chỉ hợp lệ](../diagrams/mermaid/SQ09.mmd)
- [AC06 · Đào tạo và đáp ứng yêu cầu năng lực](../diagrams/mermaid/AC06.mmd)
