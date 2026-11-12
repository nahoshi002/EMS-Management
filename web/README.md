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

Đăng nhập Dev-Token: mã công ty (vd. `NAH`) + tên đăng nhập. Lớp đăng nhập nằm ở `src/auth/providers.ts`; khi chốt
KT-01 sẽ thêm OIDC mà không đổi phần còn lại.

## Lệnh

| Lệnh | Việc |
|---|---|
| `npm run gen:api` | Sinh lại `src/api/schema.d.ts` từ OpenAPI của API đang chạy – **không sửa tay** |
| `npm run typecheck` | Kiểm tra kiểu |
| `npm test` | Vitest + Testing Library |
| `npm run build` | Build vào `dist/` |

Sau khi đổi hợp đồng API (DTO, endpoint) phải chạy `npm run gen:api` và commit `schema.d.ts` cùng thay đổi.

## Cấu trúc

- `src/api` – client (openapi-fetch), ProblemDetails, kiểu sinh.
- `src/auth` – token, `/Me`, mã quyền, `<Can>`.
- `src/i18n/vi.ts` – toàn bộ chuỗi giao diện.
- `src/shared` – bảng phân trang, biểu mẫu có If-Match và xử lý 412 (giữ bản nháp, hiện bản mới), tra cứu danh mục.
- `src/features/<mã phân hệ>` – org, hr, iam, doc, sys.

Ẩn/hiện theo quyền chỉ để tiện dùng; API luôn kiểm tra quyền.
