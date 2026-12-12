# AGENTS.md · EMS NAH Management

Hướng dẫn cho AI coding agent (GitHub Copilot, Claude Code, Codex, Cursor…) và cho người mới vào dự án.
Đọc hết tệp này trước khi sửa mã. Khi hướng dẫn ở đây mâu thuẫn với yêu cầu trong chat, hỏi lại người giao việc.

## 1. Dự án là gì

EMS là hệ thống quản trị nội bộ gồm 19 phân hệ: tổ chức (ORG), tài khoản và quyền (IAM), nhân sự (HR),
chấm công (TIME), lương (PAY), tài chính (FIN), thiết bị (AST), kiểm định thiết bị (EQC), kho (INV),
mua sắm (PUR), tài liệu (DOC), chứng chỉ (CER), đào tạo (TRN), dự án (PRJ), rủi ro (RSK), khách hàng (CRM),
khiếu nại (CASE), email (EML) và nền tảng (SYS).

Mô hình nguồn: 105 thực thể, 1.302 trường, 465 khóa ngoại, 154 FR, 14 NFR, 34 BR, 10 quy trình WF01–WF10.

## 2. Nguồn sự thật (theo thứ tự ưu tiên)

1. `docs/source/` – tài liệu EMS 01–05 (SRS, FR, NFR, BR, UAT) và sổ dữ liệu 06.
2. `docs/model/` – bản trích máy đọc được: `Model_Data_Excerpt.json`, `Quan_he_khoa_ngoai.csv`, `Danh_muc_so_do.csv`.
3. `docs/diagrams/mermaid/` – 65 sơ đồ của tài liệu 07 (CL lớp, ERD, SQ tuần tự, AC hoạt động).
4. `docs/modules/<MÃ>.md` – tóm tắt sinh tự động cho từng phân hệ. Đọc tệp này trước khi sửa mã của phân hệ.
5. `docs/adr/` và `docs/decisions/open-decisions.md` – quyết định kiến trúc và điểm nghiệp vụ còn mở.

Nếu hai nguồn mâu thuẫn, **dừng lại và hỏi**; không tự chọn một bên.
Nếu việc được giao phụ thuộc một quyết định đang “Chưa chốt”, nêu rõ mã quyết định và dừng lại.

## 3. Công nghệ

| Lớp | Công nghệ |
| --- | --- |
| API, Worker | C#, .NET 10 (LTS), ASP.NET Core, EF Core 10 |
| CSDL | SQL Server 2022 trở lên, mỗi phân hệ một schema |
| Web | React + TypeScript (Vite) |
| Mobile | React Native (giai đoạn 7) |
| Tệp bằng chứng | Giao diện `IFileStore`; triển khai theo ADR (S3 hoặc thư mục NAS chỉ ghi thêm) |
| Triển khai | Docker trên máy chủ Linux nội bộ |

## 4. Cấu trúc repo

```text
src/Ems.Api/                     host HTTP: xác thực (OIDC, Dev-Token), endpoint, OpenAPI, khởi tạo
src/Ems.Worker/                  Outbox, gửi email/SMS/Zalo/push, việc định kỳ (nhắc hạn, máy chấm công, dọn dữ liệu)
src/Modules/<Phân hệ>/           17 phân hệ (modular monolith), mỗi phân hệ 4 project:
    Ems.Modules.<X>.Domain           entity, enum trạng thái, quy tắc thuần (không phụ thuộc EF/HTTP)
    Ems.Modules.<X>.Application      use case, quyền, DTO đọc
    Ems.Modules.<X>.Infrastructure   EF Core (DbContext + migration riêng), endpoint, đăng ký module
    Ems.Modules.<X>.Contracts        giao diện gọi chéo phân hệ (I<X>ModuleApi)
src/BuildingBlocks/              phần dùng chung: SharedKernel, Application, Infrastructure, Web
src/Shared/EmsModules.cs         danh sách phân hệ dùng chung cho API và Worker
web/                             React + TypeScript (Vite, Ant Design); e2e/ = Playwright
mobile/                          React Native + Expo (Expo Router)
tests/                           Ems.UnitTests, Ems.IntegrationTests (SQL Server thật), Ems.ArchitectureTests
tools/                           ModelGen (sinh mã từ docs/model), LoadTest, RestoreCheck, TimeClockSimulator, dev-seed, uat, uat-plan,
                                 guide-screenshots, convert_sources.py, gen_module_docs.py
deploy/                          Dockerfile/compose, script CSDL (deploy/sql), sao lưu, UAT
docs/                            xem mục 2
```

Tên thư mục phân hệ trong mã = tên schema SQL (xem `docs/modules/README.md`).

## 5. Lệnh thường dùng

```bash
docker compose -f deploy/docker-compose.dev.yml up -d   # SQL Server, Mailpit, Seq cho môi trường Dev
dotnet build EMS.sln
dotnet test EMS.sln
dotnet run --project src/Ems.Api
dotnet run --project src/Ems.Worker
npm --prefix web install && npm --prefix web run dev
dotnet run --project tools/ModelGen   # sinh lại thư mục Generated/ theo tools/ModelGen/modelgen.json (mô hình ở docs/model)
```

## 6. Quy tắc bắt buộc

**Nghiệp vụ**

1. Không tự nghĩ ra quy tắc nghiệp vụ. Mỗi quy tắc cài đặt phải trích được mã FR, BR hoặc mã sơ đồ; ghi mã đó trong chú thích hoặc tên test.
2. Mỗi nhánh `alt/else` trên sơ đồ tuần tự và mỗi hình thoi trên sơ đồ hoạt động phải có ít nhất một test.
3. Đổi trạng thái chỉ qua phương thức của entity hoặc máy trạng thái; có test cho chuyển hợp lệ và chuyển bị chặn.
4. EQC: chỉ `Eligible` cho phép giao dịch; `Not_Eligible` và `Undetermined` đều chặn. Kiểm tra lúc đặt lịch **và** lặp lại lúc bắt đầu dùng. Đang gia hạn không kéo dài giấy cũ. Xem `docs/architecture/equipment-eligibility.md`.
5. Email: `Accepted_By_Provider` không phải `Delivered`. Mất phản hồi sau khi gửi ghi `Unknown` và chờ đối soát, **không tự gửi lại**.
6. Kỳ lương, chứng từ kho, văn bản đã phát hành không sửa trực tiếp; thay đổi bằng hồ sơ điều chỉnh hoặc phiên bản mới.

**Bảo mật và dữ liệu**

7. Kiểm tra quyền và phạm vi `Company_ID` tại API/use case, không chỉ ở giao diện. Quản trị kỹ thuật không mặc nhiên xem được lương hay hồ sơ hạn chế (AC12).
8. Ghi dữ liệu nghiệp vụ + `Audit_Log` + `Outbox_Event` trong **cùng một transaction** (SQ00). Không gọi email, ngân hàng hay hệ thống ngoài bên trong transaction.
9. Cập nhật có `Row_Version`: API nhận `If-Match`, xung đột phiên bản trả `412 Precondition Failed` (ADR-0009, chốt C1 ngày 2026-12-12); xung đột trạng thái nghiệp vụ trả `409 Conflict`.
10. Không xóa cứng dữ liệu nghiệp vụ, không dùng cascade delete. 12 bảng chỉ thêm (Audit_Log, Email_Attempt, SLA_Event, Document_Version, Document_Read, Session_Revocation, Attendance_Raw, Debt_Settlement, Equipment_Certificate_Document, Equipment_Eligibility_Log, Risk_Assessment, Case_Activity) không có API sửa/xóa.
11. Trường `*_Source_Type/_Source_ID`, `*_Resource_Type/_Resource_ID` là liên kết đa loại: không tạo FK, kiểm tra tồn tại ở tầng ứng dụng.
12. Không đưa mật khẩu, chuỗi kết nối, khóa API vào repo. Dùng user-secrets khi Dev và biến môi trường khi triển khai.

**Mã**

13. Tên bảng/cột SQL giữ nguyên sổ dữ liệu 06. Bảng trùng từ khóa T-SQL luôn viết đủ: `[Security].[User]`, `[Service].[Case]`.
14. Thời gian: dùng `TimeProvider` được inject, lưu `DateTimeOffset` UTC. Không dùng `DateTime.Now`/`DateTime.UtcNow` trực tiếp.
15. Khóa `Guid` để EF Core sinh tuần tự (mặc định của provider SQL Server). Không dùng `Guid.CreateVersion7()` làm khóa clustered.
16. Không sửa hoặc xóa test để làm test qua. Nếu cho rằng test sai, giải thích và hỏi.
17. Không thêm thư viện NuGet/npm mới khi chưa nêu lý do trong mô tả PR.
18. Phần sinh tự động (thư mục `Generated/`) không sửa tay; sửa mô hình hoặc ModelGen rồi sinh lại.
19. Đa ngôn ngữ (ADR-0013): mọi chữ hiển thị cho người dùng phải có bản tiếng Anh. Máy chủ: câu tiếng Việt + mục trong `Localization/en.json`
    của project (câu có tham số dùng `Texts.F`, chữ lưu vào CSDL mà hiển thị theo người xem dùng `LocalizedText.Encode`). Web/app: khóa trong
    `vi.ts` và bản tiếng Anh tương ứng. Bảng biểu báo cáo, tệp xuất, tệp mẫu nhập giữ tiếng Việt.

## 7. Khi nhận một việc

1. Xác định phân hệ, đọc `docs/modules/<MÃ>.md` và sơ đồ liên quan trong `docs/diagrams/mermaid/`.
2. Kiểm tra `docs/decisions/open-decisions.md`; nếu phụ thuộc mục “Chưa chốt” thì dừng và báo.
3. Liệt kê ca kiểm thử từ nhánh trên sơ đồ, chờ người duyệt nếu việc chạm quyền, tiền, số tồn hoặc hiệu lực giấy tờ.
4. Viết test, rồi viết mã, chạy `dotnet test`.
5. Mô tả PR ghi mã FR/BR/sơ đồ và checklist trong `docs/architecture/conventions.md#definition-of-done`.

## 8. Thuật ngữ

| Thuật ngữ | Nghĩa |
| --- | --- |
| Eligible / Not_Eligible / Undetermined | Kết quả đánh giá thiết bị được phép dùng / không được / chưa đủ dữ liệu để kết luận (cũng chặn) |
| Outbox | Bảng `Outbox_Event` ghi cùng transaction nghiệp vụ; Worker đọc và xử lý sau |
| Lease | Khóa nhận việc có hạn (`Outbox_Event_Lease_Until`) để hai Worker không xử lý trùng |
| Accepted_By_Provider | Dịch vụ email đã nhận thư; chưa chắc đã tới hộp thư |
| Unknown | Không biết thư đã gửi hay chưa; phải đối soát trước khi gửi lại |
| Khoảng [đầu, cuối) | Bao gồm thời điểm đầu, loại trừ thời điểm cuối (quy ước D16) |
