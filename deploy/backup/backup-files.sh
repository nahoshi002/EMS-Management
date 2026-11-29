#!/usr/bin/env bash
# NFR-DATA-002: đồng bộ kho tệp EMS sang nơi sao lưu SAU mỗi lần sao lưu log CSDL.
# Kho tệp ghi một lần, tên tệp = SHA-256 (ADR-0005) → chỉ chép tệp mới, KHÔNG xóa ở đích (bản sao lưu giữ cả tệp các bản CSDL cũ cần).
# Dùng: backup-files.sh /data/files /backup/ems-files
set -euo pipefail
SRC="${1:?thư mục kho tệp}"; DST="${2:?thư mục sao lưu}"
mkdir -p "$DST"
rsync -a --ignore-existing --exclude '.incoming/' "$SRC/" "$DST/"
echo "Đã đồng bộ kho tệp $(date -u +%FT%TZ): $(find "$DST" -type f | wc -l) tệp ở $DST"
