# EML · Email và thông báo

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Communication`
- **Số thực thể / trường:** 8 / 101
- **Giai đoạn triển khai:** GĐ 1 (Outbox_Event), GĐ 2 (Notification, Email_Message, Email_Attempt), GĐ 3 (mẫu, chiến dịch)
- **Sơ đồ chủ đạo:** CL12, ERD19, ERD20, SQ07, SQ08, AC05, AC14
- **Sơ đồ khác có liên quan:** SQ10, AC00, AC04, AC07
- **Yêu cầu chức năng:** FR-EML-001 đến 012 (12 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-DOC-01; BR-EML-01 đến 05; BR-HR-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-04 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Email_Template` | Mã mẫu và phạm vi sử dụng | 11 | Email_Template_Code | Email_Template_Status |
| `Email_Template_Version` | Nội dung mẫu đã kiểm soát phiên bản | 13 | Email_Template_Version_Version_Number | Email_Template_Version_Status |
| `Email_Campaign` | Đợt gửi và ảnh chụp phê duyệt | 13 | — | Email_Campaign_Status |
| `Email_Recipient` | Danh sách chốt của đợt gửi | 13 | — | Email_Recipient_Status |
| `Email_Message` | Thư thực tế riêng từng người | 14 | — | Email_Message_Status |
| `Email_Attempt` | Lần gọi dịch vụ email và kết quả | 10 | — | — |
| `Outbox_Event` | Sự kiện gửi bền vững chung giao dịch | 14 | — | Outbox_Event_State |
| `Notification` | Thông báo nội bộ theo người | 13 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Email_Template

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Template_Code` | nvarchar(50) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Email_Template_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Email_Template_Module_Code` | nvarchar(30) | Có |  |  | Mã phân hệ áp dụng |
| `Email_Template_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Email_Template_Version

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Template_ID` | uniqueidentifier | Có | FK | Email_Template | Tham chiếu Email_Template |
| `Email_Template_Version_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Email_Template_Version_Subject` | nvarchar(500) | Có |  |  | Tiêu đề thư |
| `Email_Template_Version_Body` | nvarchar(max) | Có |  |  | Nội dung văn bản hoặc email |
| `Email_Template_Version_Allowed_Variables` | nvarchar(max) | Có |  |  | Danh sách biến được phép dùng trong mẫu |
| `Email_Template_Version_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Email_Campaign

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Template_Version_ID` | uniqueidentifier | Không | FK | Email_Template_Version | Tham chiếu Email_Template_Version |
| `Email_Campaign_Subject` | nvarchar(500) | Có |  |  | Tiêu đề thư |
| `Email_Campaign_Body` | nvarchar(max) | Có |  |  | Nội dung văn bản hoặc email |
| `Email_Campaign_Scheduled_At` | datetimeoffset(7) | Không |  |  | Thời điểm dự kiến gửi hoặc thực hiện |
| `Email_Campaign_Approved_Content_Hash` | char(64) | Không |  |  | Mã kiểm tra nội dung người nhận và tệp đã duyệt |
| `Email_Campaign_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Email_Recipient

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Campaign_ID` | uniqueidentifier | Có | FK | Email_Campaign | Tham chiếu Email_Campaign |
| `Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `Contact_ID` | uniqueidentifier | Không | FK | Contact | Tham chiếu Contact |
| `Email_Recipient_Address` | nvarchar(320) | Có |  |  | Địa chỉ liên hệ |
| `Email_Recipient_Personalization_Snapshot` | nvarchar(max) | Có |  |  | Giá trị biến đã chốt theo người nhận |
| `Email_Recipient_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Email_Message

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Campaign_ID` | uniqueidentifier | Có | FK | Email_Campaign | Tham chiếu Email_Campaign |
| `Email_Recipient_ID` | uniqueidentifier | Có | FK | Email_Recipient | Tham chiếu Email_Recipient |
| `Email_Message_Rendered_Subject` | nvarchar(500) | Có |  |  | Tiêu đề thực tế sau điền biến |
| `Email_Message_Rendered_Body` | nvarchar(max) | Có |  |  | Nội dung thực tế sau điền biến |
| `Email_Message_Attachment_Snapshot` | nvarchar(max) | Không |  |  | Danh sách phiên bản tệp thực tế của thư |
| `Email_Message_Provider_Message_ID` | nvarchar(300) | Không |  |  | Mã thư do dịch vụ gửi cấp |
| `Email_Message_Status` | nvarchar(40) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Email_Attempt

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Email_Message_ID` | uniqueidentifier | Có | FK | Email_Message | Tham chiếu Email_Message |
| `Email_Attempt_Attempt_Number` | int | Có |  |  | Số thứ tự lần gửi |
| `Email_Attempt_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Email_Attempt_Result` | nvarchar(40) | Có |  |  | Kết quả xử lý |
| `Email_Attempt_Provider_Response_Code` | nvarchar(50) | Không |  |  | Mã phản hồi từ dịch vụ |
| `Email_Attempt_Error_Summary` | nvarchar(1000) | Không |  |  | Tóm tắt lỗi đã loại thông tin bí mật |

### Outbox_Event

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Outbox_Event_Source_Type` | nvarchar(100) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Outbox_Event_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Outbox_Event_Deduplication_Key` | nvarchar(300) | Có |  |  | Khóa chống tạo trùng theo nghiệp vụ |
| `Outbox_Event_Payload` | nvarchar(max) | Có |  |  | Nội dung trao đổi hoặc công việc |
| `Outbox_Event_State` | nvarchar(30) | Có |  |  | Trạng thái xử lý công việc nền |
| `Outbox_Event_Next_Attempt_At` | datetimeoffset(7) | Không |  |  | Thời điểm thử xử lý tiếp theo |
| `Outbox_Event_Lease_Until` | datetimeoffset(7) | Không |  |  | Thời điểm hết khóa nhận xử lý công việc |

### Notification

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Notification_Source_Type` | nvarchar(100) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Notification_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Notification_Title` | nvarchar(300) | Có |  |  | Tiêu đề thông báo |
| `Notification_Read_At` | datetimeoffset(7) | Không |  |  | Thời điểm xác nhận đã đọc trong EMS |
| `Notification_Deduplication_Key` | nvarchar(300) | Có |  |  | Khóa chống tạo trùng theo nghiệp vụ |

## Liên kết đa loại (không tạo FK)

- `Outbox_Event.Outbox_Event_Source_Type`
- `Outbox_Event.Outbox_Event_Source_ID`
- `Notification.Notification_Source_Type`
- `Notification.Notification_Source_ID`

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Email_Recipient.Employee_ID` | `Employee` (HR) | Không |
| `Email_Recipient.Contact_ID` | `Contact` (CRM) | Không |
| `Notification.User_ID` | `User` (IAM) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Interaction.Email_Message_ID` → `Email_Message` | CRM | Không |

## Ghi chú từ tài liệu 07

- **CL12:** Nội dung và người nhận được chốt khi duyệt. Outbox liên kết nguồn theo loại và mã; lỗi kết quả chưa rõ cần đối soát.
- **ERD19:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **ERD20:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Outbox_Event.Source_ID là liên kết đa loại, nên không vẽ thành khóa ngoại tới Email_Message.
- **SQ07:** Sửa nội dung, tệp hoặc danh sách sau duyệt phải duyệt lại. Xem trước theo từng người, không gửi tệp cá nhân chung.
- **SQ08:** Tiếp nhận không đồng nghĩa phát thành công hoặc đã đọc. Không bảo đảm tuyệt đối chỉ gửi một lần qua dịch vụ ngoài.
- **AC05:** Gửi thử có đánh dấu riêng và không hoàn tất đợt gửi chính. Sửa từ mẫu không sửa mẫu gốc.
- **AC14:** Sự kiện xác nhận phát có thể tới sau và chỉ cập nhật khi nhà cung cấp hỗ trợ. Lỗi chưa rõ không tự gửi lại vô điều kiện. Xử lý callback là giao dịch độc lập, xem SQ08.

## Sơ đồ nguồn

- [CL12 · Mẫu email thư cá nhân và xử lý nền](../diagrams/mermaid/CL12.mmd)
- [ERD19 · Mẫu đợt gửi và thư thực tế](../diagrams/mermaid/ERD19.mmd)
- [ERD20 · Outbox thông báo và lần gửi](../diagrams/mermaid/ERD20.mmd)
- [SQ07 · Soạn xem trước và duyệt email](../diagrams/mermaid/SQ07.mmd)
- [SQ08 · Worker gửi email và xử lý kết quả chưa rõ](../diagrams/mermaid/SQ08.mmd)
- [AC05 · Soạn và phát hành thông báo email](../diagrams/mermaid/AC05.mmd)
- [AC14 · Xử lý hàng đợi email và đối soát](../diagrams/mermaid/AC14.mmd)
