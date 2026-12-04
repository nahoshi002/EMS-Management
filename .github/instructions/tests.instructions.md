---
applyTo: "tests/**"
description: "Quy ước kiểm thử của EMS"
---

# Quy ước kiểm thử

- Tên test nêu mã sơ đồ/quy tắc và tình huống: `SQ06_StartUse_CertificateRevokedAfterBooking_IsBlocked`.
- Mỗi nhánh `alt/else` của sơ đồ tuần tự và mỗi hình thoi của sơ đồ hoạt động có ít nhất một test.
- Unit test cho Domain không chạm CSDL. Dùng `FakeTimeProvider` (Microsoft.Extensions.TimeProvider.Testing) cho mọi mốc thời gian.
- Integration test dùng Testcontainers với SQL Server thật, không dùng provider InMemory (không kiểm được ràng buộc, rowversion, filtered index).
- Kiểm thử phân quyền: mỗi endpoint có ít nhất một test bị từ chối (sai vai trò hoặc khác `Company_ID`).
- Property-based test (FsCheck hoặc CsCheck) cho hợp khoảng hiệu lực và cho số tồn không âm.
- Không sửa hoặc xóa test đang đỏ để làm CI xanh; ghi lý do và hỏi người duyệt.
