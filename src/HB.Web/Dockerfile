FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.29-alpine AS runtime
ENV HB_API_BASE_URL=
ENV HB_API_UPSTREAM=
ENV NGINX_PORT=8080
USER root
RUN mkdir -p /etc/nginx/snippets \
    && chown -R 101:101 /etc/nginx/snippets /etc/nginx/conf.d /usr/share/nginx/html
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY docker/40-hb-config.sh /docker-entrypoint.d/40-hb-config.sh
RUN chmod +x /docker-entrypoint.d/40-hb-config.sh
USER 101
COPY --from=build --chown=101:101 /app/dist /usr/share/nginx/html
EXPOSE 8080
