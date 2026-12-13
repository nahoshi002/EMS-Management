# Image Ems.Worker (build context = gốc repo):  docker build -f src/Ems.Worker/Dockerfile -t ems-worker:<phiên-bản> .
# Không chứa bí mật: chuỗi kết nối, khóa ký JWT, SMTP truyền bằng biến môi trường khi chạy (AGENTS.md quy tắc 12).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src/ src/
RUN dotnet restore src/Ems.Worker/Ems.Worker.csproj
RUN dotnet publish src/Ems.Worker/Ems.Worker.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV DOTNET_RUNNING_IN_CONTAINER=true
# Phông cho PDF do Worker dựng (đóng dấu tệp ký số SmartCA, báo cáo gửi định kỳ): như ems-api – DejaVu Sans và Liberation Serif (cỡ chữ như Times New Roman).
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core fonts-liberation && rm -rf /var/lib/apt/lists/*
# Thư mục tệp thuộc người dùng app (như ems-api) – volume Docker mới tạo nhận quyền này.
RUN mkdir -p /data/files && chown $APP_UID /data/files
# Người dùng không phải root có sẵn trong image .NET.
USER $APP_UID
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Ems.Worker.dll"]