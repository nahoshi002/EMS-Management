# Image Ems.Api (build context = gốc repo):  docker build -f src/Ems.Api/Dockerfile -t ems-api:<phiên-bản> .
# Không chứa bí mật: chuỗi kết nối, khóa ký JWT, SMTP truyền bằng biến môi trường khi chạy (AGENTS.md quy tắc 12).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src/ src/
# Trợ lý AI (2026-12-10): chỉ các tệp hướng dẫn .md (không ảnh) – Ems.Api.csproj chép vào thư mục guides của bản build.
COPY docs/guides/*.md docs/guides/
RUN dotnet restore src/Ems.Api/Ems.Api.csproj
RUN dotnet publish src/Ems.Api/Ems.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false
# Chấm công khuôn mặt (ADR-0014): mô hình OpenCV Zoo (YuNet MIT, SFace Apache-2.0) tải lúc build, kiểm SHA-256 – không đưa vào git.
COPY tools/face-models/download.sh /tmp/download-face-models.sh
RUN sh /tmp/download-face-models.sh /app/face-models

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV DOTNET_RUNNING_IN_CONTAINER=true
# Phông cho báo cáo PDF (có tiếng Việt): DejaVu Sans (bảng đơn giản) và Liberation Serif – cùng kích thước chữ với Times New Roman theo thể thức NĐ 30/2020.
# Chấm công khuôn mặt + đọc QR CCCD (ADR-0014): libOpenCvSharpExtern (OpenCvSharp4.official.runtime.linux-x64) liên kết động tới
# GTK3/X11/freetype/harfbuzz/libatomic – image aspnet không có sẵn nên thiếu là "Unable to load shared library 'OpenCvSharpExtern'".
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core fonts-liberation \
        libgtk-3-0t64 libatomic1 libfreetype6 libharfbuzz0b libdrm2 libx11-6 \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Thư mục tệp (FileStore__Local__RootPath) thuộc người dùng app: volume Docker mới tạo nhận quyền này, nên ghi được tệp DOC/minh chứng.
# (Thư mục NAS/bind mount ở UAT/production vẫn phải cấp quyền ghi cho uid 1654 trên máy chủ.)
RUN mkdir -p /data/files && chown $APP_UID /data/files
# Người dùng không phải root có sẵn trong image .NET.
USER $APP_UID
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Ems.Api.dll"]