---
description: "Cài một use case EMS từ sơ đồ tuần tự/hoạt động, test trước"
---

Cài use case: **${input:usecase:Mã sơ đồ và tên, ví dụ SQ06 Kiểm tra thiết bị khi bắt đầu}**
Phạm vi yêu cầu: **${input:codes:Mã FR/BR, ví dụ FR-EQC-005; BR-EQC-01 đến 07}**

Làm theo thứ tự, dừng ở bước 3 để chờ duyệt:

1. Đọc `AGENTS.md`, `docs/modules/<MÃ>.md` của phân hệ chính, tệp `.mmd` của sơ đồ đã nêu và `docs/decisions/open-decisions.md`.
   Nếu use case phụ thuộc quyết định “Chưa chốt”, liệt kê mã quyết định và dừng.
2. Tóm tắt luồng: tác nhân, dữ liệu đọc/ghi (bảng, trường), điều kiện chặn, sự kiện Outbox, bản ghi Audit_Log.
3. Liệt kê ca kiểm thử dạng bảng: tên test · nhánh trên sơ đồ · dữ liệu đầu vào · kết quả mong đợi. **Chờ người dùng xác nhận.**
4. Viết test (unit cho quy tắc Domain, integration cho transaction/ràng buộc, test phân quyền bị từ chối).
5. Viết mã: Domain → Application handler → endpoint API → DTO. Ghi mã sơ đồ/BR trong chú thích handler.
6. Chạy `dotnet build EMS.sln` và `dotnet test EMS.sln`, báo kết quả thật.
7. Soạn mô tả PR: mã FR/BR/sơ đồ, thay đổi CSDL (nếu có), checklist Definition of Done.
