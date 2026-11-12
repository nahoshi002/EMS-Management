# Tài liệu nguồn

Đặt bộ tài liệu EMS gốc vào thư mục này, rồi chạy `python tools/convert_sources.py docs/source` để có bản Markdown/CSV cho AI đọc.
Giữ cả tệp gốc (.docx, .xlsx, .pdf) để đối chiếu.

| Số | Tài liệu | Định dạng gốc | Trạng thái trong repo |
| --- | --- | --- | --- |
| 01–05 | Bộ yêu cầu EMS (SRS, FR, NFR, BR, quy trình, UAT) | .docx | Cần bổ sung |
| 06 | Sổ yêu cầu dữ liệu (105 thực thể, 1.302 trường) | .xlsx | Cần bổ sung; bản trích JSON ở `docs/model/` |
| 07 | Tài liệu sơ đồ hệ thống, phiên bản 1.0 ngày 03/11/2026 | .docx, .pdf | Đã có: tệp gốc, bản Markdown `07_Tai_lieu_so_do_he_thong_EMS.md` (hình thay bằng liên kết tới `docs/diagrams/mermaid/`) |

Mã băm SHA-256 của bảng tính nguồn dùng để dựng tài liệu 07:
`79863e8e9c9b17c2ea64bdbdb3fc8a7b6b9b6442de2dbdac4170c3c4c6b8e140`.
Khi thêm sổ 06, kiểm tra mã băm để chắc là cùng phiên bản (`sha256sum` trên Linux, `Get-FileHash` trên Windows).
