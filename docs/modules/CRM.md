# CRM · Khách hàng

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Customer`
- **Số thực thể / trường:** 4 / 50
- **Giai đoạn triển khai:** GĐ 6
- **Sơ đồ chủ đạo:** CL11, ERD16, SQ07, SQ10, AC05, AC07
- **Sơ đồ khác có liên quan:** CL00, AC00
- **Yêu cầu chức năng:** FR-CRM-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CASE-01; BR-DATA-03; BR-DOC-01; BR-EML-01 đến 05; BR-HR-01; BR-RSK-01; BR-TIME-02; BR-WF-01 đến 02

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Customer` | Vai trò khách hàng trên đối tác | 11 | — | Customer_Status |
| `Contact` | Người liên hệ và địa chỉ gửi | 12 | — | Contact_Status |
| `Opportunity` | Cơ hội và giá trị dự kiến | 14 | — | Opportunity_Status |
| `Interaction` | Lịch sử tương tác theo khách hàng | 13 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Customer

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Partner_ID` | uniqueidentifier | Có | FK | Partner | Tham chiếu Partner |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Customer_Segment` | nvarchar(100) | Không |  |  | Nhóm khách hàng |
| `Customer_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Contact

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Partner_ID` | uniqueidentifier | Có | FK | Partner | Tham chiếu Partner |
| `Contact_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Contact_Email` | nvarchar(320) | Không |  |  | Địa chỉ thư điện tử |
| `Contact_Phone` | nvarchar(30) | Không |  |  | Số điện thoại |
| `Contact_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Opportunity

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Customer_ID` | uniqueidentifier | Có | FK | Customer | Tham chiếu Customer |
| `Opportunity_Name` | nvarchar(300) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Opportunity_Stage` | nvarchar(50) | Có |  |  | Giai đoạn cơ hội |
| `Opportunity_Expected_Amount` | decimal(19,4) | Không |  |  | Giá trị cơ hội dự kiến |
| `Opportunity_Probability` | decimal(5,2) | Không |  |  | Xác suất cơ hội theo phần trăm |
| `Opportunity_Expected_Close_Date` | date | Không |  |  | Ngày dự kiến kết thúc cơ hội |
| `Opportunity_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Interaction

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Customer_ID` | uniqueidentifier | Có | FK | Customer | Tham chiếu Customer |
| `Contact_ID` | uniqueidentifier | Không | FK | Contact | Tham chiếu Contact |
| `Email_Message_ID` | uniqueidentifier | Không | FK | Email_Message | Tham chiếu Email_Message |
| `Interaction_Type` | nvarchar(30) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Interaction_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Interaction_Result` | nvarchar(max) | Không |  |  | Kết quả xử lý |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Customer.Partner_ID` | `Partner` (PUR) | Có |
| `Customer.Owner_User_ID` | `User` (IAM) | Có |
| `Contact.Partner_ID` | `Partner` (PUR) | Có |
| `Interaction.Email_Message_ID` | `Email_Message` (EML) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Case.Customer_ID` → `Customer` | CASE | Không |
| `Email_Recipient.Contact_ID` → `Contact` | EML | Không |

## Ghi chú từ tài liệu 07

- **CL11:** Giá trị cơ hội không đồng nghĩa doanh thu. SLA có lịch và điều kiện tạm dừng; ghi chú nội bộ tách quyền.
- **ERD16:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ07:** Sửa nội dung, tệp hoặc danh sách sau duyệt phải duyệt lại. Xem trước theo từng người, không gửi tệp cá nhân chung.
- **SQ10:** Ghi chú nội bộ không phát cho người gửi. Đóng hành động cần đánh giá hiệu quả; liên kết rủi ro nhiều nhiều cần thiết kế bổ sung.
- **AC05:** Gửi thử có đánh dấu riêng và không hoàn tất đợt gửi chính. Sửa từ mẫu không sửa mẫu gốc.
- **AC07:** Đóng khiếu nại và đóng hành động khắc phục là kết quả riêng; hành động chưa đạt vẫn được theo dõi sau phản hồi khiếu nại. Luồng đánh giá hiệu quả xem AC15.

## Sơ đồ nguồn

- [CL11 · Khách hàng và hồ sơ khiếu nại](../diagrams/mermaid/CL11.mmd)
- [ERD16 · Khách hàng và tương tác](../diagrams/mermaid/ERD16.mmd)
- [SQ07 · Soạn xem trước và duyệt email](../diagrams/mermaid/SQ07.mmd)
- [SQ10 · Khiếu nại và hành động khắc phục](../diagrams/mermaid/SQ10.mmd)
- [AC05 · Soạn và phát hành thông báo email](../diagrams/mermaid/AC05.mmd)
- [AC07 · Khiếu nại sự cố và hành động khắc phục](../diagrams/mermaid/AC07.mmd)
