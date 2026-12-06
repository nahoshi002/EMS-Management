# ADR-0015 · Xác thực căn cước công dân bằng mã QR trên thẻ và ảnh hai mặt

- **Trạng thái:** Đã chốt (chủ dự án, 2026-12-06)
- **Phạm vi:** phân hệ HR (đề nghị sửa thông tin FR-HR-008), web (Hồ sơ của tôi, màn duyệt), app di động (Android và iOS)

## Bối cảnh

Số CCCD, họ tên, ngày sinh trên hồ sơ nhân viên trước đây chỉ do nhân viên/Nhân sự gõ tay. Chủ dự án yêu cầu xác thực CCCD:

| Chủ đề | Đã chốt |
| --- | --- |
| Dữ liệu | Đọc mã QR trên thẻ + ảnh mặt trước và mặt sau |
| Ai xác nhận | Nhân sự, qua luồng duyệt đề nghị sửa thông tin sẵn có (FR-HR-008) |
| Kênh | App quét QR trực tiếp; web tải ảnh, máy chủ tự đọc QR từ ảnh |

## Quyết định

**1. Đọc QR**

- Chuỗi QR của CCCD gắn chip (QR mặt trước) và thẻ căn cước mẫu 2024 (QR mặt sau): `Số CCCD|Số CMND cũ|Họ tên|Ngày sinh ddMMyyyy|Giới tính|Nơi thường trú|Ngày cấp ddMMyyyy[|…]`.
- `CccdQrParser` tách theo `|`, cần ít nhất 7 trường, cho phép trường rỗng, bỏ qua trường thêm, giữ chuỗi gốc; số CCCD phải đủ 12 chữ số; ngày sai định dạng → lỗi rõ, không đoán.
- App quét bằng `expo-camera` (camera sau, chỉ nhận chuỗi trông như CCCD) trong lúc chụp hai mặt.
- Không có chuỗi QR → máy chủ đọc QR từ ảnh bằng OpenCV `QRCodeDetector` (cùng thư viện với chấm công khuôn mặt, ADR-0014): thử ảnh màu, ảnh xám, ảnh tăng tương phản và xoay 0/90/180/270°; sửa chuỗi UTF-8 bị đọc theo Latin-1. **Ảnh không gửi ra dịch vụ ngoài.**
- Không đọc được QR vẫn lập đề nghị; Nhân sự đối chiếu trực tiếp trên ảnh.

**2. Lưu và duyệt**

- Bảng mở rộng `Employee_Identity_Check` (dữ liệu đọc từ QR, khóa ảnh hai mặt trong kho tệp, trạng thái `Pending` → `Verified` / `Cancelled`).
- Gửi ảnh → đề nghị sửa thông tin **nháp**: các trường thẻ khác hồ sơ (số CCCD, họ tên, ngày sinh) nếu nhân viên chọn sửa theo thẻ; chứng từ là ảnh ghép hai mặt (văn bản DOC).
- Duyệt → hồ sơ cập nhật, lần xác thực `Verified`; hủy đề nghị → `Cancelled`. Đề nghị do hệ thống lập không sửa tay thành đề nghị thường.

**3. Quyền và dữ liệu hạn chế (FR-IAM-005)**

- Dùng lại quyền `HR.Employee.Identity`: không có quyền → số CCCD, số CMND cũ, địa chỉ bị che, không tải được ảnh thẻ.
- Chủ thẻ luôn xem được của mình. Mỗi lần người khác xem ảnh thẻ ghi `Audit_Log`.
- Ảnh chỉ nhận JPEG/PNG theo chữ ký tệp, ≤ 6 MB mỗi mặt; tải ảnh không lưu đệm (`no-store`).

## Hệ quả

- Không thêm thư viện mới (OpenCvSharp4 đã có từ ADR-0014).
- Kiểm thử dùng ảnh QR tổng hợp với dữ liệu giả (`tests/Ems.UnitTests/HumanResource/Fixtures/cccd-qr-test.png`), không dùng thẻ thật.
- Chưa kiểm trên thẻ thật và điện thoại thật; độ đọc QR phụ thuộc ảnh chụp (lóa, mờ) – khi đó Nhân sự đối chiếu bằng ảnh.
