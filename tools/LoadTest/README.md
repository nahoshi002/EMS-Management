# Kiểm thử tải – NFR-PERF-001 / UAT-155

Công cụ .NET (không gói ngoài) sinh **bộ dữ liệu chuẩn** qua API và chạy **người dùng ảo**, đo P50/P95/P99 theo từng API.
Quyết định (chủ nghiệp vụ, 2026-11-15): dữ liệu "cỡ bệnh viện vừa"; chạy trên máy dev trước để có số liệu nền, **kết quả nghiệm thu UAT-155
chỉ lấy trên máy chủ UAT**; kịch bản hỗn hợp ≈70 % đọc / 30 % ghi, loại trừ xuất tệp và gửi email.

> Chỉ chạy trên **CSDL kiểm thử riêng** (vd `EMS_LoadTest`). Công cụ tạo tài khoản `lt_*`, vai trò `LT_*`, dữ liệu mã `LT…` và tự duyệt quy trình
> bằng tài khoản `lt_duyet`. Không chạy trên môi trường có dữ liệu thật.

## Ngưỡng (sổ 06, NFR-PERF-001)

| Chỉ tiêu | Ngưỡng |
| --- | --- |
| P95 API đọc | ≤ 2 giây |
| P95 API ghi | ≤ 3 giây |
| Tải | 50 người dùng đồng thời, đo 30 phút |
| Lỗi (5xx, quá thời gian, 4xx ngoài 409) | ≤ 1 % (đề xuất của công cụ) |

## Bộ dữ liệu chuẩn (`--scale medium`)

20 khoa/phòng; 1.000 nhân viên; 12 tháng phân ca + lượt chấm công (≈ 500.000 lượt) và kỳ công đã tính; lịch ca 2 tháng tới (12 tháng cho người dùng ảo);
500 thiết bị (50 đủ điều kiện sử dụng: yêu cầu hiệu chuẩn + giấy đã xác minh, duyệt); 5.000 văn bản có tệp (100 đã phát hành, yêu cầu nhân viên đọc);
2.000 khách hàng (10 % đã duyệt), 2.000 hồ sơ khiếu nại; 1.000 đơn nghỉ chờ trưởng khoa duyệt. Tài khoản: 40 nhân viên `lt_nv001…`, 10 trưởng khoa `lt_tk01…`.
`--scale small` (≈ 1/10) để chạy thử công cụ.

## Kịch bản người dùng ảo

80 % người dùng là nhân viên, 20 % trưởng khoa; mỗi người đăng nhập rồi lặp: chọn thao tác theo trọng số, nghỉ 1–3 giây.

- Đọc: trang chủ (Me/Dashboard), thông báo, lượt chấm và lịch ca của tôi, bảng công, đơn nghỉ, văn bản cần đọc, tìm sổ văn bản, tìm thiết bị;
  trưởng khoa thêm: tìm nhân viên, hộp việc duyệt, bảng công đơn vị, khách hàng, khiếu nại, chấm công điện thoại chờ duyệt.
- Ghi: chấm công GPS, tạo + trình đơn nghỉ, đặt lịch thiết bị + hủy (kiểm tra điều kiện), xác nhận đã đọc, đánh dấu thông báo đã đọc; trưởng khoa duyệt việc.

## Chạy

API và **Worker** phải chạy (Worker áp kết quả duyệt) trên CSDL kiểm thử; tài khoản quản trị bootstrap (`admin`).

```sh
dotnet run --project tools/LoadTest -- seed --api http://<máy chủ> --scale medium --state loadtest-state.json
dotnet run --project tools/LoadTest -- run  --api http://<máy chủ> --state loadtest-state.json --users 50 --minutes 30 --ramp 2 \
    --out loadtest-results/uat-<ngày> --env "UAT – <cấu hình máy chủ>"
```

Tùy chọn khác: `--company NAH`, `--admin admin`, `--parallel 8` (luồng khi sinh dữ liệu), `--think-min/--think-max` (ms).
Kết quả: `report.md` (bảng ngưỡng, P50/P95/P99 theo API, lỗi theo mã HTTP) và `samples.csv` (mọi mẫu đo). Mã thoát 0 = đạt, 1 = chưa đạt.
Mẫu đo trong giai đoạn khởi động (`--ramp`) không tính vào kết quả.
