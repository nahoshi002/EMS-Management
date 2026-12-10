# ADR-0017 · Trợ lý AI dùng Claude API

- **Trạng thái:** Đã chốt (chủ dự án, 2026-12-10)
- **Phạm vi:** SYS (Platform: use case, công cụ, cấu hình), Api (đóng gói tài liệu hướng dẫn), web, app
- **Liên quan:** quy tắc 7, 8, 12 của AGENTS.md; AC12; ADR-0013 (đa ngôn ngữ)

## Bối cảnh

Chủ dự án muốn một khung chat AI giúp nhân viên làm việc nhanh hơn. Có hai cách:

- tác tử AI có môi trường riêng, tự chạy nhiều bước (ví dụ Claude Managed Agents);
- gọi **Messages API**, cho mô hình dùng một bộ công cụ nhỏ do EMS tự viết, EMS tự chạy vòng gọi công cụ.

Nhu cầu là hỏi đáp và tra cứu, không cần môi trường chạy mã hay tệp. Dữ liệu nằm trong EMS, và quyền phải kiểm theo người hỏi.

## Quyết định

| Chủ đề | Đã chốt |
| --- | --- |
| Cách tích hợp | **Messages API** + vòng tool use do EMS chạy (SDK C# `Anthropic`); **không** dùng tác tử được lưu trữ |
| Phạm vi | Hướng dẫn sử dụng (`docs/guides`) + dữ liệu của chính người hỏi; **chỉ đọc** |
| Người dùng | Mọi tài khoản **nhân viên** đang hoạt động; tài khoản dịch vụ, đối tác bị từ chối |
| Mô hình | `claude-opus-5-5` (đổi được: Sonnet 5.5, Haiku 5.5), adaptive thinking, effort medium, fallback phía máy chủ |
| Hạn mức | 50 câu/người/ngày theo giờ Việt Nam (đổi được 1–1000) |
| Bật/tắt | Cấu hình hệ thống → Trợ lý AI; mặc định **Tắt**; thiếu khóa API cũng coi như tắt |

**Công cụ (danh sách trắng, chỉ đọc):**

| Tên | Dữ liệu |
| --- | --- |
| `search_user_guide` | Tìm trong 24 chương hướng dẫn (đóng gói cùng API), không phân biệt dấu |
| `get_my_overview` | Các ô trang chủ người hỏi được xem; **bỏ** mọi ô lương (`PAY`, `PAY.*`) |
| `list_my_pending_approvals` | Gửi lại truy vấn "việc chờ tôi duyệt" sẵn có → pipeline quyền chạy với người hỏi |

Không có công cụ ghi (tạo, sửa, duyệt, gửi). Một câu lệnh chèn trong dữ liệu (prompt injection) vì vậy không làm thay đổi được gì.

**Bảo mật và dữ liệu**

- Không gửi lương, CCCD, số tài khoản, dữ liệu sinh trắc: không có công cụ nào đọc các dữ liệu này.
- Câu hỏi và kết quả công cụ được gửi tới Anthropic (máy chủ ở nước ngoài). Khung chat ghi rõ điều này và nhắc không nhập mật khẩu, CCCD, thông tin bệnh nhân.
- Khóa API là **khóa bí mật** (mã hóa, cần `SYS.Setting.ManageIntegration`) hoặc biến môi trường `Assistant__ApiKey`; không đưa vào repo.
- Mỗi lượt ghi `Audit_Log` (`Assistant.Ask` / `Assistant.Failed`): người hỏi, mô hình, công cụ đã dùng, số token, số vòng. **Không lưu nội dung** câu hỏi và câu trả lời. Nội dung trò chuyện chỉ nằm trên trình duyệt (sessionStorage của tab) hoặc bộ nhớ màn hình của app.
- Hạn mức đếm từ `Audit_Log` (lượt `Assistant.Ask` từ 0 giờ giờ Việt Nam); lượt lỗi không tính.
- Gọi Claude không nằm trong transaction CSDL (quy tắc 8): gọi xong mới ghi nhật ký.

**Lỗi**

| Trường hợp | Trả về |
| --- | --- |
| Tắt / thiếu khóa | 409 `ASSISTANT_DISABLED` |
| Không phải nhân viên | 403 `ASSISTANT_EMPLOYEES_ONLY` |
| Hết hạn mức | 429 `ASSISTANT_DAILY_LIMIT` |
| Claude lỗi, hết giờ, mất kết nối | 503 `ASSISTANT_UNAVAILABLE` + nhật ký `Assistant.Failed` |
| Mô hình từ chối | 200, câu trả lời lịch sự cố định |

## Hệ quả

- Không có bảng mới, không có migration.
- Thêm gói NuGet `Anthropic` 13.19.0 (SDK chính thức của Anthropic, MIT).
- Tài liệu hướng dẫn được copy vào bản build và image Docker (`docs/guides/*.md`); sửa hướng dẫn là trợ lý trả lời theo.
- Trả lời **không phát trực tiếp** (non-streaming): người dùng chờ toàn bộ câu trả lời, thường 5–30 giây.
- Chi phí tính theo token tại tài khoản Anthropic của bệnh viện; theo dõi bằng số token trong nhật ký và trang Usage của console.anthropic.com.

## Có thể làm sau

- Phát trực tiếp câu trả lời (streaming).
- Thêm công cụ đọc khác (văn bản cần đọc, ca trực, đơn nghỉ) khi có nhu cầu.
- Soạn nháp, tóm tắt văn bản (phạm vi giai đoạn 3, cần chốt riêng).
