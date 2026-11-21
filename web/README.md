# EMS Web (React)

Vite + React 18 + TypeScript strict + Ant Design (vi_VN) + TanStack Query + React Router.
Quy ước: `EMS-Management/EMS_repo_starter/.github/instructions/frontend-react.instructions.md`.

## Chạy khi phát triển

1. Chạy API ở `http://localhost:5080` (Visual Studio profile, hoặc `dotnet run --project src/Ems.Api` với biến môi trường
   như `src/README.md`). Môi trường Development mới bật Dev-Token.
2. Cài Node 20+ (hoặc dùng Node đi kèm Visual Studio:
   `C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Microsoft\VisualStudio\NodeJs`).
3. Trong thư mục `web/`:

```powershell
npm ci
npm run dev        # http://localhost:5173 – /api được proxy sang http://localhost:5080
```

Đổi địa chỉ API: đặt biến `EMS_API_URL` trước `npm run dev`.

Đăng nhập (KT-01) – biến build `VITE_AUTH_MODE`:

- `dev-token` (mặc định khi `npm run dev`): form mã công ty (vd. `NAH`) + tên đăng nhập, API chỉ bật ở Development. Trang
  đăng nhập có thêm nút **Đăng nhập bằng tài khoản EMS** để thử luồng OIDC thật.
- `oidc` (mặc định khi `npm run build`): chuyển sang trang đăng nhập của máy chủ EMS (`/connect/authorize`, mã ủy quyền +
  PKCE, `src/auth/oidc.ts`), quay về `/auth/callback`; refresh token tự làm mới access token; đăng xuất qua `/connect/endsession`.
  Client mặc định `ems-web` (đổi bằng `VITE_OIDC_CLIENT_ID`), phải khai báo ở `Auth:Oidc:Clients` của API.

Vite proxy chuyển `/api`, `/connect`, `/account`, `/.well-known` sang API nên SPA và máy chủ đăng nhập cùng nguồn như khi triển khai.

## Lệnh

| Lệnh | Việc |
|---|---|
| `npm run gen:api` | Sinh lại `src/api/schema.d.ts` từ OpenAPI của API đang chạy – **không sửa tay** |
| `npm run typecheck` | Kiểm tra kiểu |
| `npm test` | Vitest + Testing Library |
| `npm run build` | Build vào `dist/` |
| `npm run e2e` | Playwright E2E (giao diện + API) trên Google Chrome đã cài; `e2e:headed` để xem trình duyệt, `e2e:report` mở báo cáo |

Sau khi đổi hợp đồng API (DTO, endpoint) phải chạy `npm run gen:api` và commit `schema.d.ts` cùng thay đổi.

### E2E (`e2e/*.e2e.ts`)

- Cần API dev đang chạy tại `http://localhost:5080` (Development, LocalDB có dữ liệu thử); Vite tự bật nếu chưa chạy.
  Đổi địa chỉ bằng `E2E_API_URL`, `E2E_WEB_URL`, mã công ty bằng `E2E_COMPANY` (mặc định `NAH`).
- Dùng tài khoản thử trên LocalDB: `admin` (SYS), `xl8889` (CRM/CASE), `rm95984` (PRJ/RSK/CASE), `nhap24467` (nhập Nhân viên).
  Ô chọn người phụ trách theo nhân viên dùng nhân viên có tài khoản `NV58450` (đổi bằng `E2E_EMPLOYEE_WITH_ACCOUNT`).
- Không tải trình duyệt riêng (`channel: 'chrome'`). Các luồng tạo dữ liệu thử có mã duy nhất (`KHE2E…`, "Sự cố E2E …") và để lại trên LocalDB.
- Chưa chạy trong CI: cần môi trường API + dữ liệu thử dùng chung.

## Cấu trúc

- `src/api` – client (openapi-fetch), ProblemDetails, kiểu sinh.
- `src/auth` – token, `/Me`, mã quyền, `<Can>`.
- `src/i18n/vi.ts` – toàn bộ chuỗi giao diện.
- `src/shared` – bảng phân trang, biểu mẫu có If-Match và xử lý 412 (giữ bản nháp, hiện bản mới), tra cứu danh mục.
- `src/features/<mã phân hệ>` – org, hr, iam, doc, sys.

Ẩn/hiện theo quyền chỉ để tiện dùng; API luôn kiểm tra quyền.
