# Image ems-web (build context = thư mục web):  docker build -t ems-web:<phiên-bản> web
# Build React (Vite) rồi phục vụ bằng nginx không chạy root; /api và /health chuyển tới ems-api; TLS kết thúc tại đây.
# Không chứa bí mật/chứng chỉ: chứng chỉ gắn vào /etc/nginx/certs khi chạy (deploy/docker-compose.prod.yml).
FROM node:24-alpine AS build
WORKDIR /web
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
# Cách đăng nhập của bản build: oidc (UAT/production, mặc định) | dev-token (máy thử với API Development – docker-compose.app.yml).
ARG VITE_AUTH_MODE=oidc
ENV VITE_AUTH_MODE=$VITE_AUTH_MODE
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.27-alpine AS runtime
# Mẫu cấu hình: entrypoint của image nginx thay biến ${EMS_*} rồi ghi vào /etc/nginx/conf.d khi khởi động.
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
# Tự nạp lại nginx khi chứng chỉ trong /etc/nginx/certs đổi (entrypoint của image nginx chạy mọi script trong /docker-entrypoint.d).
COPY --chmod=755 nginx/40-reload-on-cert-change.sh /docker-entrypoint.d/40-reload-on-cert-change.sh
COPY --from=build /web/dist /usr/share/nginx/html
ENV EMS_API_UPSTREAM=http://ems-api:8080 \
    EMS_SERVER_NAME=_ \
    EMS_PUBLIC_HTTPS_PORT=443 \
    NGINX_ENVSUBST_FILTER=^EMS_
EXPOSE 8080 8443
