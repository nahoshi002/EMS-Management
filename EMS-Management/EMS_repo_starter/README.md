# EMS NAH Management

Hệ thống quản trị nội bộ gồm 19 phân hệ: tổ chức, tài khoản và quyền, nhân sự, chấm công, lương, tài chính,
thiết bị và kiểm định, kho, mua sắm, tài liệu, chứng chỉ, đào tạo, dự án, rủi ro, khách hàng, khiếu nại, email và nền tảng.

> Trạng thái: bộ khung tài liệu cho GĐ 0. Mã nguồn chưa được tạo. Xem [docs/plan/roadmap.md](docs/plan/roadmap.md).

## Bắt đầu

1. Cài .NET 10 SDK, Node.js LTS, Docker, và Visual Studio hoặc VS Code (mở thư mục này, chấp nhận các extension được gợi ý).
2. Thêm tài liệu 01–06 vào `docs/source/`, chạy `python tools/convert_sources.py docs/source`.
3. `cp deploy/.env.example deploy/.env`, đổi mật khẩu, rồi `docker compose -f deploy/docker-compose.dev.yml up -d`.
4. Đọc [AGENTS.md](AGENTS.md) – quy tắc chung cho người và AI coding agent.

## Dùng với công cụ AI

| Công cụ | Tệp hướng dẫn được đọc |
| --- | --- |
| GitHub Copilot trong Visual Studio | `.github/copilot-instructions.md` |
| GitHub Copilot trong VS Code | `.github/copilot-instructions.md`, `AGENTS.md`, `.github/instructions/*.instructions.md`, `.github/prompts/*.prompt.md` |
| Claude Code (CLI, extension VS Code) | `CLAUDE.md` (nạp `AGENTS.md`) |
| Agent khác hỗ trợ chuẩn AGENTS.md | `AGENTS.md` |

Mức hỗ trợ từng loại tệp phụ thuộc phiên bản Visual Studio, VS Code và extension; kiểm tra trong phần cài đặt Copilot/Chat của công cụ.

Ba lệnh mẫu cho Copilot Chat nằm trong `.github/prompts/`: cài một use case, thêm thực thể từ mô hình, rà soát theo quy tắc.

## Cấu trúc

```text
AGENTS.md, CLAUDE.md        hướng dẫn cho AI agent
.github/                    hướng dẫn và lệnh mẫu cho Copilot
.vscode/                    extension và cài đặt gợi ý
docs/                       kế hoạch, kiến trúc, ADR, quyết định, phân hệ, sơ đồ, mô hình, tài liệu gốc
tools/                      ModelGen (đặc tả), chuyển đổi tài liệu, sinh docs/modules
deploy/                     docker compose cho Dev
src/, web/, mobile/, tests/ sẽ tạo ở GĐ 0
```
