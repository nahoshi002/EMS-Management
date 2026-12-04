# Danh mục phân hệ

Mỗi tệp tóm tắt thực thể, trường nghiệp vụ, FK xuyên phân hệ, sơ đồ và mã yêu cầu của một phân hệ.
AI agent đọc tệp của phân hệ trước khi sửa mã thuộc phân hệ đó.

| Mã | Phân hệ | Schema SQL | Thực thể | Trường | Giai đoạn |
| --- | --- | --- | --- | --- | --- |
| [ORG](ORG.md) | Cơ cấu tổ chức | `Organization` | 4 | 49 | GĐ 1 |
| [IAM](IAM.md) | Người dùng và phân quyền | `Security` | 7 | 76 | GĐ 1 |
| [HR](HR.md) | Hồ sơ nhân sự | `Human_Resource` | 6 | 81 | GĐ 1 (Employee, Employee_Assignment) và GĐ 3 (phần còn lại) |
| [TIME](TIME.md) | Chấm công và nghỉ phép | `Attendance` | 7 | 84 | GĐ 4 |
| [PAY](PAY.md) | Tiền lương | `Payroll` | 5 | 60 | GĐ 4 |
| [FIN](FIN.md) | Ngân sách, thanh toán, công nợ | `Finance` | 7 | 89 | GĐ 5 |
| [AST](AST.md) | Tài sản và thiết bị | `Asset` | 5 | 63 | GĐ 2 |
| [EQC](EQC.md) | Kiểm định, hiệu chuẩn thiết bị | `Asset` | 5 | 71 | GĐ 2 |
| [INV](INV.md) | Vật tư và kho | `Inventory` | 8 | 98 | GĐ 5 |
| [PUR](PUR.md) | Mua sắm | `Purchase` | 11 | 136 | GĐ 1 (Partner) và GĐ 5 (phần còn lại) |
| [DOC](DOC.md) | Tài liệu và văn bản | `Document` | 4 | 43 | GĐ 1 |
| [CER](CER.md) | Bằng cấp, chứng chỉ | `Human_Resource` | 3 | 39 | GĐ 3 |
| [TRN](TRN.md) | Đào tạo | `Training` | 2 | 26 | GĐ 3 |
| [PRJ](PRJ.md) | Dự án, đề án | `Project` | 4 | 53 | GĐ 6 |
| [RSK](RSK.md) | Rủi ro, sự cố, khắc phục | `Risk` | 4 | 49 | GĐ 6 |
| [CRM](CRM.md) | Khách hàng | `Customer` | 4 | 50 | GĐ 6 |
| [CASE](CASE.md) | Yêu cầu, khiếu nại và SLA | `Service` | 4 | 47 | GĐ 6 |
| [EML](EML.md) | Email và thông báo | `Communication` | 8 | 101 | GĐ 1 (Outbox_Event), GĐ 2 (Notification, Email_Message, Email_Attempt), GĐ 3 (mẫu, chiến dịch) |
| [SYS](SYS.md) | Nền tảng: quy trình duyệt, nhật ký, tích hợp | `Platform` | 7 | 87 | GĐ 1 |

Tổng: 105 thực thể, 1302 trường, 154 mã FR xuất hiện trong danh mục sơ đồ.
