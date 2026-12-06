# ADR-0014 · Chấm công kèm kiểm tra khuôn mặt, so khớp trên máy chủ EMS

- **Trạng thái:** Đã chốt (chủ dự án, 2026-12-06)
- **Phạm vi:** app di động (Android và iOS), API (phân hệ TIME), web (duyệt mẫu, duyệt lượt chấm), Cấu hình hệ thống

## Bối cảnh

Chấm công GPS (KT-05) không chứng minh được đúng người chấm.

Chủ dự án yêu cầu chụp khuôn mặt khi chấm công, với các điều kiện:

| Chủ đề | Đã chốt |
| --- | --- |
| Nơi so khớp | Tự vận hành, so khớp trên máy chủ EMS, không dùng dịch vụ đám mây |
| Không khớp | Gắn cờ chờ duyệt, **không chặn** lượt chấm |
| Đồng ý | Nhân viên phải đồng ý xử lý dữ liệu sinh trắc (Nghị định 13/2023/NĐ-CP) |
| Đăng ký mẫu | Nhân viên tự đăng ký trên app; người có quyền duyệt hoặc thu hồi |
| Bật/tắt | Công tắc trên màn Cấu hình hệ thống |
| Lưu ảnh | Chỉ lưu ảnh của lượt chờ duyệt; lượt khớp chỉ lưu điểm. Chỉ người duyệt xem ảnh, mỗi lần xem ghi nhật ký |

## Quyết định

**1. Mô hình và thư viện**

- **Mô hình:** lấy từ kho OpenCV Zoo.
  - YuNet `face_detection_yunet_2023mar.onnx` (giấy phép MIT): dò khuôn mặt và 5 điểm mốc.
  - SFace `face_recognition_sface_2021dec_int8.onnx` (giấy phép Apache-2.0): trích vector đặc trưng 128 chiều.
- **Thư viện:** OpenCvSharp4 (Apache-2.0) chạy trong tiến trình API.
  - Runtime gốc: `OpenCvSharp4.runtime.win` khi build trên Windows, `OpenCvSharp4.official.runtime.linux-x64` trong Docker/Linux.
  - Cùng thư viện sẽ dùng `QRCodeDetector` cho CCCD (bước 6).
- **Không dùng** mô hình InsightFace hay dlib: giấy phép phi thương mại.
- **Rủi ro giấy phép:** SFace được huấn luyện trên tập MS-Celeb-1M. Tập này đã bị tác giả rút khỏi công bố. Giấy phép mô hình (Apache-2.0) cho phép dùng, nhưng cần ghi nhận rủi ro về nguồn dữ liệu huấn luyện.
- **Lấy mô hình:**
  - Mô hình không đưa vào git.
  - Lấy bằng `tools/face-models/download.ps1` (Windows) hoặc `download.sh` (Linux/macOS); script kiểm SHA-256.
  - Dockerfile API tải lúc build vào `/app/face-models`.
  - Biến `Face__ModelPath` chỉ định thư mục khác.
  - `/health/ready` có mục `face-models`: thiếu mô hình hoặc thư viện gốc thì báo **Degraded**. API vẫn chạy; chỉ chấm công khuôn mặt và đăng ký mặt báo lỗi.

**2. Xử lý ảnh**

OpenCvSharp chưa bọc lớp `FaceRecognizerSF`, nên bước xử lý được dựng lại giống mã gốc của OpenCV:
1. YuNet dò mặt.
2. Căn 5 điểm mốc về khuôn 112×112 chuẩn của SFace.
3. `blobFromImage(swapRB)`, chạy mô hình, chuẩn hóa vector L2.

Các quy tắc đi kèm:
- **Ảnh điện thoại:** `imdecode` áp hướng xoay EXIF. Nếu vẫn không thấy mặt thì thử xoay 90°, 180°, 270° (ảnh Android/iOS có thể lưu lệch hướng).
- **Ảnh hợp lệ:** đúng một khuôn mặt rõ. Mặt nhỏ hơn 60 px sau khi thu ảnh về tối đa 960 px → không đạt.
- **Ngưỡng cùng người:** cosine ≥ 0,363 (mặc định của OpenCV Zoo). Đổi được trên màn Cấu hình hệ thống, đơn vị phần nghìn, trong khoảng 200–800.

**3. Thử thách quay đầu**

- Máy chủ cấp mã dùng một lần: hạn 60 giây, hướng Left/Right ngẫu nhiên.
- **Khi chấm công**, app chụp 2 ảnh: ảnh nhìn thẳng và ảnh quay đầu.
- Máy chủ ước lượng góc quay đầu: (mũi − giữa hai mắt) / khoảng cách hai mắt, trên ảnh không lật gương.
  - Ảnh nhìn thẳng: |góc| < 0,18.
  - Ảnh quay đầu: |góc| ≥ 0,22 và đúng chiều; Left (trái của người chụp) cho giá trị dương.
  - Ảnh quay đầu phải cùng một người với ảnh thẳng (cosine ≥ 0,25).
- Mã sai, hết hạn hoặc dùng lại → kết quả "không qua thử thách". Lượt chấm vẫn được ghi để duyệt.
- **Khi đăng ký**, app chụp 3 ảnh: nhìn thẳng, quay đầu, nhìn thẳng lần hai. Hai ảnh thẳng phải đạt ngưỡng cùng người. Lưu 2 vector của hai ảnh thẳng và ảnh mẫu thứ nhất.
- Công tắc "Bắt buộc thử thách quay đầu" mặc định bật; chỉ tắt khi thử nghiệm.

**4. Kết quả một lượt chấm** (chức năng đang bật)

| Điều kiện | Kết quả | Lượt chấm | Ảnh |
| --- | --- | --- | --- |
| Có mẫu đang dùng, khớp, qua thử thách | `Matched` | Như GPS (trong vùng → nhận ngay) | Không lưu, chỉ lưu điểm |
| Khác người | `Mismatch` | Chờ duyệt, lý do `Face_Mismatch` | Lưu |
| Không thấy mặt, sai hướng, mã thử thách hỏng | `Liveness_Failed` | Chờ duyệt | Lưu |
| Chưa có mẫu đang dùng (chưa đăng ký, chờ duyệt, đã thu hồi) | `Not_Enrolled` | Chờ duyệt | Lưu |
| Chức năng tắt | (không kiểm) | Như cũ | — |

- Lý do vị trí và lý do khuôn mặt cùng tồn tại, ghép bằng dấu phẩy (vd `Outside_Zone,Face_Mismatch`).
- Khi bật, gửi lượt chấm không kèm ảnh (app cũ) → 400 `TIME_FACE_REQUIRED`.
- So khớp chạy **trước** transaction và là xử lý cục bộ, không gọi hệ thống ngoài. Lượt chấm, kết quả khuôn mặt, nhật ký và Outbox ghi trong một transaction.

**5. Dữ liệu và quyền**

- **Bảng mở rộng** (schema Attendance):
  - `Employee_Face_Profile`: mẫu, trạng thái Pending/Active/Rejected/Revoked.
  - `Biometric_Consent`: chỉ thêm. Mỗi lần đồng ý hoặc rút đồng ý là một dòng, kèm phiên bản văn bản.
  - `Face_Challenge`: mã thử thách.
  - `Mobile_Punch_Face`: kết quả, điểm, khóa ảnh (chỉ lượt chờ duyệt).
  - Bảng đồng ý đặt ở schema Attendance (không phải Human_Resource như dự kiến ban đầu): chỉ chấm công khuôn mặt dùng dữ liệu này, nên giữ trong một phân hệ để tránh gọi chéo.
- **Quyền mới, đều là quyền nhạy cảm:**
  - `TIME.Face.Manage`: duyệt, từ chối, thu hồi mẫu; xem ảnh mẫu.
  - `TIME.Face.ViewSelfie`: xem ảnh của lượt chờ duyệt.
  - Mỗi lần xem ảnh ghi `Audit_Log` (`View_Face_Photo`, `View_Face_Selfie`).
  - Không tự duyệt hoặc thu hồi mẫu của chính mình.
- **Rút đồng ý:** mẫu đang dùng hoặc chờ duyệt chuyển Revoked; lần chấm sau là `Not_Enrolled`.

**6. App (Android và iOS)**

- Dùng `expo-camera`, camera trước, `mirror=false`, không bỏ bước xử lý ảnh để hướng ảnh đúng trên Android.
- Gửi ảnh dạng multipart.
- `app.json` khai báo câu xin quyền camera (iOS) và quyền CAMERA không kèm ghi âm (Android).
- Chạy được trong Expo Go trên cả hai nền tảng.
- Lượt chấm kèm ảnh **không** được giữ lại để gửi khi có mạng: ảnh sinh trắc không lưu trên máy, người dùng chấm lại.

## Giới hạn đã biết

- Thử thách quay đầu chống được ảnh in hoặc ảnh chụp sẵn đơn giản, nhưng không chống được video phát lại hay mặt nạ tinh vi. Có thể bổ sung mô hình chống giả mạo thụ động (vd MiniFASNet, Apache-2.0) sau.
- Độ chính xác phụ thuộc ánh sáng và camera. Vì đã chốt "gắn cờ, không chặn", sai số chỉ làm tăng việc duyệt. Ngưỡng chỉnh được trên màn hình.
- Kho tệp chỉ ghi thêm (ADR-0005), nên ảnh mẫu và ảnh lượt chờ duyệt không bị xóa khi thu hồi mẫu.
