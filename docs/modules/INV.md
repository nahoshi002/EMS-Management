# INV · Vật tư và kho

> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).
> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.

- **Schema SQL:** `Inventory`
- **Số thực thể / trường:** 8 / 98
- **Giai đoạn triển khai:** GĐ 5
- **Sơ đồ chủ đạo:** CL06, ERD08, SQ04, SQ12, AC03, AC09
- **Sơ đồ khác có liên quan:** AC00
- **Yêu cầu chức năng:** FR-INV-001 đến 008 (8 mã)
- **Quy tắc trên sơ đồ chủ đạo:** BR-DATA-03; BR-DOC-01; BR-FIN-01 đến 02; BR-INT-01; BR-INV-01 đến 02; BR-PUR-01; BR-WF-01 đến 02
- **Quyết định còn mở liên quan:** NV-06 (xem docs/decisions/open-decisions.md)

## Thực thể

| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |
| --- | --- | --- | --- | --- |
| `Item` | Danh mục vật tư và mặt hàng | 12 | Item_Code | Item_Status |
| `Warehouse` | Kho và đơn vị quản lý | 11 | Warehouse_Code | Warehouse_Status |
| `Stock_Lot` | Lô vật tư | 11 | — | Stock_Lot_Quality_Status |
| `Stock_Movement` | Chứng từ biến động kho | 13 | — | Stock_Movement_Status |
| `Stock_Movement_Line` | Dòng số lượng theo đơn vị cơ sở | 13 | — | — |
| `Stock_Reservation` | Giữ chỗ cho đơn vị và nghiệp vụ | 14 | — | Stock_Reservation_Status |
| `Stock_Balance` | Số dư vật lý phục vụ khóa đồng thời | 12 | — | — |
| `Stock_Count` | Đợt kiểm kê và chênh lệch | 12 | — | Stock_Count_Status |

## Trường nghiệp vụ

Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).

### Item

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Item_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Item_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Item_Base_Unit` | nvarchar(30) | Có |  |  | Đơn vị tính cơ sở |
| `Item_Tracking_Type` | nvarchar(30) | Có |  |  | Theo dõi theo lượng lô hoặc số sê-ri |
| `Item_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Warehouse

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Department_ID` | uniqueidentifier | Có | FK | Department | Tham chiếu Department |
| `Warehouse_Code` | nvarchar(30) | Có | UK theo phạm vi |  | Mã nghiệp vụ duy nhất trong phạm vi quy định |
| `Warehouse_Name` | nvarchar(200) | Có |  |  | Tên hiển thị nghiệp vụ |
| `Warehouse_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Stock_Lot

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Item_ID` | uniqueidentifier | Có | FK | Item | Tham chiếu Item |
| `Stock_Lot_Number` | nvarchar(100) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Stock_Lot_Expiry_Date` | date | Không |  |  | Ngày hết hạn của lô |
| `Stock_Lot_Quality_Status` | nvarchar(30) | Có |  |  | Trạng thái chất lượng và cách ly |

### Stock_Movement

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Warehouse_ID` | uniqueidentifier | Có | FK | Warehouse | Tham chiếu Warehouse |
| `Destination_Warehouse_ID` | uniqueidentifier | Không | FK | Warehouse | Tham chiếu Warehouse |
| `Stock_Movement_Type` | nvarchar(30) | Có |  |  | Loại nghiệp vụ theo danh mục |
| `Stock_Movement_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Stock_Movement_Occurred_At` | datetimeoffset(7) | Có |  |  | Thời điểm sự kiện xảy ra |
| `Stock_Movement_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Stock_Movement_Line

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Stock_Movement_ID` | uniqueidentifier | Có | FK | Stock_Movement | Tham chiếu Stock_Movement |
| `Item_ID` | uniqueidentifier | Có | FK | Item | Tham chiếu Item |
| `Stock_Lot_ID` | uniqueidentifier | Không | FK | Stock_Lot | Tham chiếu Stock_Lot |
| `Stock_Movement_Line_Quantity` | decimal(18,4) | Có |  |  | Số lượng theo đơn vị nghiệp vụ |
| `Stock_Movement_Line_Unit_Price` | decimal(19,4) | Không |  |  | Đơn giá theo tiền tệ liên quan |
| `Stock_Movement_Line_Source_Line_ID` | uniqueidentifier | Không |  |  | Định danh dòng chứng từ nguồn |

### Stock_Reservation

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Warehouse_ID` | uniqueidentifier | Có | FK | Warehouse | Tham chiếu Warehouse |
| `Item_ID` | uniqueidentifier | Có | FK | Item | Tham chiếu Item |
| `Stock_Lot_ID` | uniqueidentifier | Không | FK | Stock_Lot | Tham chiếu Stock_Lot |
| `Stock_Reservation_Quantity` | decimal(18,4) | Có |  |  | Số lượng theo đơn vị nghiệp vụ |
| `Stock_Reservation_Source_Type` | nvarchar(80) | Có |  |  | Loại chứng từ nguồn từ danh mục cho phép |
| `Stock_Reservation_Source_ID` | uniqueidentifier | Có |  |  | Định danh chứng từ nguồn |
| `Stock_Reservation_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |

### Stock_Balance

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Warehouse_ID` | uniqueidentifier | Có | FK | Warehouse | Tham chiếu Warehouse |
| `Item_ID` | uniqueidentifier | Có | FK | Item | Tham chiếu Item |
| `Stock_Lot_ID` | uniqueidentifier | Không | FK | Stock_Lot | Tham chiếu Stock_Lot |
| `Stock_Balance_Physical_Quantity` | decimal(18,4) | Có |  |  | Số lượng tồn vật lý |
| `Stock_Balance_Reserved_Quantity` | decimal(18,4) | Có |  |  | Số lượng đã giữ chỗ |

### Stock_Count

| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |
| --- | --- | --- | --- | --- | --- |
| `Warehouse_ID` | uniqueidentifier | Có | FK | Warehouse | Tham chiếu Warehouse |
| `Stock_Count_Number` | nvarchar(50) | Có |  |  | Số giấy hoặc chứng từ theo phạm vi quy định |
| `Stock_Count_Count_Date` | date | Có |  |  | Ngày kiểm kê |
| `Stock_Count_Status` | nvarchar(30) | Có |  |  | Trạng thái nghiệp vụ theo vòng đời đã định nghĩa |
| `Result_Document_ID` | uniqueidentifier | Không | FK | Document | Tham chiếu Document |

## Liên kết đa loại (không tạo FK)

- `Stock_Reservation.Stock_Reservation_Source_Type`
- `Stock_Reservation.Stock_Reservation_Source_ID`

## Phụ thuộc khóa ngoại với phân hệ khác

**Phân hệ này tham chiếu tới**

| FK | Tới | Bắt buộc |
| --- | --- | --- |
| `Warehouse.Department_ID` | `Department` (ORG) | Có |
| `Stock_Count.Result_Document_ID` | `Document` (DOC) | Không |

**Phân hệ khác tham chiếu vào**

| FK | Từ phân hệ | Bắt buộc |
| --- | --- | --- |
| `Equipment.Item_ID` → `Item` | AST | Không |
| `Purchase_Request_Line.Item_ID` → `Item` | PUR | Không |
| `Purchase_Order_Line.Item_ID` → `Item` | PUR | Không |
| `Goods_Receipt.Stock_Movement_ID` → `Stock_Movement` | PUR | Không |

## Ghi chú từ tài liệu 07

- **CL06:** Ghi chứng từ và cập nhật số dư trong cùng giao dịch. Chặn cấp vật tư hết hạn hoặc bị cách ly.
- **ERD08:** Đường liền biểu diễn khóa ngoại có trong sổ dữ liệu. Chỉ hiển thị các trường chính để đọc sơ đồ; danh mục quan hệ đi kèm giữ đầy đủ các khóa.
- **SQ04:** Thanh toán tạm ứng theo điều khoản được duyệt là nhánh riêng; nhận một phần không đóng toàn bộ đơn mua.
- **SQ12:** Danh mục hiện có Stock_Count ở mức đầu đợt; dòng kiểm kê cần bổ sung trong thiết kế vật lý.
- **AC03:** Nhập kho chuyển thành tài sản phải liên kết nguồn để tránh ghi giá trị hai lần. Tạm ứng thực hiện theo nhánh điều khoản đã duyệt riêng.
- **AC09:** Không sửa trực tiếp số tồn. Giao dịch phát sinh trong thời gian kiểm kê phải được đối chiếu theo mốc.

## Sơ đồ nguồn

- [CL06 · Vật tư tồn kho và giữ chỗ](../diagrams/mermaid/CL06.mmd)
- [ERD08 · Vật tư kho và số dư](../diagrams/mermaid/ERD08.mmd)
- [SQ04 · Mua sắm nhận từng phần và đối chiếu chi](../diagrams/mermaid/SQ04.mmd)
- [SQ12 · Kiểm kê và điều chỉnh số dư kho](../diagrams/mermaid/SQ12.mmd)
- [AC03 · Nhu cầu mua nhận hàng và thanh toán](../diagrams/mermaid/AC03.mmd)
- [AC09 · Kiểm kê và điều chỉnh kho](../diagrams/mermaid/AC09.mmd)
