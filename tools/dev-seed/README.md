# Dữ liệu mẫu cho DB dev (LocalDB)

Hai script dựng lại DB dev `EMS_NAH_Management` với ít dòng để dễ thử (chốt 2026-11-28). **Chỉ dùng trên máy dev**, không chạy trên UAT hay production.

| Script | Việc |
| --- | --- |
| `reset-dev-db.ps1 -Yes` | Dừng Ems.Api/Ems.Worker, **xóa trắng** `EMS_NAH_Management` trên `(localdb)\MSSQLLocalDB`. Không sao lưu, không hoàn tác được. Từ chối mọi máy chủ/CSDL khác. |
| `seed-dev.ps1` | Nạp dữ liệu mẫu qua API (Dev-Token), không ghi thẳng vào bảng và không chứa mật khẩu. |

## Thứ tự chạy

1. `powershell -File tools/dev-seed/reset-dev-db.ps1 -Yes`
2. Chạy **Ems.Api** (Development) cho tới khi `/health/ready` trả 200. API tự tạo bảng, công ty NAH, tài khoản `admin`.
   **Đừng** chạy Worker cùng lúc ở bước này: hai tiến trình cùng tạo CSDL sẽ khóa lẫn nhau.
3. Chạy **Ems.Worker**. Worker cần chạy để áp kết quả duyệt (đơn vị, nhân viên chuyển sang Đang hoạt động).
4. `powershell -File tools/dev-seed/seed-dev.ps1`. Mặc định gọi `http://localhost:5080`; đổi bằng tham số `-Api`.

## Dữ liệu sau khi nạp

**Tổ chức**
- Chi nhánh CS1 "Cơ sở chính", trưởng chi nhánh là Giám đốc.
- 6 đơn vị: Ban Giám đốc → Khối Lâm sàng (Khoa Nội, Khoa Ngoại) và Khối Hành chính (Phòng Tổ chức – Hành chính). Đơn vị nào cũng có trưởng.
- 10 chức danh.
- 14 nhân viên đang làm việc, ai cũng có phân công chính.

**Tài khoản** (đăng nhập dev bằng tên đăng nhập)

| Nhóm | Tài khoản | Vai trò |
| --- | --- | --- |
| Ban Giám đốc | `giamdoc`, `pgdcm` (khối Lâm sàng), `pgdhc` (khối Hành chính) | EMP + LEAD (Ban lãnh đạo) + APP (Người phê duyệt) toàn công ty |
| Trưởng/phó khoa, phòng | `tknoi`, `pknoi` (Phó khoa Nội), `tkngoai`, `tptc` | EMP + MAN (Quản lý đơn vị) + APP trong đơn vị mình; `tptc` thêm HR (Nhân sự) |
| Nhân sự | `cvtc` | EMP + HR |
| Nhân viên | `bsnoi`, `ddnoi`, `bsngoai`, `an58450` | EMP (Nhân viên): dữ liệu của chính mình |
| Toàn quyền | `toanquyen` | TOAN_QUYEN; nhân viên TQ0001 thuộc Khoa Nội |
| Kiểm thử E2E | `xl8889` (CRM/CASE/EML), `rm95984` (PRJ/RSK/CASE), `nhap24467` (nhập nhân viên) | Hai tài khoản đầu gắn nhân viên Phòng Tổ chức |
| Quản trị | `admin` | ADMIN + Công cụ quản trị mức 3 (QUAN_TRI_VUOT_QUYEN) |

- Vai trò: **20 vai trò chuẩn theo ma trận sổ 06** (tạo bằng `Role_Template/Create_Standard_Roles`; ADMIN do bootstrap tạo). Ma trận vẫn ghi "cần chủ
  nghiệp vụ xác nhận" – sửa quyền từng vai trò trên màn Vai trò. Bổ sung ngoài ma trận (chốt 2026-12-13): Nhân viên được tải tệp văn bản của chính mình
  (`DOC.Document.Update`); Ban lãnh đạo và Văn thư được ký, phát hành văn bản (`DOC.Document.Sign`, `DOC.Document.Publish`). Ngoài ra còn TOAN_QUYEN, QUAN_TRI_VUOT_QUYEN và 3 vai trò kiểm thử E2E (XL8889, RM95984, NHAP24467).
- Tài khoản `seed` (dùng để nạp) bị khóa sau khi nạp xong.

**Danh mục và hồ sơ mẫu**
- Loại văn bản: QD, CV, QT, TB.
- Chức danh lãnh đạo: **Trưởng** = GD, TK-NOI, TK-NGOAI, TP-TC; **Phó** = PGD, PK-NOI.
- Quy trình duyệt **2 cấp** cho các loại hồ sơ: Trưởng khoa/phòng → Trưởng đơn vị cấp trên. Văn bản: Quyết định (QD) có bước cấp trên **bắt buộc cả khi lãnh đạo trình**. Sửa từng loại trên màn Quy trình duyệt.
- Khách hàng KH001 (đã duyệt), dự án DA001 (nháp), rủi ro RR001 (nháp).

**Ví dụ một vòng duyệt:** `bsnoi` trình văn bản → `tknoi` duyệt cấp 1 (nếu `tknoi` có đơn nghỉ đã duyệt hôm đó thì `pknoi` nhận) → `pgdcm` duyệt cấp 2. `tknoi` tự trình Công văn → duyệt luôn; tự trình Quyết định → lên thẳng `pgdcm`.

Cấu hình hệ thống (SMTP, ký số…) trở về mặc định sau khi xóa trắng; nhập lại trên màn Cấu hình hệ thống nếu cần.
