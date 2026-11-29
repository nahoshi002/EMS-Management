# EMS NAH Management

**Hệ thống quản trị nội bộ cho bệnh viện**: tổ chức, nhân sự, chấm công, lương, tài chính, thiết bị y tế và kiểm định, kho, mua sắm, văn bản,
đào tạo, dự án, rủi ro, chăm sóc khách hàng và khiếu nại. Hệ thống gồm web cho cán bộ, cổng cho khách hàng và app di động cho nhân viên.
Mọi phân hệ dùng chung một quy trình trình duyệt và một bộ phân quyền.

> **Trạng thái (2026-11-29):** đã làm xong mã của 8 giai đoạn trong [lộ trình](docs/plan/roadmap.md) (GĐ 0–7). Đang chờ máy chủ UAT để
> chạy [kế hoạch UAT 192 ca](docs/plan/uat-plan-2026-11-22.md), chạy thử song song và go-live. Nhánh `develop` = phát triển, `master` = bản phát hành.

---

## Chức năng

| Nhóm | Phân hệ (mã) | Nội dung chính |
| --- | --- | --- |
| Nền tảng | Tổ chức (ORG), Tài khoản & quyền (IAM), Nền tảng (SYS) | Chi nhánh, đơn vị, chức danh, trưởng/phó đơn vị; tài khoản EMS đăng nhập OIDC, vai trò, phạm vi quyền (Công ty/Đơn vị/Bản thân), ủy quyền; quy trình duyệt nhiều cấp, nhập/xuất Excel, nhật ký kiểm toán, cấu hình hệ thống trên màn hình |
| Nhân sự | Nhân sự (HR), Chứng chỉ (CER), Đào tạo (TRN) | Hồ sơ, hợp đồng, quyết định, thử việc, nghỉ việc, tự cập nhật hồ sơ; chứng chỉ hành nghề và nhắc hạn; khóa học, cam kết đào tạo |
| Thời gian & lương | Chấm công (TIME), Lương (PAY) | Ca, phân ca bệnh viện, đổi ca; máy chấm công ZKTeco qua IP; chấm công GPS trên app; đơn nghỉ; bảng lương theo công thức, phiếu lương |
| Thiết bị | Thiết bị (AST), Kiểm định (EQC) | Danh mục, giao nhận, bảo trì, đặt lịch dùng; giấy kiểm định/hiệu chuẩn; thiết bị không đủ điều kiện thì bị chặn đặt lịch và chặn khi bắt đầu dùng |
| Tài chính & vật tư | Tài chính (FIN), Mua sắm (PUR), Kho (INV) | Ngân sách, giữ chỗ, đề nghị thanh toán, công nợ; nhu cầu, báo giá, đơn mua, đối chiếu ba chiều; kho, lô, hạn dùng, kiểm kê |
| Văn bản | Văn bản (DOC) | Sổ văn bản, phiên bản, phát hành, giao việc, xác nhận đã đọc, lưu trữ theo hạn; ký số **VNPT SmartCA** |
| Dự án & rủi ro | Dự án (PRJ), Rủi ro (RSK) | Dự án, công việc, mốc, timesheet; rủi ro, sự cố, hành động khắc phục |
| Khách hàng | CRM, Khiếu nại (CASE), Email & thông báo (EML) | Khách hàng, liên hệ, cơ hội; chương trình chăm sóc qua Email/SMS/**Zalo OA**, khảo sát hài lòng; khiếu nại có SLA, cổng khách hàng; thông báo trong hệ thống và đẩy lên app |

Chức năng dùng chung trên mọi phân hệ:
- trang chủ theo quyền;
- danh sách có phân trang, tìm kiếm, lọc theo cột và bộ lọc đã lưu;
- xuất Excel, báo cáo Excel/PDF theo thể thức **NĐ 30/2020**;
- bản đồ vùng chấm công (Google Maps);
- công cụ quản trị vượt quyền có ghi lý do và nhật ký.

## Kiến trúc

```text
  Trình duyệt (web, cổng khách hàng) ──HTTPS──► nginx (ems-web) ──► ems-api (ASP.NET Core, máy chủ OIDC) ──► SQL Server
  App di động (iOS/Android) ──────────HTTPS──────────────────────►       │  ghi Outbox cùng giao dịch          ▲
                                                                          ▼                                      │
                              ems-worker: Outbox, email/SMS/Zalo/push, nhắc hạn, kéo máy chấm công, dọn dữ liệu ──┘
```

- **Modular monolith:** 17 thư mục phân hệ (`src/Modules`). Mỗi phân hệ có schema SQL riêng, DbContext và migration riêng. Các phân hệ chỉ
  gọi nhau qua giao diện `I<X>ModuleApi` ([ADR-0001](docs/adr/0001-modular-monolith.md)).
- **Outbox trong SQL Server:** dữ liệu nghiệp vụ, nhật ký kiểm toán và sự kiện ghi trong cùng một giao dịch. Worker xử lý sau
  ([ADR-0004](docs/adr/0004-outbox-in-sql-server.md)).
- **Đăng nhập:** tài khoản EMS qua máy chủ OIDC nằm ngay trong API (OpenIddict); sau này nối thêm AD bệnh viện
  ([ADR-0006](docs/adr/0006-oidc-server-in-api.md)).
- Các quyết định kiến trúc khác: [docs/adr](docs/adr/README.md).

## Công nghệ

| Lớp | Công nghệ |
| --- | --- |
| API, Worker | C# · .NET 10 · ASP.NET Core · EF Core 10 · OpenIddict · ClosedXML / MigraDoc (Excel, PDF) |
| CSDL | SQL Server 2022 (mỗi phân hệ một schema) |
| Web | React 18 · TypeScript · Vite · Ant Design 5 · TanStack Query |
| App di động | React Native · Expo SDK 58 · Expo Router |
| Kiểm thử | xUnit (đơn vị, tích hợp trên SQL Server thật, kiến trúc) · Vitest · Playwright · Jest |
| Triển khai | Docker (nginx, ems-api, ems-worker) trên máy chủ Linux nội bộ · GitHub Actions · GHCR |

## Cấu trúc repo

```text
src/        Ems.Api, Ems.Worker, Modules/<phân hệ>/{Domain,Application,Infrastructure,Contracts}, BuildingBlocks/
web/        ứng dụng web (React) + e2e/ (Playwright)
mobile/     app di động (Expo)
tests/      Ems.UnitTests, Ems.IntegrationTests, Ems.ArchitectureTests
tools/      ModelGen (sinh mã từ mô hình dữ liệu), LoadTest, RestoreCheck, TimeClockSimulator, dev-seed, công cụ UAT/tài liệu
deploy/     Dockerfile, docker compose (máy thử, UAT/production), script CSDL, sao lưu, mẫu cấu hình env
docs/       tài liệu nguồn, mô hình, sơ đồ, phân hệ, ADR, kế hoạch, hướng dẫn sử dụng
AGENTS.md   quy tắc bắt buộc cho người và AI coding agent (CLAUDE.md, .github/ nạp tệp này)
```

## Bắt đầu nhanh

### Chạy thử toàn bộ hệ thống bằng Docker (không cần cài .NET, Node)

```bash
git clone <địa-chỉ-repo> EMS && cd EMS && git checkout develop
powershell -ExecutionPolicy Bypass -File deploy/new-env.ps1      # Linux/macOS: bash deploy/new-env.sh
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d --build
```

Mở https://localhost:8443. Đăng nhập nhanh bằng mã công ty `NAH`, tài khoản `admin`.

Yêu cầu máy, nạp dữ liệu mẫu, cho máy khác trong LAN cùng thử: [deploy/README.md – Thử trên máy khách](deploy/README.md).

### Phát triển

Cần .NET 10 SDK, Node.js 24, SQL Server (LocalDB hoặc container `deploy/docker-compose.dev.yml`).

```bash
dotnet build EMS.sln
dotnet run --project src/Ems.Api          # http://localhost:5080 – tài liệu API: /scalar
dotnet run --project src/Ems.Worker
npm --prefix web install && npm --prefix web run dev      # http://localhost:5173
npm --prefix mobile install && npm --prefix mobile start  # Expo Go trên điện thoại
```

- Chuỗi kết nối đặt bằng `dotnet user-secrets` hoặc biến môi trường `ConnectionStrings__Ems`, không ghi vào `appsettings.json`.
- Ở môi trường Development, API tự tạo bảng và khởi tạo công ty NAH cùng tài khoản `admin`.
- Dữ liệu mẫu: [tools/dev-seed](tools/dev-seed/README.md).

### Kiểm thử

```bash
dotnet test EMS.sln          # đơn vị + kiến trúc; tích hợp chạy khi đặt EMS_INTEGRATION_SQL (SQL Server thật)
npm --prefix web test        # Vitest
npm --prefix web run e2e     # Playwright (cần API dev ở cổng 5080)
npm --prefix mobile test     # Jest
```

CI (GitHub Actions) chạy build, test, kiểm tra kiểu API web/app khớp OpenAPI, rồi dựng image Docker.

## Triển khai

- **UAT/production:** image trên GHCR theo tag (`develop-<sha>` cho UAT, `X.Y.Z` cho production); SQL Server ở máy chủ riêng; DBA chạy
  script `deploy/sql` (API không tự migrate); TLS ở nginx.
  - Hướng dẫn: [deploy/README.md](deploy/README.md), [deploy/uat/README.md](deploy/uat/README.md).
  - Hướng dẫn cài đặt chi tiết (Ubuntu, Windows, cloud): [docs/guides/22-cai-dat-he-thong.md](docs/guides/22-cai-dat-he-thong.md).
- **Cấu hình:** mẫu đầy đủ mọi tham số ở [deploy/prod/ems.env.example](deploy/prod/ems.env.example). Nhiều tham số tích hợp (SMTP, Zalo,
  SmartCA, Google Maps…) sửa được ngay trên màn **Cấu hình hệ thống**.
- **Vận hành:** [sao lưu – khôi phục](docs/plan/backup-restore-runbook.md), [sổ tay vận hành](docs/guides/21-van-hanh.md).

## Tài liệu

| Tài liệu | Nội dung |
| --- | --- |
| [docs/source](docs/source/README.md) | Bộ tài liệu gốc 01–07: yêu cầu nghiệp vụ, SRS, kiến trúc dữ liệu & API, phân quyền & giao diện, nghiệm thu, sổ dữ liệu, sơ đồ – **nguồn sự thật số 1** |
| [docs/model](docs/model), [docs/diagrams](docs/diagrams/README.md) | Mô hình dữ liệu máy đọc được (105 thực thể, 1.302 trường), 65 sơ đồ Mermaid |
| [docs/modules](docs/modules/README.md) | Tóm tắt từng phân hệ: bảng, khóa ngoại, FR/BR, sơ đồ liên quan |
| [docs/adr](docs/adr/README.md), [docs/decisions](docs/decisions/open-decisions.md) | Quyết định kiến trúc, quyết định nghiệp vụ đã chốt / còn mở |
| [docs/plan](docs/plan/roadmap.md) | Lộ trình, kế hoạch UAT, đo tải, rà soát bảo mật, sao lưu |
| [docs/guides](docs/guides/README.md) | Hướng dẫn sử dụng từng phân hệ (có ảnh màn hình), app di động, vận hành, cài đặt |
| [AGENTS.md](AGENTS.md) | Quy tắc phát triển bắt buộc: nghiệp vụ, bảo mật, dữ liệu, mã nguồn |

## Đóng góp

- Đọc [AGENTS.md](AGENTS.md) trước khi sửa mã. Không tự đặt quy tắc nghiệp vụ: mỗi quy tắc phải trích được mã FR/BR/sơ đồ.
- Không xóa cứng dữ liệu nghiệp vụ. Không đưa bí mật vào repo.
- Làm việc trên `develop`, commit theo Conventional Commits (`feat(time): …`, `fix(web): …`).
- Thư mục `Generated/` do ModelGen sinh: sửa mô hình hoặc `tools/ModelGen/modelgen.json` rồi sinh lại, không sửa tay.
- Không chạy migration lên CSDL dùng chung; chỉ tạo migration và script `--idempotent`.

---

Phần mềm nội bộ, repo riêng tư; không phát hành công khai.
