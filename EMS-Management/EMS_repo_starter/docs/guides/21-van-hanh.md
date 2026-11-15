# 21. Sổ tay vận hành (dành cho quản trị hệ thống / CNTT)

> Cài đặt, phát hành, cấu hình máy chủ: [`deploy/README.md`](../../../../deploy/README.md). Sao lưu – khôi phục: [sổ tay riêng](../plan/backup-restore-runbook.md).
> Chương này là việc vận hành hằng ngày sau khi hệ thống đã chạy.

## 1. Thành phần cần theo dõi

| Thành phần | Vai trò | Kiểm tra |
| --- | --- | --- |
| `ems-web` (nginx) | Giao diện web, TLS, chuyển tiếp `/api`, nhận máy chấm công `/iclock` | `https://<máy chủ>/` mở được; chứng chỉ còn hạn |
| `ems-api` | API cho web và app | `GET /health/live` (tiến trình sống), `GET /health/ready` (kết nối CSDL) |
| `ems-worker` | Outbox, gửi email/SMS/Zalo, thông báo đẩy, nhắc hạn, tự lưu trữ văn bản… | log có dòng chạy tác vụ định kỳ; hàng đợi email/tin không tăng mãi |
| SQL Server | CSDL EMS (máy chủ riêng) | dung lượng, sao lưu full/log đúng lịch |
| Kho tệp `EMS_FILES_DIR` | Tệp văn bản, minh chứng, ảnh | dung lượng; đồng bộ sau mỗi lần sao lưu log |

Mỗi yêu cầu có **mã tương quan** (correlation id) trả về trong thông báo lỗi và ghi trong log – khi người dùng báo lỗi, xin mã này để tra log.

## 2. Tác vụ định kỳ của Worker

| Tác vụ | Việc làm |
| --- | --- |
| Outbox | Xử lý sự kiện ghi cùng giao dịch nghiệp vụ (áp kết quả duyệt, xếp thư…) có khóa nhận việc (lease) – nhiều Worker không xử lý trùng |
| `EML.ChannelDispatch` | Gửi tin SMS/Zalo đến hạn (theo `Channels:*:Mode`) |
| `EML.PushDispatch` | Đẩy "Bạn có N thông báo mới" lên app (Expo Push, `Push:Mode`); máy chủ cần ra internet tới exp.host |
| `DOC.RetentionArchive` | Tự lưu trữ văn bản đến hạn lưu, báo đơn vị quản lý |
| `CRM.CareProgram` | Chạy chương trình chăm sóc khách hàng tự động (sinh nhật, định kỳ theo nhóm, sau khi đóng hồ sơ) |
| `TIME.TimeClockMonitor` | Cảnh báo máy chấm công mất kết nối cho vai trò cấu hình (`Attendance:TimeClock:AlertRoleCode`) |
| `HR.PersonnelLifecycle`, `HR.ProbationReminder` | Áp quyết định nhân sự đến ngày hiệu lực, nhắc thử việc |
| `CER.CredentialReminder`, `EQC.CertificateReminder` | Nhắc bằng cấp và giấy kiểm định sắp hết hạn |
| `TRN.CommitmentLifecycle` | Theo dõi cam kết đào tạo, bồi hoàn |

## 3. Việc thường gặp và cách xử lý

| Tình huống | Xử lý |
| --- | --- |
| Người dùng nghỉ việc / cần khóa ngay | **Phân quyền → Tài khoản** → **Khóa**: mọi phiên đang mở bị từ chối ngay ở yêu cầu kế tiếp (NFR-SEC-002, kiểm ở mỗi yêu cầu). Không xóa tài khoản; **Mở khóa** khi cần dùng lại. |
| Người dùng thiếu quyền | **Phân quyền → Vai trò**: cấp quyền theo mẫu vai trò; chọn phạm vi (theo phân công, đơn vị, bản thân). Xem "quyền hiệu lực" của tài khoản để kiểm tra. |
| Thư email trạng thái **Unknown** | Không tự gửi lại. Đối soát với nhà cung cấp email rồi chọn kết quả ở màn hình thư (chương [18](18-email-thong-bao.md)). |
| Tin SMS/Zalo **Failed** | Xem lỗi gần nhất; sửa cấu hình nhà cung cấp; **Thử lại** từng tin. |
| Máy chấm công **Mất kết nối** | Kiểm tra nguồn/mạng của máy, địa chỉ máy chủ ADMS trên máy; xem **Nhật ký đồng bộ**; lô có lỗi PIN → gán mã chấm công rồi **Xử lý lại**. Mọi máy nên khai **IP/dải IP được phép** (rà soát bảo mật 2026-11-15). |
| Lượt chấm điện thoại chờ duyệt nhiều | Trưởng khoa duyệt ở **Chấm công → Chấm công điện thoại**; kiểm tra lại toạ độ/bán kính vùng ở **Vùng chấm công**. |
| App không nhận thông báo đẩy | Kiểm tra `Push:Mode=Expo`, Worker ra được internet, bản app có cấu hình đẩy; trong app vẫn xem được thông báo. |
| Văn bản không tự lưu trữ khi hết hạn | Kiểm tra Worker chạy và log của `DOC.RetentionArchive`. |
| Lỗi 409 "Dữ liệu trùng…" hàng loạt | Xem log (tên ràng buộc ghi trong log, không hiện cho người dùng) để biết bảng/khóa bị trùng. |
| Hiệu năng chậm | So với số liệu nền kiểm thử tải ([báo cáo](../plan/loadtest-baseline-2026-11-15-dev.md)); chạy lại `tools/LoadTest` trên UAT nếu cần. |

## 4. Nâng cấp phiên bản (tóm tắt)

1. Thông báo người dùng khung giờ bảo trì.
2. Sao lưu FULL CSDL + đồng bộ kho tệp (sổ tay sao lưu).
3. DBA áp `deploy/sql/<nn>_*.sql` của phiên bản mới (script `--idempotent`, chạy lại không lỗi).
4. Đổi tag image, khởi động lại `ems-api`, `ems-worker`, `ems-web`; kiểm `/health/ready`, đăng nhập thử, mở vài màn hình chính.
5. Có sự cố: quay lại tag cũ; nếu CSDL đã đổi không tương thích thì khôi phục theo sổ tay sao lưu.

## 5. Bảo mật khi vận hành

- Bí mật (chuỗi kết nối, khóa SMTP, token SMS/Zalo/Expo) chỉ ở `EMS_SECRETS_DIR/ems.env` quyền 700 – không đưa vào repo, không gửi qua chat/email.
- Môi trường UAT/production không có Dev-Token, Scalar, OpenAPI; đăng nhập qua OIDC khi KT-01 chốt.
- Định kỳ chạy lại kiểm thử bảo mật tự động (`web/e2e/security.e2e.ts`) trên UAT sau mỗi lần nâng cấp lớn. Kết quả rà soát: [báo cáo 2026-11-15](../plan/security-review-2026-11-15.md).
- Nhật ký truy cập nginx có thể chứa đường dẫn khảo sát công khai (token dùng một lần) – giới hạn người đọc log.
