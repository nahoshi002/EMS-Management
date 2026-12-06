#!/usr/bin/env sh
# Tải mô hình nhận diện khuôn mặt (ADR-0014) vào tools/face-models/models (hoặc thư mục $1), kiểm SHA-256.
#   sh tools/face-models/download.sh [thư-mục]
# Nguồn: kho chính thức OpenCV Zoo (github.com/opencv/opencv_zoo) – YuNet (MIT), SFace int8 (Apache-2.0). Mô hình không đưa vào git.
set -eu
TARGET="${1:-$(dirname "$0")/models}"
mkdir -p "$TARGET"
fetch() {
  name="$1"; url="$2"; sha="$3"; file="$TARGET/$name"
  if [ -f "$file" ] && echo "$sha  $file" | sha256sum -c - >/dev/null 2>&1; then echo "Đã có: $name"; return; fi
  echo "Tải $name…"
  curl -fsSL -o "$file.part" "$url"
  if ! echo "$sha  $file.part" | sha256sum -c - >/dev/null 2>&1; then rm -f "$file.part"; echo "Sai mã băm $name" >&2; exit 1; fi
  mv "$file.part" "$file"
  echo "Xong: $name"
}
fetch face_detection_yunet_2023mar.onnx \
  https://github.com/opencv/opencv_zoo/raw/main/models/face_detection_yunet/face_detection_yunet_2023mar.onnx \
  8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4
fetch face_recognition_sface_2021dec_int8.onnx \
  https://github.com/opencv/opencv_zoo/raw/main/models/face_recognition_sface/face_recognition_sface_2021dec_int8.onnx \
  2b0e941e6f16cc048c20aee0c8e31f569118f65d702914540f7bfdc14048d78a
