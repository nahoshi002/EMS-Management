# FIN · Ngân sách, thanh toán, công nợ

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Finance`
- **Số thực thể / trường:** 7 / 89
- **Giai đoạn triển khai:** GĐ 5
- **Sơ đồ chủ đạo:** CL04, ERD06, SQ03, SQ04, AC02, AC03
- **Sơ đồ khác có liên quan:** SQ02, SQ09, SQ12, SQ13, AC00, AC01, AC06, AC09, AC10, AC15
- **Yêu cầu chức năng:** FR-FIN-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-FIN-01 đến 02; BR-INT-01; BR-INV-01 đến 02; BR-PAY-01; BR-PUR-01; BR-TIME-01 đến 02; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-05 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Budget` | Ngân sách theo kỳ và phạm vi | 15 | Budget_Code, Budget_Version_Number | Budget_Status |
| `Budget_Line` | Khoản mục ngân sách | 11 | — | — |
| `Budget_Reservation` | Cam kết ngân sách theo chứng từ | 13 | — | Budget_Reservation_Status |
| `Finance_Request` | Đề nghị chi tạm ứng hoàn ứng | 14 | — | Finance_Request_Status |
| `Payment` | Thanh toán thực tế có đối soát | 14 | — | Payment_Status |
| `Debt` | Khoản phải thu hoặc phải trả | 15 | — | Debt_Status |
| `Debt_Settlement` | Phân bổ khoản chi vào công nợ | 7 | — | — |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Budget

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Department_ID` | uniqueidentifier | Không | FK | Department | Tham chiếu Department |
| `Project_ID` | uniqueidentifier | Không | FK | Project | Tham chiếu Project |
| `Budget_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Budget_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Budget_Start_Date` | date | Có |  |  | Ngày bắt đầu |
| `Budget_End_Date` | date | Có |  |  | Ngày kết thúc |
| `Budget_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Budget_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Budget_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Budget_ID` | uniqueidentifier | Có | FK | Budget | Tham chiếu Budget |
| `Budget_Line_Category_Code` | nvarchar(50) | Có |  |  | Mã khoản mục |
| `Budget_Line_Approved_Amount` | decimal(19,4) | Có |  |  | Ngân sách được duyệt |
| `Budget_Line_Adjustment_Amount` | decimal(19,4) | Có |  |  | Số tiền điều chỉnh được duyệt |

### Budget_Reservation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Budget_Line_ID` | uniqueidentifier | Có | FK | Budget_Line | Tham chiếu Budget_Line |
| `Budget_Reservation_Source_Type` | nvarchar(80) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Budget_Reservation_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Budget_Reservation_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Budget_Reservation_Released_Amount` | decimal(19,4) | Có |  |  | Phần cam kết ngân sách đã giải phóng |
| `Budget_Reservation_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Finance_Request

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Employee_ID` | uniqueidentifier | Không | FK | Employee | Tham chiếu Employee |
| `Partner_ID` | uniqueidentifier | Không | FK | Partner | Tham chiếu Partner |
| `Finance_Request_Type` | nvarchar(50) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Finance_Request_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Finance_Request_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Finance_Request_Due_Date` | date | Không |  |  | Ngày đến hạn |
| `Finance_Request_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Payment

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Finance_Request_ID` | uniqueidentifier | Không | FK | Finance_Request | Tham chiếu Finance_Request |
| `Partner_ID` | uniqueidentifier | Không | FK | Partner | Tham chiếu Partner |
| `Payment_Reference` | nvarchar(100) | Có |  |  | Số tham chiếu giao dịch |
| `Payment_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Payment_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Payment_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Payment_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Debt

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Partner_ID` | uniqueidentifier | Có | FK | Partner | Tham chiếu Partner |
| `Debt_Source_Type` | nvarchar(80) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Debt_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Debt_Type` | nvarchar(20) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Debt_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Debt_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Debt_Due_Date` | date | Có |  |  | Ngày đến hạn |
| `Debt_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Debt_Settlement

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Debt_ID` | uniqueidentifier | Có | FK | Debt | Tham chiếu Debt |
| `Payment_ID` | uniqueidentifier | Có | FK | Payment | Tham chiếu Payment |
| `Debt_Settlement_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |

## Liên kết đa loại (không tạo FK)

- `Budget_Reservation.Budget_Reservation_Source_Type`
- `Budget_Reservation.Budget_Reservation_Source_ID`
- `Debt.Debt_Source_Type`
- `Debt.Debt_Source_ID`

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Budget.Department_ID` | `Department` (ORG) | Không |
| `Budget.Project_ID` | `Project` (PRJ) | Không |
| `Finance_Request.Employee_ID` | `Employee` (HR) | Không |
| `Finance_Request.Partner_ID` | `Partner` (PUR) | Không |
| `Payment.Partner_ID` | `Partner` (PUR) | Không |
| `Debt.Partner_ID` | `Partner` (PUR) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Purchase_Request_Line.Budget_Line_ID` → `Budget_Line` | PUR | Không |
| `Purchase_Order_Line.Budget_Line_ID` → `Budget_Line` | PUR | Không |

## Ghi chú từ tài liệu 07

- **CL04:** Service điều phối giao dịch giữ ngân sách, chi trả và đối soát. Các thao tác service là đề xuất thiết kế từ SRS.
- **ERD06:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ03:** Giờ hiện diện, giờ làm thêm đã duyệt và giờ phân bổ dự án là các đại lượng khác nhau.
- **SQ04:** Thanh toán tạm ứng theo điều khoản được duyệt là nhánh riêng; nhận một phần không đóng toàn bộ đơn mua.
- **AC02:** Kỳ đã khóa giữ nguyên. Giờ ngoài ca không tự trở thành làm thêm được tính lương.
- **AC03:** Nhập kho chuyển thành tài sản phải liên kết nguồn để tránh ghi giá trị hai lần. Tạm ứng thực hiện theo nhánh điều khoản đã duyệt riêng.

## Sơ đồ nguồn

- [CL04 · Ngân sách thanh toán và công nợ](../diagrams/mermaid/CL04.mmd)
- [ERD06 · Ngân sách thu chi và công nợ](../diagrams/mermaid/ERD06.mmd)
- [SQ03 · Chốt công tính lương và chi trả](../diagrams/mermaid/SQ03.mmd)
- [SQ04 · Mua sắm nhận từng phần và đối chiếu chi](../diagrams/mermaid/SQ04.mmd)
- [AC02 · Từ lượt công tới lương và chi trả](../diagrams/mermaid/AC02.mmd)
- [AC03 · Nhu cầu mua nhận hàng và thanh toán](../diagrams/mermaid/AC03.mmd)
