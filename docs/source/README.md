# Tài liệu nguồn

Bộ tài liệu EMS gốc (phiên bản 1.0, 03/11/2026) – **nguồn sự thật số 1** (AGENTS.md mục 2). Đọc `HUONG_DAN_DOC_TRUOC.txt` trước.
Bản Markdown/CSV cho AI đọc: `python tools/convert_sources.py docs/source`. Giữ tệp gốc để đối chiếu.

| Số | Tài liệu | Tệp |
| --- | --- | --- |
| – | Hướng dẫn đọc bộ tài liệu | `HUONG_DAN_DOC_TRUOC.txt` |
| – | Thiết kế EMS 12 phân hệ (bản phác thảo ban đầu) | `NAH_Management_Thiet_ke_EMS_12_phan_he.docx` |
| 01 | Phác thảo và yêu cầu nghiệp vụ, sổ quyết định | `01_Phac_thao_va_yeu_cau_nghiep_vu_EMS.docx` |
| 02 | Đặc tả yêu cầu phần mềm (FR, NFR, BR, tiêu chí chấp nhận) | `02_Dac_ta_yeu_cau_phan_mem_EMS.docx` |
| 03 | Kiến trúc dữ liệu và API | `03_Kien_truc_du_lieu_va_API_EMS.docx` |
| 04 | Quy trình, phân quyền và giao diện | `04_Quy_trinh_phan_quyen_va_giao_dien_EMS.docx` |
| 05 | Triển khai, kiểm thử và nghiệm thu (tiêu chí UAT mục 7) | `05_Trien_khai_kiem_thu_va_nghiem_thu_EMS.docx` |
| 06 | Sổ yêu cầu dữ liệu và nghiệm thu (105 thực thể, 1.302 trường; sheet UAT/Yêu cầu) – bản trích JSON ở `docs/model/` | `06_Danh_muc_yeu_cau_du_lieu_va_nghiem_thu_EMS.xlsx` |
| 07 | Tài liệu sơ đồ hệ thống (65 sơ đồ – bản Mermaid ở `docs/diagrams/mermaid/`) | `07_Tai_lieu_so_do_he_thong_EMS.docx`, `.pdf`, `.md`; `07_Huong_dan_su_dung.txt` |

Mã băm SHA-256 của sổ 06 dùng để dựng mô hình và tài liệu 07 (đã đối chiếu khớp 2026-11-29):
`79863e8e9c9b17c2ea64bdbdb3fc8a7b6b9b6442de2dbdac4170c3c4c6b8e140`.
Khi thay sổ 06 bằng phiên bản mới, kiểm mã băm (`sha256sum` trên Linux, `Get-FileHash` trên Windows) và sinh lại `docs/model/`, `docs/modules/`.
