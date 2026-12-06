# Tải mô hình nhận diện khuôn mặt (ADR-0014) vào tools/face-models/models (hoặc thư mục chỉ định), kiểm SHA-256.
#   powershell -ExecutionPolicy Bypass -File tools/face-models/download.ps1 [-Target <thư mục>]
# Nguồn: kho chính thức OpenCV Zoo (github.com/opencv/opencv_zoo) – YuNet (MIT), SFace int8 (Apache-2.0). Mô hình không đưa vào git.
param([string]$Target = (Join-Path $PSScriptRoot 'models'))
$ErrorActionPreference = 'Stop'
$models = @(
  @{ Name = 'face_detection_yunet_2023mar.onnx'; Url = 'https://github.com/opencv/opencv_zoo/raw/main/models/face_detection_yunet/face_detection_yunet_2023mar.onnx'; Sha256 = '8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4' },
  @{ Name = 'face_recognition_sface_2021dec_int8.onnx'; Url = 'https://github.com/opencv/opencv_zoo/raw/main/models/face_recognition_sface/face_recognition_sface_2021dec_int8.onnx'; Sha256 = '2b0e941e6f16cc048c20aee0c8e31f569118f65d702914540f7bfdc14048d78a' }
)
New-Item -ItemType Directory -Force $Target | Out-Null
foreach ($m in $models) {
  $file = Join-Path $Target $m.Name
  if ((Test-Path $file) -and ((Get-FileHash $file -Algorithm SHA256).Hash.ToLower() -eq $m.Sha256)) { "Đã có: $($m.Name)"; continue }
  "Tải $($m.Name)…"
  Invoke-WebRequest -UseBasicParsing -Uri $m.Url -OutFile "$file.part"
  $hash = (Get-FileHash "$file.part" -Algorithm SHA256).Hash.ToLower()
  if ($hash -ne $m.Sha256) { Remove-Item "$file.part"; throw "Sai mã băm $($m.Name): $hash (mong đợi $($m.Sha256))" }
  Move-Item -Force "$file.part" $file
  "Xong: $($m.Name)"
}
