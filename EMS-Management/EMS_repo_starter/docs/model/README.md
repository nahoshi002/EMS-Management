# Mô hình dữ liệu và danh mục sơ đồ

Các tệp ở đây lấy nguyên từ gói “Bộ sơ đồ EMS NAH v1.0” (tài liệu 07). Đây là đầu vào của ModelGen và của `docs/modules/`.

| Tệp | Nội dung |
| --- | --- |
| `Model_Data_Excerpt.json` | 105 thực thể (`entities`) và 1.302 trường (`fields`) trích từ sổ 06 |
| `Quan_he_khoa_ngoai.csv` | 465 FK: 163 nghiệp vụ, 104 công ty, 198 dấu vết |
| `Danh_muc_so_do.csv` | 65 sơ đồ: mã, loại, phân hệ, FR, BR, quy trình, ghi chú |
| `Quan_he_tren_so_do.csv` | Giải thích mã R (FK) và L (liên kết logic) trên từng hình; mã chỉ có nghĩa trong hình đó |
| `Diagram_Model.json` | Cấu trúc dùng để dựng 65 sơ đồ |
| `Kiem_tra_mo_hinh.json` | Kết quả kiểm tra khi xuất gói |

## Kiểm tra bổ sung ngày 06/11/2026

- 65/65 tệp `.mmd` biên dịch không lỗi bằng Mermaid CLI (`mmdc`). `Kiem_tra_mo_hinh.json` vẫn ghi “not run” vì được tạo trước lần kiểm tra này.
- 465 FK đều trỏ tới thực thể có trong `Model_Data_Excerpt.json`.
- 104 thực thể có `Company_ID` (trừ `Company`); 93 thực thể có `Row_Version`; 12 thực thể còn lại là bản ghi chỉ thêm.
- 154 mã FR xuất hiện trong `Danh_muc_so_do.csv`, khớp số FR của bộ tài liệu.

## Sinh lại `docs/modules/`

Các tệp trong `docs/modules/` và `docs/diagrams/README.md` sinh từ ba tệp đầu. Khi mô hình đổi, chạy từ gốc repo:

```bash
python tools/gen_module_docs.py docs/model docs
```

Không sửa tay phần bảng trong các tệp sinh ra.
