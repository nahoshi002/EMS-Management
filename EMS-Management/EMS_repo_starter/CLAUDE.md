# CLAUDE.md

Quy tắc chung của dự án nằm trong AGENTS.md; Claude Code nạp tệp đó qua dòng dưới.

@AGENTS.md

## Ghi chú riêng cho Claude Code

- Trước khi sửa mã một phân hệ, đọc `docs/modules/<MÃ>.md` và các tệp `.mmd` được liệt kê trong đó.
- Với việc nhiều bước, lập danh sách ca kiểm thử trước và chờ người dùng xác nhận khi việc chạm quyền, tiền, số tồn hoặc hiệu lực giấy tờ.
- Sau khi sửa mã, chạy `dotnet build EMS.sln` và `dotnet test EMS.sln`; báo kết quả thật, kể cả khi lỗi.
- Không chạy migration lên CSDL dùng chung; chỉ tạo migration và script `--idempotent`.
