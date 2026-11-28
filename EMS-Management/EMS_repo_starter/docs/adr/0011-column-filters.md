# ADR-0011 · Lọc theo cột và tìm nâng cao cho danh sách

- **Trạng thái:** Đã chốt (chủ dự án, 2026-11-28)
- **Phạm vi:** mọi API danh sách có phân trang và các màn danh sách dùng `useListState`

## Bối cảnh

Trước đây mỗi danh sách chỉ có một ô tìm chung (mã/tên) và vài bộ lọc riêng. Chủ dự án yêu cầu tìm theo **từng cột** của danh sách, linh hoạt hơn, và chọn làm **cả hai**:
- ô lọc trên tiêu đề cột;
- khung **Tìm nâng cao**, có lưu bộ lọc hay dùng.

## Quyết định

**Máy chủ**
- Tham số lặp `Filter` theo cú pháp: `field~text` (chứa), `field=a|b` (một trong), `field>=x`, `field<=y`.
  - Ngày viết `yyyy-MM-dd`, tính theo giờ Việt Nam. "Đến ngày D" của cột thời điểm nghĩa là trước 00:00 ngày D+1 (quy ước D16).
  - Tối đa 20 điều kiện, kết hợp bằng VÀ.
- **Cột lọc được = khóa của `SortMap`** sẵn có của từng danh sách, tức là whitelist. Vì vậy không mở thêm trường nào ngoài những gì danh sách đã cho sắp xếp.
  - Bộ lọc chạy **sau** lọc quyền/phạm vi của handler.
  - Kiểu suy từ biểu thức khóa: chuỗi lọc "chứa"; enum chọn nhiều; ngày/số lọc theo khoảng; bool chọn.
- Trường lạ trả 400 `INVALID_FILTER_FIELD`; giá trị sai kiểu trả 400 `INVALID_FILTER_VALUE`.
- `PagedResult.Fields` trả danh sách cột lọc được (tên, kiểu, giá trị enum) để giao diện tự dựng ô lọc.
- Danh sách tự dựng truy vấn (sổ văn bản, hành động khắc phục) khai báo `SortMaps.For(...)` riêng.

**Web**
- `useListState` giữ điều kiện lọc.
- `list.columns(cols, data)` gắn phễu lọc vào cột có `dataIndex` trùng tên trường.
- `ListToolbar` / `AdvancedSearch` có khung điều kiện (cột, điều kiện, giá trị) và **bộ lọc đã lưu**. Bộ lọc lưu trong localStorage theo màn, chỉ người đó trên trình duyệt đó thấy.
- Gắn vào 36 màn danh sách chính bằng codemod.

## Hệ quả

- Cột tính toán không có trong `SortMap` (tên người, tên đơn vị ghép từ phân hệ khác…) chưa lọc được. Muốn lọc thì thêm khóa vào `SortMap` của danh sách đó.
- **Xuất Excel áp cùng điều kiện lọc theo cột** (bổ sung 2026-11-28). `GET /Export` nhận `Filter` lặp được. Bộ xuất đi qua truy vấn danh sách (`AddListExport`) chuyển điều kiện vào `PageRequest`; 7 bộ xuất tự viết (Thiết bị, Giấy kiểm định, Văn bản, Nhân viên, Đơn vị, Chức danh, Chấm công) áp `ApplyFilters` với SortMap của danh sách. Cột lạ → 400 `INVALID_FILTER_FIELD` như danh sách. Bộ xuất chưa hỗ trợ (danh sách trả mảng) từ chối `EXPORT_FILTER_INVALID` thay vì lặng lẽ bỏ qua.
- Bảng nhỏ không phân trang trong drawer chưa có lọc cột; để đợt sau.
- E2E `search.e2e` quét mọi API có `Filter`: lọc không khớp phải về 0, cột lạ phải trả 400.
