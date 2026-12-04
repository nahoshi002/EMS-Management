# CASE · Yêu cầu, khiếu nại và SLA

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Service`
- **Số thực thể / trường:** 4 / 47
- **Giai đoạn triển khai:** GĐ 6
- **Sơ đồ chủ đạo:** CL11, ERD17, SQ10, AC07
- **Sơ đồ khác có liên quan:** CL00, ERD00, AC00
- **Yêu cầu chức năng:** FR-CASE-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CASE-01; BR-DATA-03; BR-DOC-01; BR-EML-01 đến 05; BR-RSK-01; BR-TIME-02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-09 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Case` | Đơn từ phản ánh và khiếu nại | 16 | — | Case_Status |
| `Case_Activity` | Trao đổi và kết quả xử lý | 9 | — | — |
| `SLA_Policy` | Quy tắc và lịch tính thời hạn | 13 | SLA_Policy_Code, SLA_Policy_Version_Number | — |
| `SLA_Event` | Sự kiện tính hoặc dừng thời hạn | 9 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Case

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Customer_ID` | uniqueidentifier | Không | FK | Customer | Tham chiếu Customer |
| `Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `Case_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Case_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Case_Priority` | nvarchar(30) | Có |  |  | Mức ưu tiên xử lý |
| `Owner_User_ID` | uniqueidentifier | Không | FK | User | Tham chiếu User |
| `Case_Classification` | nvarchar(30) | Có |  |  | Mức phân loại và phạm vi hạn chế |
| `Case_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |
| `SLA_Policy_ID` | uniqueidentifier | Không | FK | SLA_Policy | Tham chiếu SLA_Policy |

### Case_Activity

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Case_ID` | uniqueidentifier | Có | FK | Case | Tham chiếu Case |
| `Case_Activity_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Case_Activity_Visibility` | nvarchar(30) | Có |  |  | Phạm vi công khai hoặc ghi chú nội bộ |
| `Case_Activity_Content` | nvarchar(max) | Có |  |  | Nội dung trao đổi hoặc xử lý |
| `Case_Activity_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |

### SLA_Policy

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `SLA_Policy_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `SLA_Policy_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `SLA_Policy_Response_Minutes` | int | Có |  |  | Thời hạn phản hồi theo phút làm việc |
| `SLA_Policy_Resolution_Minutes` | int | Có |  |  | Thời hạn giải quyết theo phút làm việc |
| `SLA_Policy_Calendar_Definition` | nvarchar(max) | Có |  |  | Lịch làm việc dùng tính SLA |
| `SLA_Policy_Pause_States` | nvarchar(max) | Có |  |  | Những trạng thái được phép dừng tính SLA |

### SLA_Event

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Case_ID` | uniqueidentifier | Có | FK | Case | Tham chiếu Case |
| `SLA_Policy_ID` | uniqueidentifier | Có | FK | SLA_Policy | Tham chiếu SLA_Policy |
| `SLA_Event_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `SLA_Event_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `SLA_Event_Reason` | nvarchar(1000) | Không |  |  | Lý do hoặc căn cứ xử lý |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Case.Customer_ID` | `Customer` (CRM) | Không |
| `Case.Employee_ID` | `Employee` (HR) | Không |
| `Case.Owner_User_ID` | `User` (IAM) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Incident.Case_ID` → `Case` | RSK | Không |

## Ghi chú từ tài liệu 07

- **CL11:** Giá trị cơ hội không đồng nghĩa doanh thu. SLA có lịch và điều kiện tạm dừng; ghi chú nội bộ tách quyền.
- **ERD17:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ10:** Ghi chú nội bộ không phát cho người gửi. Đóng hành động cần đánh giá hiệu quả; liên kết rủi ro nhiều nhiều cần thiết kế bổ sung.
- **AC07:** Đóng khiếu nại và đóng hành động khắc phục là kết quả riêng; hành động chưa đạt vẫn được theo dõi sau phản hồi khiếu nại. Luồng đánh giá hiệu quả xem AC15.

## Sơ đồ nguồn

- [CL11 · Khách hàng và hồ sơ khiếu nại](../diagrams/mermaid/CL11.mmd)
- [ERD17 · Yêu cầu khiếu nại và SLA](../diagrams/mermaid/ERD17.mmd)
- [SQ10 · Khiếu nại và hành động khắc phục](../diagrams/mermaid/SQ10.mmd)
- [AC07 · Khiếu nại sự cố và hành động khắc phục](../diagrams/mermaid/AC07.mmd)
