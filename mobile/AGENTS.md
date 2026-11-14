# App di động EMS (KT-05 / GĐ 7)

Quy tắc chung của repo (AGENTS.md ở gốc) vẫn áp dụng. Riêng app di động:

- Expo SDK 58, React Native, TypeScript strict, Expo Router (màn hình trong `src/app/`, mã khác ngoài thư mục này).
- Expo thay đổi mỗi SDK: trước khi dùng API Expo/React Native, đọc tài liệu đúng phiên bản `https://docs.expo.dev/versions/v58.0.0/`.
- Cài gói bằng `npx expo install <gói>` (chọn phiên bản tương thích SDK); không thêm gói khi chưa có lý do.
- Kiểu API chỉ lấy từ `src/api/schema.d.ts` (`npm run gen:api` khi API chạy ở 5080, phải trùng bản của web – CI kiểm tra).
- Chuỗi giao diện ở `src/i18n/vi.ts`; nhãn dùng chung với web ở `src/i18n/shared.ts`.
- Giờ hiển thị theo Asia/Ho_Chi_Minh (`src/lib/dates.ts`); gửi If-Match cho thao tác có phiên bản.
- Token chỉ lưu trong `expo-secure-store`; không ghi token/mật khẩu vào log hay mã nguồn.
- Không tạo hay sửa tay thư mục `android/`, `ios/` (Continuous Native Generation – cấu hình qua `app.json`).
- Trước khi báo xong: `npm run typecheck` và `npm test`.
