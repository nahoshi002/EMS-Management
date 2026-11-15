# Kết quả kiểm thử tải NFR-PERF-001

- Môi trường: Máy dev LAP-NAH (12 CPU, 16 GB RAM), LocalDB EMS_LoadTest, API + Worker Development (dotnet run, Debug)
- Thời điểm: 15/11/2026 08:53 (giờ máy chạy); dữ liệu chuẩn: medium, sinh lúc 15/11/2026 08:21
- Tải: 50 người dùng đồng thời, khởi động dần 2 phút, đo 30 phút, nghỉ giữa thao tác 1000–3000 ms
- Số yêu cầu (sau khởi động): 49.453 – đọc 35.805 (72 %), ghi 13.648 (28 %); thông lượng 27,5 yêu cầu/giây

| Chỉ tiêu | Ngưỡng | Đo được | Kết quả |
| --- | --- | --- | --- |
| P95 API đọc | ≤ 2000 ms | 72 ms | Đạt |
| P95 API ghi | ≤ 3000 ms | 18 ms | Đạt |
| Tỷ lệ lỗi (5xx, quá thời gian, 4xx ngoài 409) | ≤ 1% | 0,00% | Đạt |

**Kết luận: ĐẠT** (loại trừ xuất tệp và gửi email theo NFR-PERF-001).

## Theo API (ms)

| Loại | API | Số lần | Lỗi | P50 | P95 | P99 | Lớn nhất |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Đọc | `GET /Me/Dashboard` | 6.584 | 0 | 19 | 79 | 96 | 153 |
| Đọc | `GET /Notification` | 5.225 | 0 | 5 | 14 | 15 | 29 |
| Đọc | `GET /Equipment` | 3.229 | 0 | 7 | 21 | 25 | 31 |
| Đọc | `GET /Document_Registry` | 3.186 | 0 | 60 | 83 | 98 | 141 |
| Đọc | `GET /Mobile_Punch/Mine` | 3.063 | 0 | 7 | 20 | 25 | 54 |
| Đọc | `GET /Attendance (của tôi)` | 2.522 | 0 | 7 | 19 | 24 | 35 |
| Đọc | `GET /Shift_Assignment` | 2.504 | 0 | 6 | 19 | 21 | 29 |
| Đọc | `GET /Workflow_Task` | 2.020 | 0 | 17 | 35 | 45 | 100 |
| Đọc | `GET /Document_Read_Requirement/Mine` | 1.971 | 0 | 7 | 20 | 30 | 45 |
| Đọc | `GET /Leave_Request` | 1.560 | 0 | 5 | 15 | 17 | 31 |
| Đọc | `GET /Notification (chưa đọc)` | 1.334 | 0 | 5 | 14 | 18 | 24 |
| Đọc | `GET /Employee` | 847 | 0 | 8 | 22 | 27 | 42 |
| Đọc | `GET /Attendance (đơn vị)` | 607 | 0 | 97 | 119 | 134 | 179 |
| Đọc | `GET /Case` | 438 | 0 | 10 | 28 | 33 | 36 |
| Đọc | `GET /Customer` | 435 | 0 | 9 | 24 | 32 | 37 |
| Đọc | `GET /Mobile_Punch (chờ duyệt)` | 280 | 0 | 5 | 14 | 18 | 21 |
| Ghi | `POST /Mobile_Punch` | 4.081 | 0 | 7 | 20 | 32 | 73 |
| Ghi | `POST /Equipment_Booking` | 1.599 | 0 | 7 | 21 | 27 | 46 |
| Ghi | `POST /Equipment_Booking/{id}/Cancel` | 1.599 | 0 | 4 | 9 | 14 | 38 |
| Ghi | `POST /Leave_Request` | 1.527 | 0 | 6 | 19 | 26 | 42 |
| Ghi | `POST /Document_Version/{id}/Read` | 1.492 | 0 | 5 | 15 | 19 | 43 |
| Ghi | `POST /Leave_Request/{id}/Submit` | 1.421 | 0 | 10 | 19 | 31 | 60 |
| Ghi | `POST /Notification/{id}/Read` | 1.057 | 0 | 3 | 8 | 14 | 29 |
| Ghi | `POST /Workflow_Task/{id}/Decide` | 872 | 1 | 8 | 11 | 17 | 56 |

## Lỗi theo API và mã HTTP

- `POST /Workflow_Task/{id}/Decide` → HTTP 412: 1 lần

## Ghi chú

- Đây là **số liệu nền trên máy dev** (bản Debug, LocalDB). Theo quyết định 2026-11-15, nghiệm thu UAT-155 chỉ dùng kết quả chạy lại trên máy chủ UAT
  bằng `tools/LoadTest` (xem tools/LoadTest/README.md).
- HTTP 412 duy nhất: hai trưởng khoa cùng duyệt một việc cùng lúc → khóa lạc quan chặn người sau (đúng NFR-DATA-001, BR-DATA-02).
- 106 lần tạo đơn nghỉ nhận 409 (không tính lỗi): công cụ chọn trùng ngày nghỉ với đơn trước của cùng người – quy tắc không chồng ngày nghỉ hoạt động đúng;
  công cụ đã sửa để mỗi đơn một ngày khác.
- Cùng đợt này phát hiện và đã sửa lỗi số tự sinh trùng khi lập đồng thời (mã văn bản, số hồ sơ khiếu nại) – commit c384bd3.
- Bộ dữ liệu medium sinh qua API trong 8 phút 23 giây (≈ 500.000 lượt chấm công, 12 kỳ công đã tính, 5.000 văn bản…).
