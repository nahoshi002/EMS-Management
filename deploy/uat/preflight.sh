#!/usr/bin/env bash
# Kiểm tra máy chủ UAT/production sau khi dựng theo deploy/README.md – CHỈ ĐỌC, không sửa gì, không in giá trị bí mật.
# Chạy trên máy chủ, trong thư mục repo đã checkout (cần deploy/docker-compose.prod.yml):
#   sudo bash deploy/uat/preflight.sh [/etc/ems/compose.env]
# Kết quả: mỗi dòng ĐẠT / CẢNH BÁO / LỖI; mã thoát = số LỖI (0 = sẵn sàng cho UAT).
set -u
COMPOSE_ENV="${1:-/etc/ems/compose.env}"
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
COMPOSE_FILE="$REPO/deploy/docker-compose.prod.yml"
fails=0; warns=0
ok()   { printf '  ĐẠT       %s\n' "$*"; }
warn() { printf '  CẢNH BÁO  %s\n' "$*"; warns=$((warns + 1)); }
bad()  { printf '  LỖI       %s\n' "$*"; fails=$((fails + 1)); }
section() { printf '\n== %s\n' "$*"; }

# Đọc KEY=VALUE từ tệp env (không source để tránh chạy mã trong tệp).
env_get() { # tệp khóa
  local line
  line="$(grep -E "^[[:space:]]*$2=" "$1" 2>/dev/null | tail -n 1)" || true
  line="${line#*=}"; line="${line%$'\r'}"
  line="${line#\"}"; line="${line%\"}"
  printf '%s' "$line"
}

section "Công cụ"
command -v docker >/dev/null && ok "docker $(docker --version 2>/dev/null | sed 's/Docker version //')" || bad "Chưa cài docker"
docker compose version >/dev/null 2>&1 && ok "docker compose $(docker compose version --short 2>/dev/null)" || bad "Chưa có plugin docker compose"
command -v openssl >/dev/null && ok "openssl" || warn "Không có openssl – bỏ qua kiểm tra chứng chỉ"
command -v curl >/dev/null && ok "curl" || bad "Không có curl"
[ -f "$COMPOSE_FILE" ] && ok "Compose: $COMPOSE_FILE" || bad "Không thấy $COMPOSE_FILE (chạy từ repo đã checkout)"

section "compose.env ($COMPOSE_ENV)"
if [ ! -f "$COMPOSE_ENV" ]; then bad "Không có $COMPOSE_ENV (chép từ deploy/prod/compose.env.example)"; fi
SECRETS="$(env_get "$COMPOSE_ENV" EMS_SECRETS_DIR)"; FILES="$(env_get "$COMPOSE_ENV" EMS_FILES_DIR)"
TAG="$(env_get "$COMPOSE_ENV" EMS_IMAGE_TAG)"; HOST="$(env_get "$COMPOSE_ENV" EMS_SERVER_NAME)"
HTTPS_PORT="$(env_get "$COMPOSE_ENV" EMS_HTTPS_PORT)"; HTTPS_PORT="${HTTPS_PORT:-443}"
for k in EMS_SECRETS_DIR EMS_FILES_DIR EMS_IMAGE_TAG EMS_SERVER_NAME; do
  [ -n "$(env_get "$COMPOSE_ENV" $k)" ] && ok "$k đã đặt" || bad "$k chưa đặt"
done
case "$TAG" in
  latest|"") bad "EMS_IMAGE_TAG phải là phiên bản cụ thể (develop-<sha> cho UAT, X.Y.Z cho production), không dùng latest" ;;
  develop-*) ok "Image UAT: $TAG" ;;
  *) ok "Image phát hành: $TAG" ;;
esac

section "Thư mục bí mật ($SECRETS)"
ENVF="$SECRETS/ems.env"
if [ -d "$SECRETS" ]; then
  m="$(stat -c %a "$SECRETS")"; [ "$m" = 700 ] && ok "Quyền thư mục 700" || warn "Quyền thư mục là $m (nên 700)"
else bad "Không có thư mục $SECRETS"; fi
if [ -f "$ENVF" ]; then
  m="$(stat -c %a "$ENVF")"; [ "$m" = 600 ] && ok "ems.env quyền 600" || warn "ems.env quyền $m (nên 600)"
  for k in ConnectionStrings__Ems Auth__Oidc__Issuer Auth__Oidc__SigningCertificatePath Auth__Oidc__EncryptionCertificatePath \
           Auth__Oidc__CertificatePassword Auth__Oidc__Clients__0__ClientId Auth__Oidc__Clients__0__RedirectUris__0 \
           Auth__Oidc__Clients__1__ClientId Auth__Oidc__Clients__1__RedirectUris__0; do
    [ -n "$(env_get "$ENVF" $k)" ] && ok "$k có giá trị" || bad "$k thiếu trong ems.env"
  done
  for k in Email__Smtp__Host Email__Smtp__FromAddress; do
    [ -n "$(env_get "$ENVF" $k)" ] && ok "$k có giá trị" || warn "$k trống – ca email (EML) không chạy được"
  done
  ISSUER="$(env_get "$ENVF" Auth__Oidc__Issuer)"
  [ "$ISSUER" = "https://$HOST/" ] || [ "$ISSUER" = "https://$HOST:$HTTPS_PORT/" ] && ok "Issuer khớp tên miền: $ISSUER" \
    || bad "Auth__Oidc__Issuer ($ISSUER) phải là https://$HOST/ (địa chỉ người dùng gõ)"
  [ "$(env_get "$ENVF" Auth__Oidc__Clients__0__RedirectUris__0)" = "https://$HOST/auth/callback" ] && ok "ems-web quay về https://$HOST/auth/callback" \
    || bad "Auth__Oidc__Clients__0__RedirectUris__0 phải là https://$HOST/auth/callback"
  grep -qE '^[[:space:]]*Bootstrap__AdminInitialPassword=' "$ENVF" && warn "Còn Bootstrap__AdminInitialPassword trong ems.env – xóa sau khi admin đã đổi mật khẩu" \
    || ok "Không còn mật khẩu khởi tạo admin trong ems.env"
  grep -qE '^[[:space:]]*Database__ApplyMigrationsOnStartup=true' "$ENVF" && bad "Database__ApplyMigrationsOnStartup=true – production/UAT không tự migrate" || true
else bad "Không có $ENVF (chép từ deploy/prod/ems.env.example)"; fi

section "Chứng chỉ TLS (nginx, uid 101)"
CRT="$SECRETS/certs/tls.crt"; KEY="$SECRETS/certs/tls.key"
if [ -f "$CRT" ] && [ -f "$KEY" ]; then
  ok "Có tls.crt và tls.key"
  if command -v openssl >/dev/null; then
    openssl x509 -in "$CRT" -noout -checkend 0 >/dev/null 2>&1 && ok "tls.crt còn hạn ($(openssl x509 -in "$CRT" -noout -enddate | cut -d= -f2))" || bad "tls.crt đã hết hạn"
    openssl x509 -in "$CRT" -noout -checkend 2592000 >/dev/null 2>&1 || warn "tls.crt hết hạn trong 30 ngày"
    openssl x509 -in "$CRT" -noout -ext subjectAltName 2>/dev/null | grep -q "DNS:$HOST" && ok "SAN có $HOST" || bad "tls.crt không có DNS:$HOST trong subjectAltName"
    [ "$(openssl x509 -in "$CRT" -noout -modulus 2>/dev/null | md5sum)" = "$(openssl rsa -in "$KEY" -noout -modulus 2>/dev/null | md5sum)" ] \
      && ok "tls.key khớp tls.crt" || warn "Không xác nhận được tls.key khớp tls.crt (khóa không phải RSA hoặc không đọc được)"
  fi
  u="$(stat -c %u "$KEY")"; m="$(stat -c %a "$KEY")"
  { [ "$u" = 101 ] || [ "${m: -1}" -ge 4 ]; } && ok "nginx (uid 101) đọc được tls.key" || bad "tls.key chủ $u quyền $m – nginx (uid 101) không đọc được (chown 101 hoặc cấp quyền đọc)"
else bad "Thiếu $CRT hoặc $KEY"; fi

section "Chứng chỉ token OIDC (ems-api, uid 1654)"
PASS="$(env_get "$ENVF" Auth__Oidc__CertificatePassword 2>/dev/null)"
for f in signing encryption; do
  P="$SECRETS/oidc/$f.pfx"
  if [ -f "$P" ]; then
    u="$(stat -c %u "$P")"; m="$(stat -c %a "$P")"
    { [ "$u" = 1654 ] || [ "${m: -1}" -ge 4 ]; } && ok "$f.pfx: ems-api (uid 1654) đọc được" || bad "$f.pfx chủ $u quyền $m – chown 1654 (xem deploy/README.md)"
    if command -v openssl >/dev/null; then
      if EMS_PFX_PASS="$PASS" openssl pkcs12 -in "$P" -noout -passin env:EMS_PFX_PASS >/dev/null 2>&1 \
        || EMS_PFX_PASS="$PASS" openssl pkcs12 -legacy -in "$P" -noout -passin env:EMS_PFX_PASS >/dev/null 2>&1; then
        ok "$f.pfx mở được bằng Auth__Oidc__CertificatePassword"
      else bad "$f.pfx không mở được bằng mật khẩu trong ems.env"; fi
    fi
  else bad "Thiếu $P (tạo theo deploy/README.md mục Đăng nhập)"; fi
done
[ "$(env_get "$ENVF" Auth__Oidc__SigningCertificatePath)" = /run/ems-oidc/signing.pfx ] && ok "Đường dẫn chứng chỉ trong container đúng" \
  || warn "Auth__Oidc__SigningCertificatePath khác /run/ems-oidc/signing.pfx (thư mục gắn trong compose)"

section "Thư mục tệp ($FILES)"
if [ -d "$FILES" ]; then
  u="$(stat -c %u "$FILES")"; m="$(stat -c %a "$FILES")"
  [ "$u" = 1654 ] && ok "Chủ uid 1654 (ems-api/worker ghi được)" || warn "Chủ uid $u quyền $m – ems-api/worker (uid 1654) cần quyền ghi"
  df -h "$FILES" | awk 'NR==2{print "  THÔNG TIN  dung lượng trống: "$4" / "$2}'
else bad "Không có $FILES (thư mục/NAS lưu tệp – KT-04)"; fi

section "Compose và container"
if ! docker compose version >/dev/null 2>&1; then bad "Bỏ qua kiểm tra container: chưa có docker compose"; else
C=(docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV")
"${C[@]}" config -q 2>/dev/null && ok "compose config hợp lệ" || bad "compose config lỗi: chạy '${C[*]} config' để xem"
for s in ems-api ems-worker ems-web; do
  st="$("${C[@]}" ps --format '{{.Service}} {{.State}} {{.Health}}' 2>/dev/null | awk -v s=$s '$1==s{print $2" "$3}')"
  case "$st" in
    "running healthy"|"running ") ok "$s đang chạy ${st#running}" ;;
    running*) warn "$s: $st" ;;
    "") bad "$s chưa chạy ('${C[*]} up -d')" ;;
    *) bad "$s: $st" ;;
  esac
done
"${C[@]}" exec -T ems-web nginx -t >/dev/null 2>&1 && ok "nginx -t trong ems-web" || bad "nginx -t lỗi trong ems-web ('${C[*]} exec ems-web nginx -t')"
n="$("${C[@]}" logs --since 24h ems-api ems-worker 2>/dev/null | grep -cE '\b(fail|crit)\b|Unhandled exception|startup exception')"
[ "${n:-0}" -eq 0 ] && ok "Không có lỗi fail/crit trong log 24 giờ" || warn "$n dòng lỗi fail/crit trong log 24 giờ ('${C[*]} logs ems-api ems-worker')"
"${C[@]}" logs --since 48h ems-worker 2>/dev/null | grep -q "Dọn OIDC" && ok "Worker đã chạy job dọn token OIDC" || warn "Chưa thấy log 'Dọn OIDC' của Worker (job chạy sau khi Worker khởi động)"
fi

section "HTTPS tại chỗ (https://$HOST)"
CURL=(curl -sS -o /dev/null -w '%{http_code}' --max-time 10 --resolve "$HOST:$HTTPS_PORT:127.0.0.1" --cacert "$CRT")
code="$("${CURL[@]}" "https://$HOST:$HTTPS_PORT/health/ready" 2>/dev/null)"
[ "$code" = 200 ] && ok "/health/ready 200 (TLS hợp lệ với tls.crt)" || {
  code2="$(curl -sk -o /dev/null -w '%{http_code}' --max-time 10 --resolve "$HOST:$HTTPS_PORT:127.0.0.1" "https://$HOST:$HTTPS_PORT/health/ready")"
  [ "$code2" = 200 ] && warn "/health/ready 200 nhưng tls.crt không tự xác minh (chứng chỉ do CA nội bộ cấp – kiểm từ máy trạm)" || bad "/health/ready trả $code2"; }
iss="$(curl -sk --max-time 10 --resolve "$HOST:$HTTPS_PORT:127.0.0.1" "https://$HOST:$HTTPS_PORT/.well-known/openid-configuration" | grep -o '"issuer":"[^"]*"' | cut -d'"' -f4)"
[ -n "$iss" ] && [ "$iss" = "${ISSUER:-}" ] && ok "OIDC issuer = $iss" || bad "OIDC discovery issuer '$iss' khác Auth__Oidc__Issuer"
code="$(curl -sk -o /dev/null -w '%{http_code}' --max-time 10 --resolve "$HOST:$HTTPS_PORT:127.0.0.1" -X POST -H 'Content-Type: application/json' -d '{}' "https://$HOST:$HTTPS_PORT/api/v1/Auth/Dev-Token")"
[ "$code" = 404 ] && ok "Dev-Token đã tắt (404)" || bad "Dev-Token trả $code – môi trường không phải Production?"

printf '\nKết quả: %d lỗi, %d cảnh báo.\n' "$fails" "$warns"
[ "$fails" -eq 0 ] && echo "Máy chủ sẵn sàng; chạy tiếp tools/uat/check-remote.mjs từ một máy trạm trong mạng bệnh viện."
exit "$fails"
