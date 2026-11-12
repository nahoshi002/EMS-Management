# TRN · Đào tạo

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Training`
- **Số thực thể / trường:** 2 / 26
- **Giai đoạn triển khai:** GĐ 3
- **Sơ đồ chủ đạo:** CL02, ERD13, SQ09, AC06
- **Sơ đồ khác có liên quan:** SQ01, AC00, AC01
- **Yêu cầu chức năng:** FR-TRN-001 đến 006 (6 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CER-01; BR-DATA-03; BR-FIN-01 đến 02; BR-HR-01; BR-INT-01; BR-WF-01 đến 02

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Training_Course` | Kế hoạch lớp và chương trình học | 13 | Training_Course_Code | Training_Course_Status |
| `Training_Enrollment` | Tham gia và kết quả từng người | 13 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Training_Course

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Training_Course_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Training_Course_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Training_Course_Start_At` | datetimeoffset(7) | Có |  |  | Thời điểm bắt đầu |
| `Training_Course_End_At` | datetimeoffset(7) | Có |  |  | Thời điểm kết thúc |
| `Training_Course_Budget_Amount` | decimal(19,4) | Không |  |  | Dự toán chi phí |
| `Training_Course_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Training_Enrollment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Training_Course_ID` | uniqueidentifier | Có | FK | Training_Course | Tham chiếu Training_Course |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Training_Enrollment_Attendance_Result` | nvarchar(50) | Không |  |  | Kết quả tham gia hoặc điểm danh |
| `Training_Enrollment_Completion_Result` | nvarchar(50) | Không |  |  | Kết quả hoàn thành khóa học |
| `Training_Enrollment_Assessment_Result` | nvarchar(100) | Không |  |  | Kết quả kiểm tra hoặc đánh giá |
| `Employee_Credential_ID` | uniqueidentifier | Không | FK | Employee_Credential | Tham chiếu Employee_Credential |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Training_Enrollment.Employee_ID` | `Employee` (HR) | Có |
| `Training_Enrollment.Employee_Credential_ID` | `Employee_Credential` (CER) | Không |

## Ghi chú từ tài liệu 07

- **CL02:** Tham gia, hoàn thành, đạt kết quả và có chứng chỉ hợp lệ là các kết quả khác nhau.
- **ERD13:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ09:** Người kiêm nhiệm được đánh giá theo từng vị trí và thời điểm tham chiếu.
- **AC06:** Ghi nhận giờ học hoặc hoàn thành khóa không tự xác nhận chứng chỉ hợp lệ.

## Sơ đồ nguồn

- [CL02 · Nhân sự năng lực và đào tạo](../diagrams/mermaid/CL02.mmd)
- [ERD13 · Đào tạo và kết quả](../diagrams/mermaid/ERD13.mmd)
- [SQ09 · Đào tạo và ghi nhận chứng chỉ hợp lệ](../diagrams/mermaid/SQ09.mmd)
- [AC06 · Đào tạo và đáp ứng yêu cầu năng lực](../diagrams/mermaid/AC06.mmd)
