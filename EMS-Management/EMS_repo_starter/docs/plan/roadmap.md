# Lộ trình triển khai

Bản tóm tắt cho repo của tài liệu “Kế hoạch triển khai hệ thống EMS NAH Management” (phiên bản 0.1, 06/11/2026).
Ước lượng cho 2 lập trình viên có AI hỗ trợ, sai số khoảng ±30%; khoảng 126 tuần-người. Một người: lịch dài khoảng 1,7–2 lần.
Hiệu chỉnh lại sau GĐ 1.

| Giai đoạn | Tuần | Phân hệ | Mốc |
| --- | --- | --- | --- |
| GĐ 0 · Chuẩn bị | 0–3 | Repo, ModelGen, CI, quyết định | |
| GĐ 1 · Nền tảng | 3–12 | ORG, IAM, HR lõi, DOC, SYS, Partner | |
| GĐ 2 · Thiết bị và kiểm định | 12–20 | AST, EQC, email hệ thống | **Pilot thiết bị (tuần 20)** |
| GĐ 3 · Nhân sự và đào tạo | 20–28 | HR đầy đủ, CER, TRN, EML chiến dịch | |
| GĐ 4 · Chấm công và lương | 28–37 | TIME, PAY | **Lương chạy song song đạt (tuần 37)** |
| GĐ 5 · Tài chính, mua sắm, kho | 37–48 | FIN, PUR, INV | |
| GĐ 6 · Dự án và dịch vụ | 48–56 | PRJ, RSK, CRM, CASE | |
| GĐ 7 · Di động và go-live | 56–63 | App React Native, hoàn thiện | **Go-live toàn bộ (tuần 63)** |

Lý do thứ tự: ORG, IAM, HR, DOC có vòng phụ thuộc FK nên làm cùng nhau; thiết bị và kiểm định chỉ cần nền tảng,
rủi ro an toàn cao và đủ nhỏ (10 thực thể) để kiểm chứng toàn bộ “đường ray” trước các phân hệ lớn.

## GĐ 0 · Chuẩn bị

- [ ] Repo, bộ tài liệu này, `docs/source` có tài liệu 01–06 dạng Markdown/CSV
- [ ] `deploy/docker-compose.dev.yml` chạy được
- [ ] Solution khung: Api, Worker, Application, Domain, Infrastructure, Contracts, tests
- [ ] ModelGen bản đầu (xem `tools/ModelGen/SPEC.md`)
- [ ] CI: build, test, đóng gói image, đẩy registry nội bộ
- [x] Chốt KT-01, KT-02, KT-03, NV-01, NV-02, KT-04; ghi ADR (2026-11-22; NV-01 còn phần lịch sử hiệu lực – xem open-decisions)
- [ ] Luồng mẫu SQ00 chạy từ đầu tới cuối

## GĐ 1 · Nền tảng (CL01, CL09, ERD01–03, ERD11, ERD21, SQ00, SQ11, AC11, AC12)

- [ ] Migration đủ 105 bảng từ ModelGen; ràng buộc cùng công ty; script khởi tạo công ty và tài khoản hệ thống
- [ ] ORG: Company, Branch, Department, Position; thay đổi cơ cấu có ngày hiệu lực (AC11)
- [ ] IAM: User, Role, Permission, User_Role, Role_Permission, Delegation, Session_Revocation; kiểm tra quyền tại API (AC12)
- [ ] HR lõi: Employee, Employee_Assignment; nhập danh sách nhân viên hiện có
- [ ] DOC: Document, Document_Version, Document_Link, Document_Read; phát hành và tải đúng quyền (SQ11)
- [ ] SYS: Workflow_Definition/Version/Instance/Task dùng chung; Audit_Log; Import_Batch
- [ ] EML: Outbox_Event + Worker nhận việc có lease
- [ ] PUR: Partner dùng chung
- [ ] Web: đăng nhập, khung điều hướng, danh mục tổ chức, người dùng, tài liệu

## GĐ 2 · Thiết bị và kiểm định (CL07, CL08, ERD07, ERD18, ERD20, SQ05, SQ06, SQ08, AC04, AC13, AC14)

- [ ] Chốt D07, D16, NV-03, NV-04 trước tuần 12
- [ ] AST: Equipment_Type, Equipment, Equipment_Assignment, Maintenance_Request, Equipment_Booking
- [ ] EQC: yêu cầu, giấy, phạm vi, tệp bằng chứng; tiếp nhận và xác minh giấy (SQ05)
- [ ] Dịch vụ đánh giá điều kiện (`docs/architecture/equipment-eligibility.md`), chặn khi đặt lịch và khi bắt đầu (SQ06)
- [ ] Notification, Email_Message, Email_Attempt; gửi email nhắc hạn; đối soát Unknown (SQ08, AC14)
- [ ] Nhập thiết bị và giấy tờ hiện có
- [ ] Pilot 1–2 khoa, chạy song song sổ theo dõi hiện tại 1 tháng

## GĐ 3 · Nhân sự và đào tạo (CL02, CL12, ERD12, ERD13, ERD19, SQ01, SQ02, SQ07, SQ09, AC01, AC05, AC06)

- [ ] HR: hợp đồng, quyết định, đánh giá, checklist nghỉ việc; tiếp nhận và nghỉ việc (SQ01, SQ02)
- [ ] CER: loại chứng chỉ, chứng chỉ nhân viên, yêu cầu theo vị trí
- [ ] TRN: khóa học, ghi danh, kết quả; hoàn thành khóa không tự thành chứng chỉ hợp lệ (AC06)
- [ ] EML: mẫu có phiên bản, chiến dịch, người nhận, xem trước từng thư, duyệt, tệp riêng từng người (SQ07, AC05)
- [ ] Pháp chế xác nhận yêu cầu bảo vệ dữ liệu cá nhân trước khi đưa dữ liệu nhân sự thật vào

## GĐ 4 · Chấm công và lương (CL03, ERD04, ERD05, SQ03, AC02)

- [ ] Chốt NV-05 (máy chấm công, ngân hàng)
- [ ] TIME: ca, phân ca, dữ liệu thô, công, điều chỉnh, nghỉ phép, kỳ công có phiên bản
- [ ] PAY: chính sách lương có phiên bản, kỳ lương, dòng lương, điều chỉnh sau khóa, đợt chi trả
- [ ] Xuất tệp chi trả; chạy song song ít nhất một kỳ và đối chiếu từng người

## GĐ 5 · Tài chính, mua sắm, kho (CL04–CL06, ERD06, ERD08–ERD10, SQ04, SQ12, AC03, AC09)

- [ ] Chốt NV-06 (dòng kiểm kê)
- [ ] FIN: ngân sách, giữ chỗ ngân sách, đề nghị thanh toán, thanh toán, công nợ
- [ ] PUR: nhu cầu, báo giá, đơn mua, nhận hàng từng phần, nghiệm thu dịch vụ, hóa đơn; đối chiếu ba chiều
- [ ] INV: vật tư, kho, lô, chứng từ và số dư cùng transaction, giữ chỗ, kiểm kê; chặn cấp hàng hết hạn/cách ly

## GĐ 6 · Dự án và dịch vụ (CL10, CL11, ERD14–ERD17, SQ10, SQ13, AC07, AC10, AC15)

- [ ] Chốt NV-07, NV-08, NV-09; thêm Risk_Incident, Task_Dependency
- [ ] PRJ: dự án, công việc, mốc, timesheet; thay đổi phạm vi và nghiệm thu (SQ13)
- [ ] RSK: rủi ro, đánh giá, sự cố, hành động khắc phục có kiểm tra hiệu quả (AC15)
- [ ] CRM: khách hàng, liên hệ, cơ hội, tương tác
- [ ] CASE: khiếu nại, hoạt động, chính sách SLA, sự kiện SLA; ghi chú nội bộ tách quyền (SQ10)

## GĐ 7 · Di động và go-live

- [ ] Chốt KT-05; app React Native cho các việc đã chọn
- [ ] Kiểm thử tải theo NFR, rà soát bảo mật, thử khôi phục sao lưu
- [ ] Đào tạo người dùng, tài liệu vận hành, go-live toàn hệ thống
