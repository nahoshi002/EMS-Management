# ADR-0007 · Ký số VNPT SmartCA (API SP769)

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-28)
- **Phạm vi:** văn bản DOC (sơ đồ AC08 "Ký và lưu kết quả với bản gốc") và báo cáo/danh sách PDF tải từ EMS

## Bối cảnh

Bệnh viện dùng dịch vụ ký số từ xa VNPT SmartCA. Trang đối tác
(doitac-smartca.vnpt.vn → Tích hợp → Ký số → Web API) có hai tài liệu:

- **Tài liệu tích hợp VNPT SmartCA v4.0** (03/05/2024). API **SP769** theo Quyết định 769/QĐ-BTTTT.
- **Tài liệu đặc tả VNPT-SmartCA v1.1.** API OAuth2 "CSC" kiểu cũ: mỗi người ký phải đăng nhập trang VNPT để cấp quyền, và `redirect_uri` phải công khai.

Mã mẫu chính thức (Java, `Sample.SmartCA769-JAVA`, 21/10/2025) cho thấy cách ký:

1. Tính SHA-256 của **thuộc tính đã ký CMS** ("second hash").
2. Gửi giá trị đó dạng **hex** trong `data_to_be_signed`, kèm `sign_type: "hash"`.
3. Hỏi `.../sign/{transaction_id}/status` đến khi `message = "SUCCESS"`.
4. Kiểm `signature_value` (chữ ký RSA, base64), rồi nhúng vào tệp.

## Quyết định

Chủ dự án chốt các điểm sau:

- **Ký gì:** văn bản DOC và báo cáo PDF.
- **API:** SP769.
- **Số định danh:** người ký nhập số định danh SmartCA (CCCD/CMND/hộ chiếu/MST) mỗi lần ký.
- **Hiển thị:** khung chữ ký hiện trên trang.
- **Trạng thái văn bản:** văn bản giữ nguyên trạng thái quy trình, chỉ có thêm trạng thái ký số.

Cách hiện thực:

| Phần | Cách làm |
| --- | --- |
| Cấu hình | `Signing:SmartCa:*`, sửa trên Cấu hình hệ thống → Ký số VNPT SmartCA: chế độ `Disabled`/`Fake`/`Http`, địa chỉ UAT/production, `sp_id`, `sp_password` (bí mật, mã hóa bằng khóa chủ), thời gian chờ xác nhận. |
| Lượt ký | Bảng mở rộng `Platform.Signing_Request` (ngoài sổ 06; migration `DigitalSigning`, script `deploy/sql/06_Platform.sql`). Trạng thái: Pending → Waiting_Confirm → Signed / Rejected / Expired / Failed. |
| Số định danh | Mã hóa AES-GCM bằng `Settings__MasterKey`. Chỉ giữ tới khi lượt ký kết thúc; mọi trạng thái kết thúc đều xóa. Không ghi vào nhật ký hay phản hồi API. |
| Xử lý | API chỉ ghi lượt ký (quy tắc 8). Worker chạy `SigningProcessor` (tiến trình riêng vì có thể chờ người ký tới 5 phút): nhận lượt bằng `Row_Version` (an toàn khi hai Worker cùng chạy) → lấy chứng thư → PDFsharp 6.2.4 dựng chỗ chữ ký + khung chữ ký → `SignedCms` (Microsoft) tính thuộc tính đã ký, khóa RSA "từ xa" gửi hash tới VNPT và chờ xác nhận → **kiểm chữ ký bằng khóa công khai của chứng thư** → lưu tệp. |
| Định dạng chữ ký | PAdES cơ bản: `adbe.pkcs7.detached`, SHA-256, RSA PKCS#1 v1.5. Kèm chứng thư người ký và chuỗi CA SmartCA, thuộc tính thời điểm ký. Chưa có dấu thời gian TSA (`timestamp_signature` VNPT trả `null` trong mẫu). |
| Văn bản DOC | Người có `DOC.Document.Sign` ký phiên bản PDF mới nhất khi văn bản **Đã duyệt** (hoặc Đã ký ghi nhận tay), chưa phát hành. Bản đã ký thành **phiên bản mới**, bản gốc giữ nguyên. Thêm phiên bản có idempotent theo checksum. |
| Báo cáo PDF | Nút "Ký số PDF" cạnh "Tải PDF". Web lấy đúng báo cáo đang xem rồi gửi máy chủ ký. Lượt ký và tệp đã ký chỉ người yêu cầu xem/tải được ("Ký số của tôi"). |
| Theo dõi | Hỏi trạng thái mỗi 5 giây; quá thời gian chờ → Expired. Không dùng webhook, vì máy chủ nội bộ bệnh viện thường không nhận được kết nối từ VNPT. |

## Hệ quả

- Bệnh viện phải **đăng ký đối tác** với VNPT (Trung tâm điều hành SXKD) để nhận `sp_id` / `sp_password`. Mỗi người ký cần tài khoản SmartCA đã kích hoạt trên app.
- Máy chủ cần đi ra **443** tới `rmgateway.vnptit.vn` (UAT) và `gwsca.vnpt.vn` (production). EMS kiểm chứng chỉ TLS bình thường; mã mẫu VNPT tắt bước này, EMS **không** tắt.
- Chế độ `Fake` tự tạo chứng thư thử trong bộ nhớ Worker và **không có giá trị pháp lý**. Chỉ dùng để thử quy trình (máy dev, UAT nội bộ, E2E). Số định danh bắt đầu `000000` giả lập người ký từ chối.
- Worker dừng khi đang chờ xác nhận → lượt ký bị đánh dấu Failed sau khi quá hạn; người ký tạo lượt mới.
- Tệp Word phải chuyển sang PDF trước khi ký; EMS chưa ký tệp Office/XML (VNPT có hỗ trợ, làm sau nếu cần).
- Muốn chữ ký dài hạn (PAdES-LT/LTA: dấu thời gian, OCSP/CRL nhúng) cần dịch vụ TSA. Đây là việc làm sau.
