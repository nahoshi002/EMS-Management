# 0001 · Ứng dụng mô-đun: một API, một Worker, một CSDL

- **Trạng thái:** Đề xuất
- **Ngày:** 2026-11-06
- **Liên quan:** tài liệu 07 mục “Cơ sở mô hình”, “Ranh giới giao dịch”; SQ00, AC00

## Bối cảnh

EMS có 19 phân hệ, 105 thực thể và 163 FK nghiệp vụ, trong đó nhiều FK đi xuyên phân hệ và có vòng phụ thuộc
(ORG ↔ HR, IAM ↔ HR, FIN ↔ PUR, CRM ↔ EML). Đội phát triển 1–2 người, chạy trên một máy chủ Docker nội bộ.
Tài liệu 07 ghi rõ tên Service trên sơ đồ là thành phần logic, có thể đặt trong một ứng dụng triển khai theo mô-đun.

## Các phương án

1. Microservice theo phân hệ – tách biệt mạnh, nhưng phải xử lý giao dịch phân tán cho các FK xuyên phân hệ và vận hành nhiều dịch vụ; quá sức đội 1–2 người.
2. Ứng dụng mô-đun: một API, một Worker, một CSDL nhiều schema – giao dịch liên phân hệ vẫn là transaction SQL; ranh giới giữ bằng thư mục và kiểm thử kiến trúc.

## Quyết định

Chọn phương án 2. Thư mục mã theo tên schema; phân hệ gọi nhau qua interface công khai của Application hoặc qua Outbox.
Kiểm thử kiến trúc (NetArchTest) chặn truy cập phần nội bộ của phân hệ khác.

## Hệ quả

- Triển khai đơn giản: 2 container ứng dụng.
- Có thể tách một phân hệ thành dịch vụ riêng sau này nếu ranh giới được giữ sạch.
- Email, ngân hàng, hệ thống ngoài vẫn phải qua Outbox và có mã đối soát, vì không nằm trong transaction SQL.
