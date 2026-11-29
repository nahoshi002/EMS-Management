# Tài liệu hướng dẫn sử dụng EMS NAH Management

Tài liệu đào tạo người dùng theo phân hệ (chốt 2026-11-15). Ảnh chụp màn hình lấy từ môi trường thử với dữ liệu thử; nhãn nút, cột, trạng thái
viết đúng như trên giao diện. Bạn chỉ thấy các mục mà vai trò của bạn có quyền – nếu thiếu, liên hệ quản trị hệ thống.

| Chương | Nội dung | Người dùng chính |
| --- | --- | --- |
| [00. Làm quen với EMS](00-tong-quan.md) | Đăng nhập, giao diện, trang chủ, việc cần duyệt, thông báo, hồ sơ của tôi, quy ước chung | Mọi người |
| [01. Tổ chức](01-to-chuc.md) | Chi nhánh, khoa/phòng, chức danh | Quản trị tổ chức |
| [02. Tài khoản và phân quyền](02-tai-khoan-phan-quyen.md) | Tài khoản, vai trò, quyền, phạm vi dữ liệu | Quản trị hệ thống |
| [03. Nhân sự](03-nhan-su.md) | Hồ sơ nhân viên, đánh giá, thử việc, đề nghị sửa thông tin | Phòng nhân sự, nhân viên |
| [04. Chấm công](04-cham-cong.md) | Bảng công, đơn nghỉ, phân ca, đổi ca, máy chấm công, chấm công điện thoại | Nhân viên, trưởng khoa, nhân sự |
| [05. Tiền lương](05-tien-luong.md) | Bảng lương, chính sách lương, phiếu lương | Kế toán lương, nhân viên |
| [06. Tài chính](06-tai-chinh.md) | Đề nghị thu chi, thanh toán, ngân sách, công nợ | Phòng tài chính |
| [07. Thiết bị](07-thiet-bi.md) | Thiết bị, bàn giao, đặt lịch sử dụng, bảo trì, thanh lý | Phòng vật tư – thiết bị, khoa |
| [08. Kiểm định thiết bị](08-kiem-dinh-thiet-bi.md) | Giấy kiểm định/hiệu chuẩn, yêu cầu, điều kiện sử dụng | Phòng vật tư – thiết bị |
| [09. Kho](09-kho.md) | Tồn kho, chứng từ, giữ chỗ, kiểm kê | Thủ kho |
| [10. Mua sắm](10-mua-sam.md) | Nhu cầu, đơn mua, nhà cung cấp, nhận hàng, hóa đơn | Phòng mua sắm |
| [11. Văn bản](11-van-ban.md) | Sổ văn bản, phát hành, giao xử lý, yêu cầu đọc | Văn thư, mọi người |
| [12. Bằng cấp, chứng chỉ](12-bang-cap-chung-chi.md) | Hồ sơ bằng cấp, yêu cầu theo vị trí, ma trận năng lực | Phòng nhân sự |
| [13. Đào tạo](13-dao-tao.md) | Khóa học, nhu cầu, cam kết đào tạo | Phòng đào tạo |
| [14. Dự án](14-du-an.md) | Dự án, công việc, timesheet | Chủ nhiệm dự án |
| [15. Rủi ro](15-rui-ro.md) | Rủi ro, sự cố, hành động khắc phục | Quản lý chất lượng |
| [16. Khách hàng](16-khach-hang.md) | Khách hàng, chăm sóc, chương trình tự động, khảo sát | Chăm sóc khách hàng |
| [17. Khiếu nại](17-khieu-nai.md) | Hồ sơ khiếu nại, SLA, cổng khách hàng | Bộ phận tiếp nhận – xử lý |
| [18. Email và thông báo](18-email-thong-bao.md) | Mẫu email, đợt gửi, tin SMS/Zalo, thông báo | Truyền thông, quản trị |
| [19. Quản trị quy trình](19-quan-tri-quy-trinh.md) | Duyệt hồ sơ, cấu hình quy trình, ủy quyền, nhập dữ liệu, tích hợp | Người duyệt, quản trị |
| [20. App trên điện thoại](20-app-di-dong.md) | Chấm công GPS, đơn nghỉ, văn bản, thiết bị, duyệt, phiếu lương | Nhân viên, trưởng khoa |
| [21. Sổ tay vận hành](21-van-hanh.md) | Theo dõi, tác vụ định kỳ, sự cố thường gặp, nâng cấp | CNTT |
| [22. Hướng dẫn cài đặt hệ thống](22-cai-dat-he-thong.md) ([bản Word](22-cai-dat-he-thong.docx)) | Cài trên Linux + Docker, Windows Server, máy chủ đám mây; bàn giao | CNTT |

Cập nhật ảnh chụp màn hình web khi giao diện đổi: build web, chạy API trên CSDL thử, rồi `node tools/guide-screenshots/shoot-web.cjs` (ảnh ghi đè vào `images/`).
