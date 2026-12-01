FROM node:24-alpine AS build
WORKDIR /app
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ .
RUN npm run build

FROM nginxinc/nginx-unprivileged:mainline-alpine3.24-slim AS runtime
USER root
RUN apk upgrade --no-cache
USER 101
ENV API_UPSTREAM=http://api:8080
COPY infrastructure/docker/nginx.conf /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
