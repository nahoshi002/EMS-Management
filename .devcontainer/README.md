# Chạy EMS trên GitHub Codespaces

Chạy toàn bộ hệ thống (SQL Server, API, Worker, web, Mailpit) trên máy ảo của GitHub, không cần cài gì trên máy mình.
Dùng chính `deploy/docker-compose.dev.yml` + `deploy/docker-compose.app.yml` (xem [deploy/README.md](../deploy/README.md), mục "Thử trên máy khách").
Môi trường **Development, chỉ để thử với dữ liệu mẫu** – không nhập dữ liệu thật của bệnh viện.

## Mở

1. Trên trang repo: **Code → Codespaces → Create codespace on master** (hoặc nhánh khác). Máy được chọn tự động: 4 lõi, 16 GB RAM.
2. Lần đầu mất khoảng **10–20 phút**: dựng image .NET/Node, tạo CSDL, nạp dữ liệu mẫu. Theo dõi tiến độ ở terminal
   (Command Palette → "Codespaces: View Creation Log"). Xong khi thấy dòng **"EMS đã chạy."**
3. Tab **PORTS** → dòng **Web EMS (8443)** → biểu tượng quả địa cầu để mở web.
4. Đăng nhập: **Đăng nhập nhanh (Dev-Token)**, mã công ty `NAH`, tên đăng nhập `admin`.
   Có dữ liệu mẫu thì dùng thêm các tài khoản `giamdoc`, `tknoi`, `bsnoi`, `toanquyen`… (danh sách: [tools/dev-seed/README.md](../tools/dev-seed/README.md)).

| Cổng | Dùng để |
| --- | --- |
| 8443 – Web EMS | Giao diện web và cổng khách hàng |
| 5080 – API | Tài liệu API ở đường dẫn `/scalar` |
| 8025 – Mailpit | Xem thư Worker gửi |

"Đăng nhập bằng tài khoản EMS": `admin` + mật khẩu ở dòng `EMS_ADMIN_INITIAL_PASSWORD` trong `deploy/.env` (tệp tạo riêng cho codespace, không commit).

## Cho người khác cùng xem

Cổng mặc định **Private**: chỉ chủ codespace mở được (đăng nhập GitHub). Muốn chia sẻ: tab PORTS → chuột phải cổng 8443 →
**Port Visibility → Public**. Khi đó ai có đường dẫn cũng vào được trang đăng nhập – chỉ dùng với dữ liệu mẫu, đổi lại Private khi xong.

## Thời gian dùng và chi phí

- Tính vào hạn mức miễn phí của tài khoản GitHub cá nhân (120 core-giờ/tháng ≈ 30 giờ máy 4 lõi, 15 GB lưu trữ). Xem ở
  Settings → Billing.
- Codespace tự dừng sau 30 phút không dùng; dừng không mất dữ liệu, mở lại thì hệ thống tự chạy lại (khoảng 1–2 phút).
- Không dùng nữa thì xóa codespace (github.com/codespaces) để không tốn lưu trữ.

## Lệnh hay dùng (terminal trong codespace)

| Việc | Lệnh |
| --- | --- |
| Lấy mã mới và dựng lại | `git pull && bash .devcontainer/start.sh build` |
| Xem log | `docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env logs -f ems-api ems-worker` |
| Trạng thái container | `docker ps` |
| Nạp lại dữ liệu mẫu (CSDL mới) | `pwsh -File tools/dev-seed/seed-dev.ps1` |

## Đọc mã C# trong codespace

Codespace có sẵn .NET SDK 10 (feature `dotnet` trong `devcontainer.json`) để phần mở rộng C# đọc được mã và chạy `dotnet test`.
Codespace tạo trước ngày 2026-12-10 chưa có SDK (hiện thông báo ".NET SDK not found"): Command Palette →
**Codespaces: Rebuild Container** một lần. Dựng lại không mất mã đã commit; thay đổi chưa commit trong thư mục repo vẫn giữ.
