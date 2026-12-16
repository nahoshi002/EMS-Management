#!/bin/sh
# Nạp lại nginx khi tls.crt/tls.key trong /etc/nginx/certs đổi (đổi EMS_TEST_HOST trên máy thử, gia hạn chứng chỉ trên UAT/production),
# không cần khởi động lại container. Kiểm mỗi EMS_CERT_RELOAD_INTERVAL giây (mặc định 30; 0 = tắt). Cấu hình lỗi thì giữ chứng chỉ cũ.
set -eu
interval="${EMS_CERT_RELOAD_INTERVAL:-30}"
[ "$interval" = "0" ] && exit 0
dir=/etc/nginx/certs
fingerprint() { cat "$dir/tls.crt" "$dir/tls.key" 2>/dev/null | md5sum | cut -d' ' -f1; }
(
  last="$(fingerprint)"
  while sleep "$interval"; do
    now="$(fingerprint)"
    [ "$now" = "$last" ] && continue
    if nginx -t -q && nginx -s reload; then
      echo "ems-web: chứng chỉ TLS đã đổi, đã nạp lại nginx"
      last="$now"
    else
      echo "ems-web: chứng chỉ TLS mới lỗi, giữ chứng chỉ cũ" >&2
    fi
  done
) &
