# Đánh giá điều kiện sử dụng thiết bị (EQC)

Căn cứ: CL08, ERD18, SQ05, SQ06, AC04, AC13; FR-EQC-001 đến 012; BR-EQC-01 đến 07.
Quyết định còn mở: **D07** (bộ yêu cầu áp dụng), **D16** (quy ước ngày giờ hết hạn). Phần đánh dấu *(đề xuất)* chờ chốt.

## Hợp đồng của dịch vụ

```csharp
EligibilityResult Evaluate(Guid equipmentId, DateTimeOffset useFrom, DateTimeOffset useTo, Guid? bookingId);

enum EligibilityOutcome { Eligible, Not_Eligible, Undetermined }

record EligibilityResult(
    EligibilityOutcome Outcome,
    IReadOnlyList<EligibilityReason> Reasons,   // mã lý do + yêu cầu/giấy liên quan
    string EvidenceSnapshot);                    // JSON: yêu cầu, giấy, khoảng đã dùng để kết luận
```

Mỗi lần đánh giá ghi một dòng `Equipment_Eligibility_Log` (Evaluated_At, Use_From, Use_To, Result, Reasons, Evidence_Snapshot, Booking).
Bảng này chỉ thêm.

## Quy tắc (theo tài liệu 07)

1. Khoảng sử dụng là [Use_From, Use_To): bao gồm đầu, loại trừ cuối.
2. Trạng thái kỹ thuật (`Equipment_Technical_Status`) và vòng đời (`Equipment_Lifecycle_Status`) phải cho phép; nếu không → `Not_Eligible`.
3. Xác định bộ yêu cầu áp dụng (`Equipment_Requirement` theo loại thiết bị hoặc cá thể, còn hiệu lực trong khoảng dùng).
   - Không xác định được hoặc thiếu cấu hình → `Undetermined`. Không được coi là miễn giấy.
   - Bộ rỗng chỉ hợp lệ khi cấu hình xác nhận rõ thiết bị không bắt buộc giấy (AC13).
   - *(Đề xuất D07)* Yêu cầu theo cá thể ghi đè yêu cầu theo loại cùng `Kind`; ngoại lệ phải có phê duyệt và thời hạn.
4. Với mỗi yêu cầu `Is_Required = 1`, chọn các giấy hợp lệ:
   - đúng thiết bị (`Equipment_ID`) và đúng loại (`Kind`);
   - `Verification_Status` đã xác minh và `Acceptance_Result` chấp nhận;
   - chưa bị thu hồi (`Lifecycle_Status`), đọc trạng thái mới nhất tại thời điểm đánh giá;
   - phạm vi giấy (`Equipment_Certificate_Scope`) đáp ứng phạm vi yêu cầu (xem “Khoảng trống dữ liệu”).
5. Hợp các khoảng [Valid_From_At, Valid_Until_At) của giấy hợp lệ phải **phủ trọn** [Use_From, Use_To).
   - Giấy kỳ sau không lấp khoảng trống giữa hai kỳ.
   - Giấy hiệu lực tương lai chỉ được tính từ `Valid_From_At`.
   - `No_Expiry = 1` chỉ hợp lệ khi `Expiry_Required = 0` cho yêu cầu đó.
   - “Đang gia hạn / đang thực hiện lại” không kéo dài giấy cũ.
6. Kết luận (thứ tự theo mã `EligibilityEvaluator`, AC13 dừng ở bước cấu hình): có đoạn thời gian thiếu cấu hình yêu cầu → `Undetermined`
   (kể cả khi đồng thời có lý do không đạt khác); nếu không, có lý do không đạt (vòng đời, tình trạng kỹ thuật, giấy không phủ trọn…) → `Not_Eligible`;
   không có lý do nào → `Eligible`. Cả hai kết quả đầu đều chặn giao dịch. Ghi đủ mọi lý do, không dừng ở lý do đầu tiên.
7. Chỉ `Eligible` cho phép giao dịch. Kiểm tra khi đặt lịch và **lặp lại khi bắt đầu dùng** (SQ06); giấy hết hạn hoặc bị thu hồi sau khi đặt lịch vẫn chặn lúc bắt đầu.
8. Tác vụ nhắc hạn chỉ hỗ trợ chuẩn bị, không phải nguồn quyết định. EMS chặn giao dịch, không tự khóa máy vật lý.

## Quy đổi ngày trên giấy *(đề xuất D16)*

- Giấy chỉ ghi ngày: `Valid_From_At` = 00:00 ngày `Valid_From` theo `Asia/Ho_Chi_Minh`; `Valid_Until_At` = 00:00 của ngày **sau** `Valid_To` (hết ngày `Valid_To`), lưu UTC.
- `Time_Basis` ghi cách đã quy đổi để truy vết.
- Việt Nam không đổi giờ theo mùa, nhưng vẫn dùng `TimeZoneInfo` (`Asia/Ho_Chi_Minh`) thay vì cộng 7 giờ cứng.

## Khoảng trống dữ liệu cần thiết kế

- `Equipment_Requirement_Scope` là văn bản tự do (nvarchar 500); `Equipment_Certificate_Scope` có `Parameter`, `Range`, `Unit` dạng văn bản. Máy không so được phạm vi một cách tin cậy.
  Hai hướng cho D07: (a) cấu trúc hóa phạm vi (thông số, min, max, đơn vị); (b) người xác minh ghi kết luận phạm vi (`Equipment_Certificate_Scope_Assessment`) theo từng yêu cầu, dịch vụ chỉ kiểm tra có kết luận đạt. Không so được → `Undetermined`.
- Danh sách giá trị của các trường trạng thái lấy từ sổ 06.

## Ca kiểm thử tối thiểu

| # | Tình huống | Kết quả |
| --- | --- | --- |
| 1 | Một giấy hợp lệ phủ trọn khoảng dùng | Eligible |
| 2 | Khoảng dùng kết thúc đúng thời điểm `Valid_Until_At` | Eligible (cuối loại trừ) |
| 3 | Khoảng dùng vượt `Valid_Until_At` 1 phút | Not_Eligible |
| 4 | Hai giấy liên tiếp nối khít nhau phủ khoảng dùng | Eligible |
| 5 | Hai giấy có khoảng trống một ngày ở giữa | Not_Eligible |
| 6 | Giấy mới hiệu lực từ ngày mai, khoảng dùng hôm nay | Not_Eligible |
| 7 | Giấy chưa xác minh hoặc không được chấp nhận | Not_Eligible |
| 8 | Giấy bị thu hồi sau khi đặt lịch, kiểm tra lúc bắt đầu | Not_Eligible |
| 9 | Không có cấu hình yêu cầu cho thiết bị | Undetermined |
| 10 | Bộ yêu cầu rỗng có xác nhận không bắt buộc giấy | Eligible |
| 11 | Thiết bị đang hỏng (trạng thái kỹ thuật không cho phép) | Not_Eligible |
| 12 | Giấy `No_Expiry` cho yêu cầu bắt buộc có hạn | Not_Eligible |
| 13 | Đang gia hạn, giấy cũ đã hết hạn | Not_Eligible |
| 14 | Giấy chỉ ghi ngày, khoảng dùng 23:30–23:59 ngày `Valid_To` giờ Việt Nam | Eligible |

Thêm property-based test: với mọi tập khoảng ngẫu nhiên, kết luận “phủ trọn” trùng với kiểm tra từng phút trên khoảng nhỏ.
