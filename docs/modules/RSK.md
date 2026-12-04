# RSK · Rủi ro, sự cố, khắc phục

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Risk`
- **Số thực thể / trường:** 4 / 49
- **Giai đoạn triển khai:** GĐ 6
- **Sơ đồ chủ đạo:** CL10, ERD15, SQ10, SQ13, AC15
- **Sơ đồ khác có liên quan:** AC00, AC07, AC10
- **Yêu cầu chức năng:** FR-RSK-001 đến 006 (6 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-CASE-01; BR-DATA-03; BR-DOC-01; BR-EML-01 đến 05; BR-FIN-01 đến 02; BR-INT-01; BR-RSK-01; BR-TIME-02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-07 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Risk` | Rủi ro tiềm ẩn và chủ sở hữu | 12 | Risk_Code | Risk_Status |
| `Risk_Assessment` | Đánh giá theo phiên bản tiêu chí | 10 | — | — |
| `Incident` | Sự cố đã xảy ra | 13 | — | Incident_Status |
| `Corrective_Action` | Khắc phục và đánh giá hiệu quả | 14 | — | Corrective_Action_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Risk

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Risk_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Risk_Name` | nvarchar(300) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Risk_Context` | nvarchar(max) | Có |  |  | Bối cảnh nhận diện rủi ro |
| `Risk_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Risk_Assessment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Risk_ID` | uniqueidentifier | Có | FK | Risk | Tham chiếu Risk |
| `Risk_Assessment_Criteria_Version` | nvarchar(50) | Có |  |  | Phiên bản tiêu chí đánh giá |
| `Risk_Assessment_Likelihood` | int | Có |  |  | Khả năng xảy ra theo tiêu chí |
| `Risk_Assessment_Impact` | int | Có |  |  | Mức ảnh hưởng theo bộ tiêu chí |
| `Risk_Assessment_Residual_Level` | nvarchar(50) | Không |  |  | Mức rủi ro sau biện pháp kiểm soát |
| `Risk_Assessment_Assessed_At` | datetimeoffset(7) | Có |  |  | Thời điểm thực hiện đánh giá |

### Incident

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Equipment_ID` | uniqueidentifier | Không | FK | Equipment | Tham chiếu Equipment |
| `Case_ID` | uniqueidentifier | Không | FK | Case | Tham chiếu Case |
| `Incident_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Incident_Description` | nvarchar(max) | Có |  |  | Mô tả nghiệp vụ |
| `Incident_Root_Cause` | nvarchar(max) | Không |  |  | Nguyên nhân gốc của sự cố |
| `Incident_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Corrective_Action

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Risk_ID` | uniqueidentifier | Không | FK | Risk | Tham chiếu Risk |
| `Incident_ID` | uniqueidentifier | Không | FK | Incident | Tham chiếu Incident |
| `Project_Task_ID` | uniqueidentifier | Không | FK | Project_Task | Tham chiếu Project_Task |
| `Owner_User_ID` | uniqueidentifier | Có | FK | User | Tham chiếu User |
| `Corrective_Action_Due_Date` | date | Có |  |  | Ngày đến hạn |
| `Corrective_Action_Effectiveness_Result` | nvarchar(max) | Không |  |  | Kết quả kiểm tra hiệu quả khắc phục |
| `Corrective_Action_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Risk.Owner_User_ID` | `User` (IAM) | Có |
| `Incident.Equipment_ID` | `Equipment` (AST) | Không |
| `Incident.Case_ID` | `Case` (CASE) | Không |
| `Corrective_Action.Project_Task_ID` | `Project_Task` (PRJ) | Không |
| `Corrective_Action.Owner_User_ID` | `User` (IAM) | Có |

## Ghi chú từ tài liệu 07

- **CL10:** Liên kết Risk với Incident theo nhiều nhiều là yêu cầu logic; danh mục hiện có chưa có bảng nối trực tiếp.
- **ERD15:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa. Quan hệ nhiều nhiều Risk và Incident chưa có bảng nối trong danh mục hiện tại.
- **SQ10:** Ghi chú nội bộ không phát cho người gửi. Đóng hành động cần đánh giá hiệu quả; liên kết rủi ro nhiều nhiều cần thiết kế bổ sung.
- **SQ13:** Hoàn thành công việc không tự đồng nghĩa đã nghiệm thu dự án. Phụ thuộc công việc cần bảng liên kết riêng.
- **AC15:** Có thể khởi tạo từ sự cố hoặc khiếu nại. Hoàn thành công việc chưa đủ để đóng hành động nếu chưa kiểm tra hiệu quả.

## Sơ đồ nguồn

- [CL10 · Dự án rủi ro và khắc phục](../diagrams/mermaid/CL10.mmd)
- [ERD15 · Rủi ro sự cố và hành động](../diagrams/mermaid/ERD15.mmd)
- [SQ10 · Khiếu nại và hành động khắc phục](../diagrams/mermaid/SQ10.mmd)
- [SQ13 · Dự án thay đổi phạm vi và nghiệm thu](../diagrams/mermaid/SQ13.mmd)
- [AC15 · Rủi ro và kiểm tra hiệu quả khắc phục](../diagrams/mermaid/AC15.mmd)
