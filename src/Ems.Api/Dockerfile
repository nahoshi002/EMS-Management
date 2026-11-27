# Image Ems.Api (build context = gốc repo):  docker build -f src/Ems.Api/Dockerfile -t ems-api:<phiên-bản> .
# Không chứa bí mật: chuỗi kết nối, khóa ký JWT, SMTP truyền bằng biến môi trường khi chạy (AGENTS.md quy tắc 12).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src/ src/
RUN dotnet restore src/Ems.Api/Ems.Api.csproj
RUN dotnet publish src/Ems.Api/Ems.Api.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV DOTNET_RUNNING_IN_CONTAINER=true
# Phông DejaVu Sans (có tiếng Việt) cho báo cáo PDF – PDFsharp bản Core không tự dùng phông hệ thống (2026-11-23).
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Người dùng không phải root có sẵn trong image .NET.
USER $APP_UID
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Ems.Api.dll"]