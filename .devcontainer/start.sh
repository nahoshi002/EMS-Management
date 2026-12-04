#!/usr/bin/env bash
# Chạy toàn bộ EMS trong GitHub Codespaces (hướng dẫn: .devcontainer/README.md).
#   bash .devcontainer/start.sh create   # lần tạo codespace (devcontainer.json gọi): dựng image, chạy, nạp dữ liệu mẫu
#   bash .devcontainer/start.sh build    # sau git pull: dựng lại image với mã mới
#   bash .devcontainer/start.sh          # mỗi lần mở lại codespace (devcontainer.json gọi): khởi động container
set -euo pipefail
cd "$(dirname "$0")/.."
mode="${1:-start}"

export EMS_PUBLIC_URL="https://${CODESPACE_NAME:?Chỉ dùng trong GitHub Codespaces}-8443.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-app.github.dev}"
compose=(docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml
         -f .devcontainer/docker-compose.codespaces.yml --env-file deploy/.env)

# deploy/.env: mật khẩu SQL, khóa ký, mật khẩu admin ngẫu nhiên – riêng cho codespace này, không commit (.gitignore).
[ -f deploy/.env ] || bash deploy/new-env.sh localhost

echo "Chờ Docker trong codespace sẵn sàng…"
for _ in $(seq 1 90); do docker info >/dev/null 2>&1 && break; sleep 2; done

case "$mode" in
  create | build)
    echo "Dựng image và chạy hệ thống (lần đầu 10–20 phút)…"
    "${compose[@]}" up -d --build ;;
  *)
    "${compose[@]}" up -d ;;
esac

# Dữ liệu mẫu (tools/dev-seed): chỉ nạp một lần trên CSDL mới. Tệp đánh dấu khớp mẫu .env.* trong .gitignore.
marker=deploy/.env.seeded
if [ "$mode" = "create" ] && [ ! -f "$marker" ]; then
  echo "Chờ API sẵn sàng để nạp dữ liệu mẫu…"
  for _ in $(seq 1 60); do curl -fsS http://localhost:5080/health/ready >/dev/null 2>&1 && break; sleep 5; done
  sleep 10   # Worker cần chạy để áp kết quả duyệt đơn vị/nhân viên
  if pwsh -NoProfile -File tools/dev-seed/seed-dev.ps1; then
    date > "$marker"
  else
    echo "Nạp dữ liệu mẫu chưa xong – hệ thống vẫn dùng được với tài khoản admin. Chạy lại: pwsh -File tools/dev-seed/seed-dev.ps1" >&2
  fi
fi

echo
echo "EMS đã chạy."
echo "  Web:  $EMS_PUBLIC_URL  (Đăng nhập nhanh Dev-Token: mã công ty NAH, tên đăng nhập admin)"
echo "  API:  https://${CODESPACE_NAME}-5080.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-app.github.dev}/scalar"
echo "  Mở nhanh: tab PORTS → dòng \"Web EMS\" → biểu tượng quả địa cầu."
