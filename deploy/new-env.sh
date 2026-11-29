#!/usr/bin/env bash
# Tạo deploy/.env cho máy thử (Linux/macOS) – giống deploy/new-env.ps1: mật khẩu/khóa ngẫu nhiên, không commit, không dùng cho UAT/production.
#   bash deploy/new-env.sh                    # thử trên chính máy này (localhost)
#   bash deploy/new-env.sh 192.168.1.20       # cho máy khác trong LAN cùng thử
#   FORCE=1 bash deploy/new-env.sh            # tạo lại (mật khẩu SQL mới không áp cho CSDL đã tạo – xóa dữ liệu thử: docker compose … down -v)
set -euo pipefail
host="${1:-localhost}"
path="$(cd "$(dirname "$0")" && pwd)/.env"
if [ -f "$path" ] && [ "${FORCE:-0}" != "1" ]; then echo "Đã có $path. Chạy lại với FORCE=1 để tạo lại." >&2; exit 1; fi

# Mật khẩu: chữ + số ngẫu nhiên, thêm đủ nhóm ký tự theo chính sách SQL Server và KT-01. Không dùng ; = ' " $ # (chuỗi kết nối, compose).
password() { printf '%sAa7!' "$(LC_ALL=C tr -dc 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789' < /dev/urandom | head -c "$1")"; }
b64() { head -c "$1" /dev/urandom | base64 | tr -d '\n'; }

umask 077
cat > "$path" <<EOF
# Tạo bởi deploy/new-env.sh lúc $(date '+%Y-%m-%d %H:%M') – CHỈ cho máy thử, không commit, không dùng cho UAT/production.
# Giải thích từng biến: deploy/.env.example. Chạy hệ thống:
#   docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d --build

MSSQL_SA_PASSWORD=$(password 20)
EMS_JWT_SIGNING_KEY=$(b64 48)
EMS_IMAGE_TAG=local

EMS_TEST_HOST=$host
# Đăng nhập "Đăng nhập bằng tài khoản EMS": admin + mật khẩu này (buộc đổi ở lần đầu). Đăng nhập nhanh Dev-Token vẫn dùng được.
EMS_ADMIN_INITIAL_PASSWORD=$(password 12)
EMS_SETTINGS_MASTER_KEY=$(b64 32)

EMS_API_PORT=5080
EMS_WEB_HTTP_PORT=8080
EMS_WEB_HTTPS_PORT=8443
EOF
echo "Đã tạo $path (EMS_TEST_HOST=$host). Mật khẩu admin ban đầu nằm ở dòng EMS_ADMIN_INITIAL_PASSWORD."

# Tham số nghiệp vụ/tích hợp đầy đủ (tùy chọn): bản sao mẫu production – compose máy thử tự ghi đè phần không hợp máy thử. Không ghi đè bản đã có.
dir="$(dirname "$path")"
if [ ! -f "$dir/ems.env" ]; then
  cp "$dir/prod/ems.env.example" "$dir/ems.env"
  echo "Đã tạo $dir/ems.env từ mẫu deploy/prod/ems.env.example (điền dần các tham số khi có dữ liệu)."
fi
