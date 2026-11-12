# PAY · Tiền lương

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Payroll`
- **Số thực thể / trường:** 5 / 60
- **Giai đoạn triển khai:** GĐ 4
- **Sơ đồ chủ đạo:** CL03, ERD05, SQ03, AC02
- **Sơ đồ khác có liên quan:** AC00
- **Yêu cầu chức năng:** FR-PAY-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-FIN-01 đến 02; BR-INT-01; BR-PAY-01; BR-TIME-01 đến 02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-05 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Salary_Policy` | Chính sách và công thức thu nhập | 13 | Salary_Policy_Code, Salary_Policy_Version_Number | Salary_Policy_Status |
| `Payroll_Period` | Kỳ và phiên bản bảng lương | 12 | Payroll_Period_Code, Payroll_Period_Version_Number | Payroll_Period_Status |
| `Payroll_Line` | Kết quả lương từng nhân viên | 13 | — | — |
| `Payroll_Adjustment` | Điều chỉnh truy lĩnh có liên kết kỳ | 11 | — | Payroll_Adjustment_Status |
| `Payment_Batch` | Lô đề nghị và kết quả trả lương | 11 | — | Payment_Batch_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Salary_Policy

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Salary_Policy_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Salary_Policy_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Salary_Policy_Effective_From` | date | Có |  |  | Ngày hoặc thời điểm bắt đầu áp dụng |
| `Salary_Policy_Effective_To` | date | Không |  |  | Ngày hoặc thời điểm kết thúc áp dụng |
| `Salary_Policy_Formula_Definition` | nvarchar(max) | Có |  |  | Định nghĩa công thức đã kiểm soát |
| `Salary_Policy_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Payroll_Period

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Attendance_Period_ID` | uniqueidentifier | Có | FK | Attendance_Period | Tham chiếu Attendance_Period |
| `Salary_Policy_ID` | uniqueidentifier | Có | FK | Salary_Policy | Tham chiếu Salary_Policy |
| `Payroll_Period_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Payroll_Period_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Payroll_Period_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Payroll_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Payroll_Period_ID` | uniqueidentifier | Có | FK | Payroll_Period | Tham chiếu Payroll_Period |
| `Employee_ID` | uniqueidentifier | Có | FK | Employee | Tham chiếu Employee |
| `Payroll_Line_Gross_Amount` | decimal(19,4) | Có |  |  | Tổng thu nhập trước khấu trừ |
| `Payroll_Line_Deduction_Amount` | decimal(19,4) | Có |  |  | Tổng khoản khấu trừ |
| `Payroll_Line_Net_Amount` | decimal(19,4) | Có |  |  | Số tiền thực lĩnh |
| `Payroll_Line_Input_Snapshot` | nvarchar(max) | Có |  |  | Đầu vào và phiên bản dùng tính kết quả |

### Payroll_Adjustment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Payroll_Line_ID` | uniqueidentifier | Có | FK | Payroll_Line | Tham chiếu Payroll_Line |
| `Payroll_Adjustment_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Payroll_Adjustment_Reason` | nvarchar(1000) | Có |  |  | Lý do hoặc căn cứ xử lý |
| `Payroll_Adjustment_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Payment_Batch

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Payroll_Period_ID` | uniqueidentifier | Có | FK | Payroll_Period | Tham chiếu Payroll_Period |
| `Payment_Batch_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Payment_Batch_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |
| `Payment_Batch_Reconciled_At` | datetimeoffset(7) | Không |  |  | Thời điểm đối soát kết quả |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Payroll_Period.Attendance_Period_ID` | `Attendance_Period` (TIME) | Có |
| `Payroll_Line.Employee_ID` | `Employee` (HR) | Có |

## Ghi chú từ tài liệu 07

- **CL03:** Kỳ lương giữ phiên bản công và công thức. Kỳ đã khóa được điều chỉnh bằng hồ sơ riêng.
- **ERD05:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ03:** Giờ hiện diện, giờ làm thêm đã duyệt và giờ phân bổ dự án là các đại lượng khác nhau.
- **AC02:** Kỳ đã khóa giữ nguyên. Giờ ngoài ca không tự trở thành làm thêm được tính lương.

## Sơ đồ nguồn

- [CL03 · Chấm công và tính lương](../diagrams/mermaid/CL03.mmd)
- [ERD05 · Kỳ lương và điều chỉnh](../diagrams/mermaid/ERD05.mmd)
- [SQ03 · Chốt công tính lương và chi trả](../diagrams/mermaid/SQ03.mmd)
- [AC02 · Từ lượt công tới lương và chi trả](../diagrams/mermaid/AC02.mmd)
