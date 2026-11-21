# Quyết định cần chốt

Mã D lấy từ tài liệu 07; NV là nghiệp vụ, chủ nghiệp vụ duyệt; KT là kỹ thuật, đội phát triển chốt.
Khi một mục được chốt: đổi trạng thái, ghi ngày, người chốt và tạo ADR trong `docs/adr/` nếu là quyết định kiến trúc.
AI agent: nếu việc phụ thuộc mục “Chưa chốt”, nêu mã và dừng lại.

| Mã | Quyết định | Đề xuất | Chốt trước | Trạng thái |
| --- | --- | --- | --- | --- |
| KT-01 | Xác thực: tài khoản riêng của EMS hay đăng nhập AD/LDAP của bệnh viện | Tài khoản EMS cấp token bằng OpenIddict, chừa cổng SSO | GĐ 1 | Đã chốt 2026-11-22 (chủ dự án): cả hai – tài khoản EMS trước (máy chủ OIDC OpenIddict trong API, ADR-0006), AD/SSO sau; mật khẩu ≥ 8 ký tự, ≥ 1 chữ in hoa, ≥ 1 ký tự đặc biệt, buộc đổi lần đầu, nhắc trước 15 ngày, bắt buộc đổi sau 6 tháng; sai 5 lần khóa 5 phút rồi 10/15/30/60 phút, cảnh báo, khóa vĩnh viễn; access token 60 phút, refresh 14 ngày, phiên đăng nhập 8 giờ; ẩn phạm vi "Hồ sơ được giao" – xem `deploy/README.md` mục Đăng nhập |
| KT-02 | Git, CI và registry container nội bộ | GitLab hoặc GitHub, runner đặt trong mạng bệnh viện | GĐ 1 | Chưa chốt |
| KT-03 | Tên thuộc tính C#: rút gọn hay giữ nguyên tên sổ 06 | Rút gọn, giữ nguyên tên cột SQL | GĐ 1 | Chưa chốt |
| NV-01 | Phạm vi 36 khóa duy nhất và lịch sử ngày hiệu lực | Duy nhất trong công ty; bản ghi đang hiệu lực dùng filtered index | GĐ 1 | Chưa chốt |
| NV-02 | Ủy quyền phê duyệt và ma trận người duyệt | Ma trận trong Workflow_Version; Delegation có thời hạn | GĐ 1 | Chưa chốt |
| KT-04 | Kho tệp bằng chứng | Giao diện IFileStore kiểu S3; MinIO hoặc SeaweedFS (kiểm tra giấy phép AGPL và cách phát hành bản cộng đồng), hoặc thư mục NAS chỉ ghi thêm | GĐ 1 | Chưa chốt |
| D07 | Ưu tiên yêu cầu giấy tờ: loại thiết bị, cá thể, phạm vi đo, ngoại lệ | Cá thể ghi đè loại; ngoại lệ có phê duyệt và hạn; thiếu cấu hình trả Undetermined; cách so phạm vi xem equipment-eligibility.md | GĐ 2 | Chưa chốt |
| D16 | Quy ước ngày giờ hết hạn | Giấy chỉ ghi ngày có hiệu lực tới hết ngày theo Asia/Ho_Chi_Minh, khoảng [đầu, cuối) | GĐ 2 | Chưa chốt |
| NV-03 | Thời hạn lưu bằng chứng và quyền xem | Không xóa trong thời hạn lưu; mọi lượt tải ghi Audit_Log | GĐ 2 | Chưa chốt |
| NV-04 | Dịch vụ gửi email và cách xử lý Unknown | SMTP nội bộ; Unknown chờ đối soát, không tự gửi lại | GĐ 2 | Chưa chốt |
| NV-05 | Kết nối máy chấm công, ngân hàng, phần mềm kế toán | Bắt đầu bằng nhập/xuất tệp qua Import_Batch, Integration_Message | GĐ 4 | Chưa chốt |
| NV-06 | Dòng kiểm kê và căn cứ điều chỉnh | Thêm bảng Stock_Count_Line | GĐ 5 | Chưa chốt |
| NV-07 | Liên kết nhiều–nhiều Risk và Incident | Thêm bảng nối Risk_Incident | GĐ 6 | Chưa chốt |
| NV-08 | Phụ thuộc trước–sau giữa công việc dự án | Thêm Task_Dependency, tách khỏi Parent_Task_ID | GĐ 6 | Chưa chốt |
| NV-09 | Lịch làm việc và điều kiện tạm dừng SLA | SLA_Policy giữ lịch; SLA_Event ghi tạm dừng và tiếp tục | GĐ 6 | Chưa chốt |
| KT-05 | Phạm vi ứng dụng di động | Chấm công, đặt và bắt đầu dùng thiết bị, xác nhận đọc văn bản | GĐ 7 | Đã chốt 2026-11-14 (chủ nghiệp vụ): chấm công GPS (nhiều vùng có bán kính; ngoài vùng/vị trí giả vẫn ghi nhưng chờ duyệt; không gắn một máy), thiết bị, văn bản, duyệt + thông báo đẩy Expo, lịch ca, đơn nghỉ, phiếu lương; React Native + Expo – xem `mobile/README.md` |

Ngoài bảng: chọn bản SQL Server (Express hay Standard) trước khi lên production, dựa trên dung lượng đo được sau GĐ 2.
