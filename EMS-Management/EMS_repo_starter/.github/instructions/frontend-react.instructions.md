---
applyTo: "web/**,mobile/**"
description: "Quy ước React + TypeScript cho web và React Native"
---

# Quy ước frontend

- TypeScript `strict`. Kiểu dữ liệu API sinh từ OpenAPI của `Ems.Api`, không viết tay.
- Mỗi phân hệ một thư mục trong `web/src/features/<phan-he>/`, tên trùng mã phân hệ viết thường (`eqc`, `ast`).
- Giao diện chỉ ẩn/hiện theo quyền để dễ dùng; quyết định quyền nằm ở API. Không giả định API cho phép vì nút đang hiện.
- Giữ `ETag` của bản ghi đang sửa và gửi `If-Match`; khi nhận 409, giữ bản nháp của người dùng và cho xem bản mới.
- Hiển thị thời gian theo `Asia/Ho_Chi_Minh`; gửi lên API dạng ISO 8601 có offset.
- Kết quả `Undetermined` của thiết bị hiển thị là bị chặn kèm lý do, không hiển thị như cảnh báo có thể bỏ qua.
- Văn bản giao diện tiếng Việt, gom trong tệp ngôn ngữ, không rải chuỗi trong component.
- Kiểm thử: component bằng Vitest + Testing Library; luồng chính bằng Playwright trong `tests/E2E`.
