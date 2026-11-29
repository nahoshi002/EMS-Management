# PUR · Mua sắm

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Purchase`
- **Số thực thể / trường:** 11 / 136
- **Giai đoạn triển khai:** GĐ 1 (Partner) và GĐ 5 (phần còn lại)
- **Sơ đồ chủ đạo:** CL05, ERD09, ERD10, SQ04, AC03
- **Sơ đồ khác có liên quan:** AC00, AC04, AC10
- **Yêu cầu chức năng:** FR-PUR-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-FIN-01 đến 02; BR-INT-01; BR-INV-01 đến 02; BR-PUR-01; BR-WF-01 đến 02

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Partner` | Tổ chức cá nhân dùng chung | 13 | Partner_Code | Partner_Status |
| `Supplier` | Vai trò nhà cung cấp của đối tác | 10 | — | Supplier_Status |
| `Purchase_Request` | Nhu cầu mua có nguồn ngân sách | 12 | — | Purchase_Request_Status |
| `Purchase_Request_Line` | Dòng nhu cầu mua | 13 | — | — |
| `Supplier_Quotation` | Báo giá và điều kiện | 14 | — | Supplier_Quotation_Status |
| `Purchase_Order` | Đơn mua có phiên bản và hợp đồng | 14 | Purchase_Order_Version_Number | Purchase_Order_Status |
| `Purchase_Order_Line` | Dòng hàng hóa hoặc dịch vụ | 13 | — | — |
| `Goods_Receipt` | Phiếu nhận hàng và nghiệm thu | 11 | — | Goods_Receipt_Status |
| `Goods_Receipt_Line` | Khối lượng nhận từng dòng mua | 11 | — | — |
| `Service_Acceptance` | Nghiệm thu dịch vụ không qua kho | 11 | — | Service_Acceptance_Status |
| `Supplier_Invoice` | Hóa đơn nguồn đối chiếu thanh toán | 14 | — | Supplier_Invoice_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Partner

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Partner_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Partner_Name` | nvarchar(300) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Partner_Type` | nvarchar(30) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Partner_Tax_Number` | nvarchar(50) | Không |  |  | Mã số thuế |
| `Partner_Email` | nvarchar(320) | Không |  |  | Địa chỉ thư điện tử |
| `Partner_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Supplier

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Partner_ID` | uniqueidentifier | Có | FK | Partner | Tham chiếu Partner |
| `Supplier_Rating` | nvarchar(100) | Không |  |  | Đánh giá nhà cung cấp |
| `Supplier_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Purchase_Request

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Department_ID` | uniqueidentifier | Có | FK | Department | Tham chiếu Department |
| `Project_ID` | uniqueidentifier | Không | FK | Project | Tham chiếu Project |
| `Purchase_Request_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Purchase_Request_Reason` | nvarchar(1000) | Có |  |  | Lý do hoặc căn cứ xử lý |
| `Purchase_Request_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Purchase_Request_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Purchase_Request_ID` | uniqueidentifier | Có | FK | Purchase_Request | Tham chiếu Purchase_Request |
| `Item_ID` | uniqueidentifier | Không | FK | Item | Tham chiếu Item |
| `Purchase_Request_Line_Description` | nvarchar(500) | Có |  |  | Mô tả nghiệp vụ |
| `Purchase_Request_Line_Quantity` | decimal(18,4) | Có |  |  | Số lượng theo đơn vị nghiệp vụ |
| `Purchase_Request_Line_Estimated_Amount` | decimal(19,4) | Có |  |  | Giá trị dự toán |
| `Budget_Line_ID` | uniqueidentifier | Không | FK | Budget_Line | Tham chiếu Budget_Line |

### Supplier_Quotation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Supplier_ID` | uniqueidentifier | Có | FK | Supplier | Tham chiếu Supplier |
| `Purchase_Request_ID` | uniqueidentifier | Có | FK | Purchase_Request | Tham chiếu Purchase_Request |
| `Supplier_Quotation_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Supplier_Quotation_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Supplier_Quotation_Valid_To` | date | Không |  |  | Ngày kết thúc hiệu lực ghi trên hồ sơ |
| `Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |
| `Supplier_Quotation_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Purchase_Order

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Supplier_ID` | uniqueidentifier | Có | FK | Supplier | Tham chiếu Supplier |
| `Purchase_Request_ID` | uniqueidentifier | Không | FK | Purchase_Request | Tham chiếu Purchase_Request |
| `Purchase_Order_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Purchase_Order_Version_Number` | int | Có | UK theo phạm vi |  | Số phiên bản duy nhất theo hồ sơ cha và phạm vi |
| `Purchase_Order_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Contract_Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |
| `Purchase_Order_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Purchase_Order_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Purchase_Order_ID` | uniqueidentifier | Có | FK | Purchase_Order | Tham chiếu Purchase_Order |
| `Item_ID` | uniqueidentifier | Không | FK | Item | Tham chiếu Item |
| `Purchase_Order_Line_Description` | nvarchar(500) | Có |  |  | Mô tả nghiệp vụ |
| `Purchase_Order_Line_Quantity` | decimal(18,4) | Có |  |  | Số lượng theo đơn vị nghiệp vụ |
| `Purchase_Order_Line_Unit_Price` | decimal(19,4) | Có |  |  | Đơn giá theo tiền tệ liên quan |
| `Budget_Line_ID` | uniqueidentifier | Không | FK | Budget_Line | Tham chiếu Budget_Line |

### Goods_Receipt

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Purchase_Order_ID` | uniqueidentifier | Có | FK | Purchase_Order | Tham chiếu Purchase_Order |
| `Stock_Movement_ID` | uniqueidentifier | Không | FK | Stock_Movement | Tham chiếu Stock_Movement |
| `Goods_Receipt_Received_At` | datetimeoffset(7) | Có |  |  | Thời điểm nhận hàng |
| `Goods_Receipt_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Goods_Receipt_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Goods_Receipt_ID` | uniqueidentifier | Có | FK | Goods_Receipt | Tham chiếu Goods_Receipt |
| `Purchase_Order_Line_ID` | uniqueidentifier | Có | FK | Purchase_Order_Line | Tham chiếu Purchase_Order_Line |
| `Goods_Receipt_Line_Accepted_Quantity` | decimal(18,4) | Có |  |  | Số lượng đã nhận đạt yêu cầu |
| `Goods_Receipt_Line_Rejected_Quantity` | decimal(18,4) | Có |  |  | Số lượng bị từ chối nhận |

### Service_Acceptance

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Purchase_Order_Line_ID` | uniqueidentifier | Có | FK | Purchase_Order_Line | Tham chiếu Purchase_Order_Line |
| `Service_Acceptance_Accepted_Amount` | decimal(19,4) | Có |  |  | Giá trị được nghiệm thu |
| `Document_ID` | uniqueidentifier | Có | FK | Document | Tham chiếu Document |
| `Service_Acceptance_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Supplier_Invoice

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Supplier_ID` | uniqueidentifier | Có | FK | Supplier | Tham chiếu Supplier |
| `Purchase_Order_ID` | uniqueidentifier | Không | FK | Purchase_Order | Tham chiếu Purchase_Order |
| `Supplier_Invoice_Number` | nvarchar(100) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Supplier_Invoice_Issued_Date` | date | Có |  |  | Ngày cấp giấy |
| `Supplier_Invoice_Amount` | decimal(19,4) | Có |  |  | Số tiền theo đơn vị tiền tệ liên quan |
| `Supplier_Invoice_Currency_Code` | char(3) | Có |  |  | Mã tiền tệ theo danh mục dùng chung |
| `Supplier_Invoice_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Purchase_Request.Department_ID` | `Department` (ORG) | Có |
| `Purchase_Request.Project_ID` | `Project` (PRJ) | Không |
| `Purchase_Request_Line.Item_ID` | `Item` (INV) | Không |
| `Purchase_Request_Line.Budget_Line_ID` | `Budget_Line` (FIN) | Không |
| `Supplier_Quotation.Document_ID` | `Document` (DOC) | Không |
| `Purchase_Order.Contract_Document_ID` | `Document` (DOC) | Không |
| `Purchase_Order_Line.Item_ID` | `Item` (INV) | Không |
| `Purchase_Order_Line.Budget_Line_ID` | `Budget_Line` (FIN) | Không |
| `Goods_Receipt.Stock_Movement_ID` | `Stock_Movement` (INV) | Không |
| `Service_Acceptance.Document_ID` | `Document` (DOC) | Có |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Finance_Request.Partner_ID` → `Partner` | FIN | Không |
| `Payment.Partner_ID` → `Partner` | FIN | Không |
| `Debt.Partner_ID` → `Partner` | FIN | Có |
| `Customer.Partner_ID` → `Partner` | CRM | Có |
| `Contact.Partner_ID` → `Partner` | CRM | Có |

## Ghi chú từ tài liệu 07

- **CL05:** Đối chiếu thanh toán dựa trên đơn mua, nhận hàng hoặc nghiệm thu và hóa đơn; tạm ứng là luồng riêng.
- **ERD09:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **ERD10:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ04:** Thanh toán tạm ứng theo điều khoản được duyệt là nhánh riêng; nhận một phần không đóng toàn bộ đơn mua.
- **AC03:** Nhập kho chuyển thành tài sản phải liên kết nguồn để tránh ghi giá trị hai lần. Tạm ứng thực hiện theo nhánh điều khoản đã duyệt riêng.

## Sơ đồ nguồn

- [CL05 · Mua sắm và nhận hàng](../diagrams/mermaid/CL05.mmd)
- [ERD09 · Nhu cầu báo giá và đơn mua](../diagrams/mermaid/ERD09.mmd)
- [ERD10 · Nhận hàng nghiệm thu và hóa đơn](../diagrams/mermaid/ERD10.mmd)
- [SQ04 · Mua sắm nhận từng phần và đối chiếu chi](../diagrams/mermaid/SQ04.mmd)
- [AC03 · Nhu cầu mua nhận hàng và thanh toán](../diagrams/mermaid/AC03.mmd)
