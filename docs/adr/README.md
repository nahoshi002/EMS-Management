# Architecture Decision Records

Mỗi quyết định kiến trúc là một tệp `NNNN-ten-ngan.md` theo mẫu `0000-template.md`.
Trạng thái: Đề xuất → Đã chấp nhận → (Thay thế bởi NNNN). Không sửa nội dung ADR đã chấp nhận; tạo ADR mới thay thế.

| Số | Quyết định | Trạng thái |
| --- | --- | --- |
| [0001](0001-modular-monolith.md) | Ứng dụng mô-đun: một API, một Worker, một CSDL | Đề xuất |
| [0002](0002-naming-and-schema.md) | Schema theo phân hệ, giữ tên SQL của sổ 06, rút gọn tên C# | Đề xuất |
| [0003](0003-guid-keys.md) | Khóa GUID sinh tuần tự theo cách SQL Server sắp xếp | Đề xuất |
| [0004](0004-outbox-in-sql-server.md) | Outbox trong SQL Server, không dùng message broker | Đề xuất |
| [0005](0005-file-store.md) | Kho tệp bằng chứng sau giao diện IFileStore | Đề xuất |
| [0006](0006-oidc-server-in-api.md) | Máy chủ đăng nhập OIDC trong Ems.Api (OpenIddict), tài khoản riêng của EMS | Đã chấp nhận |
| [0007](0007-vnpt-smartca-signing.md) | Ký số VNPT SmartCA (API SP769) cho văn bản DOC và báo cáo PDF | Đã chấp nhận |
| [0008](0008-manager-level-approval.md) | Duyệt theo cấp quản lý, điều kiện theo loại hồ sơ, "Đang chờ ai" | Đã chấp nhận |
| [0009](0009-admin-override-tools.md) | Công cụ quản trị vượt quyền 3 mức (tra cứu, gỡ kẹt quy trình, sửa dữ liệu) | Đã chấp nhận |
| [0010](0010-approval-signing-toggles.md) | Bật/tắt trình duyệt (theo loại hồ sơ, số cấp, công tắc chung), trình ký văn bản, phát hành một bước | Đã chấp nhận |
| [0011](0011-column-filters.md) | Lọc theo cột và tìm nâng cao cho danh sách | Đã chấp nhận |
| [0012](0012-performance-caching.md) | Tối ưu hiệu năng: lấy theo lô (bỏ N+1), bộ nhớ tạm quyền 60 giây và trang chủ 30 giây, index, Outbox, sửa lỗi push/kênh/job | Đã chấp nhận |
| [0013](0013-multilingual.md) | Đa ngôn ngữ: tiếng Việt + tiếng Anh (trừ bảng biểu báo cáo), ngôn ngữ theo tài khoản, bản dịch gốc trong mã + bản sửa trên CSDL | Đã chấp nhận |
| [0014](0014-face-attendance.md) | Chấm công kèm kiểm tra khuôn mặt: YuNet + SFace trên máy chủ EMS, không khớp → chờ duyệt, đồng ý NĐ 13/2023, chỉ lưu ảnh lượt chờ duyệt | Đã chấp nhận |
| [0015](0015-citizen-id-verification.md) | Xác thực CCCD: mã QR trên thẻ (app quét hoặc máy chủ đọc từ ảnh) + ảnh hai mặt, Nhân sự duyệt qua đề nghị sửa thông tin | Đã chấp nhận |
| [0016](0016-bank-salary-payment.md) | Tài khoản nhận lương, tệp chi lương theo mẫu ngân hàng, lệnh chi qua API (chờ duyệt OTP trên cổng ngân hàng, đối soát, không tự gửi lại) | Đã chấp nhận |
| [0017](0017-ai-assistant.md) | Trợ lý AI: Claude Messages API + 3 công cụ chỉ đọc chạy bằng quyền người hỏi, mọi nhân viên, Opus 5.5, 50 câu/ngày, nhật ký không lưu nội dung | Đã chấp nhận |
