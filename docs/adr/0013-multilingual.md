# ADR-0013 · Đa ngôn ngữ (tiếng Việt + tiếng Anh), ngôn ngữ theo tài khoản, thư viện ngôn ngữ trên CSDL

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-29)
- **Phạm vi:** web, cổng khách hàng, app di động, máy chủ (lỗi, kiểm tra dữ liệu, nhãn, thông báo, push, email hệ thống, trang đăng nhập)

## Bối cảnh

Hệ thống ban đầu chỉ có tiếng Việt và không có cơ chế đa ngôn ngữ.

Chủ dự án yêu cầu thêm tiếng Anh với các điều kiện:
- áp dụng cho **mọi phần, trừ bảng biểu báo cáo**;
- ngôn ngữ **lưu theo tài khoản**;
- thư viện ngôn ngữ **lưu trên CSDL**. Màn hình dịch/cấu hình dành cho người có quyền sẽ làm sau.

## Quyết định

**1. Hai lớp bản dịch.**
- Bản dịch gốc đi kèm mã nguồn:
  - máy chủ: `Localization/en*.json` nhúng trong từng assembly;
  - web: `web/src/i18n/en.ts` và `en/*.ts`;
  - app: `mobile/src/i18n/en.ts`.
- Bảng `[Platform].[Translation]` chỉ giữ **bản sửa** (override). Bản sửa thắng bản gốc và có hiệu lực sau ≤ 30 giây (hoặc ngay khi gọi `ReloadNow`).
- Khóa trong bảng:
  - `server:<câu tiếng Việt gốc>` cho chữ máy chủ;
  - `web:<đường dẫn từ điển>` cho web;
  - `app:<đường dẫn>` cho app.
- Bản sửa của web/app được trả công khai qua `GET /api/v1/Public/Translation/{web|app}/{lang}` (chỉ có chữ giao diện).

**2. Máy chủ dùng "msgid = câu tiếng Việt gốc".**
- Mã nguồn vẫn viết câu tiếng Việt. `Texts.T(câu)` và `Texts.F(mẫu {0}…, tham số)` tra bản dịch theo chính câu đó.
- Lỗi tĩnh `Error.X("CODE", "câu")` được dịch tự động khi trả ProblemDetails (cả `title`, `detail`, `fieldErrors`). Mã lỗi `errorCode` không đổi.
- Câu có tham số được dịch ngay lúc tạo, trong ngôn ngữ của request.
- FluentValidation dùng `WithMessage(_ => Texts.T(...))`, nên chỗ trống `{PropertyName}`, `{MaxLength}` vẫn được điền.

**3. Ngôn ngữ của request.**
- Web/app gửi `Accept-Language: vi|en`. `RequestLanguageMiddleware` đặt `LanguageContext` (AsyncLocal).
- Middleware chỉ đổi `CurrentUICulture`, **không** đổi `CurrentCulture`, nên định dạng số/ngày trong tệp xuất giữ nguyên.
- Thiếu header hoặc giá trị lạ → tiếng Việt.

**4. Ngôn ngữ theo tài khoản.**
- Lưu ở bảng mở rộng `[Security].[User_Preference]`.
- `GET /Me` trả `language`; người dùng tự đổi bằng `PUT /Me/Language`.
- Web/app: sau khi đăng nhập, ngôn ngữ của tài khoản thắng lựa chọn trên máy.
- Web đổi ngôn ngữ bằng cách lưu rồi tải lại trang. Từ điển được chọn trước khi nạp các module, nên chữ dùng ở cấp module cũng đúng ngôn ngữ.
- App dựng lại cây giao diện ngay khi đổi.

**5. Nội dung tạo cho người nhận.**
- **Thông báo:** `NotificationRequest.Localized(..., () => Texts.F(...))`. Tiêu đề được dựng theo ngôn ngữ **từng người nhận** và lưu theo ngôn ngữ lúc tạo.
- **Push:** theo ngôn ngữ chủ thiết bị.
- **Email cổng khách hàng:** theo ngôn ngữ tài khoản cổng.
- **Nhật ký khiếu nại / SLA:** câu hệ thống mới lưu bằng `LocalizedText.Encode` (mẫu + tham số) và hiển thị theo người xem (`LocalizedText.Render`). Bản ghi cũ giữ nguyên chữ.

**6. Trang đăng nhập do máy chủ dựng.**
- Ngôn ngữ chọn theo thứ tự: `?lang` (nút VI/EN trên trang) → `ui_locales` mà web/app gửi khi chuyển đăng nhập → cookie `ems.lang` → `Accept-Language`.

## Giữ tiếng Việt (có chủ đích)

- **Bảng biểu:** báo cáo Excel/PDF và thể thức NĐ 30/2020, tệp xuất danh sách, tệp mẫu nhập, tệp lỗi nhập.
- **Dữ liệu người dùng nhập:** tên vai trò, danh mục, văn bản, mẫu email/chiến dịch.
- **Chữ đã lưu vào CSDL:**
  - ghi chú tương tác CRM, kết quả chạy chương trình chăm sóc;
  - nhật ký kiểm toán, lỗi kỹ thuật `LastError` của Zalo/Push/kênh;
  - bản chụp lỗi bảng lương, ghi chú bảng phân ca;
  - thông báo đã tạo trước khi người nhận đổi ngôn ngữ.
- **Dành cho lập trình viên/quản trị:** nhật ký máy chủ, mô tả OpenAPI, ngoại lệ cấu hình.
- **Ghi chú công thức** "trạng thái được tính" trên màn báo cáo Tài chính/Mua sắm: cùng DTO được dùng để in báo cáo.
- **Email gửi người liên hệ CRM không có tài khoản** (không biết ngôn ngữ).

## Cách thêm chữ mới

| Nơi | Cách thêm | Kiểm tra |
| --- | --- | --- |
| Máy chủ | Viết câu tiếng Việt như cũ, thêm bản dịch vào `Localization/en.json` của project. Công cụ `node tools/i18n/extract.cjs src` thêm khóa còn thiếu (giá trị rỗng) rồi điền; `--report` liệt kê số câu thiếu. | `TranslationCoverageTests` đỏ khi thiếu bản dịch cho lỗi, `Texts.T/F`, `[PermissionInfo]` hoặc tệp danh mục |
| Web | Thêm khóa vào `vi.ts` và `en/*.ts` (hoặc `en.ts`). | `tsc` báo thiếu khóa hoặc sai tham số; `i18n.test.ts` kiểm đủ khóa và không sót chữ tiếng Việt |
| App | Thêm khóa vào `vi.ts` và `en.ts`. | `tsc` và `__tests__/i18n-test.ts` |

## Hệ quả

- Sửa câu tiếng Việt ở máy chủ thì phải sửa khóa tương ứng trong `en.json` (test phủ bản dịch bắt lỗi này).
- Thêm ngôn ngữ thứ ba: thêm `Localization/<lang>.json`, `web/src/i18n/<lang>.ts`, app tương tự, và mã ngôn ngữ trong `Languages.Supported`.
## Màn Thư viện ngôn ngữ (2026-12-06)

- **Quyền.** Đường dẫn `/sys/languages`, quyền riêng `SYS.Language.Manage` (nhạy cảm). Quản trị kỹ thuật không mặc nhiên có quyền này.
- **API.** `GET /api/v1/Translation?Language=` trả bản gốc chữ máy chủ và mọi bản sửa. `PUT /api/v1/Translation` lưu một bản sửa:
  - khóa đã có dòng thì phải gửi `If-Match`;
  - giá trị trống = bỏ bản sửa. Cột `Translation_Value` cho phép NULL, dòng không bị xóa.
- **Hiệu lực.**
  - Máy chủ áp dụng ngay (`ITranslationCatalog.Reload`).
  - Web áp dụng khi người dùng mở lại trang.
  - App áp dụng khi đăng nhập hoặc mở lại phiên, và khi đổi ngôn ngữ (tải `Public/Translation/app/{lang}`).
- **Bản gốc để đối chiếu.**
  - Máy chủ: từ `en.json`.
  - Web: từ từ điển trong mã.
  - App: từ `web/src/features/sys/appTexts.json`. Tệp này sinh từ từ điển app; Jest `i18n-catalog-test` đỏ khi lệch. Cập nhật bằng `UPDATE_APP_TEXTS=1 npx jest i18n-catalog`.
- **Phạm vi sửa.** Chỉ sửa được mục chữ. Mục dạng hàm có tham số không sửa qua thư viện.
