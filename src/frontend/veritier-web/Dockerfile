# The web entry container (ADR-0006, ADR-0007): the SPA, forwarding to the api, security headers and the runtime config
# written at start. Build context: this folder. Base images are pinned by digest (linux/amd64).

# pnpm at the version in package.json's packageManager field: change both together.
FROM ghcr.io/pnpm/pnpm:12.29.0-alpine@sha256:229a28466b2ddbbad316c8251170de8805b8f0bdc3dd4fd1717926b8359062f0 AS pnpm

FROM node:26-alpine@sha256:01355dab29982267565decbea1a3aa4a033dc5ab3452ad4df1fe412562b4bbbf AS build
WORKDIR /src
COPY --from=pnpm /opt/pnpm /opt/pnpm
ENV PATH="/opt/pnpm:$PATH"
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY index.html redirect.html vite.config.ts tsconfig*.json ./
COPY public ./public
COPY vite ./vite
COPY src ./src
RUN pnpm run build

FROM nginxinc/nginx-unprivileged:stable-alpine@sha256:e2a8fca8aa356d66159aaf8a877a9c126773635adf210503eefaaeaffeed6ad7
COPY --from=build /src/dist /usr/share/nginx/html
# The full commit SHA from CI; "dev" for local builds.
ARG VERITIER_SHA=dev
LABEL org.opencontainers.image.revision=$VERITIER_SHA
USER root
RUN case "$VERITIER_SHA" in \
      dev) ;; \
      *[!0-9a-f]*|'') echo 'VERITIER_SHA must be a 40-character lowercase commit SHA or dev.' >&2; exit 1 ;; \
      *) [ "${#VERITIER_SHA}" -eq 40 ] || { echo 'VERITIER_SHA must be a 40-character lowercase commit SHA or dev.' >&2; exit 1; } ;; \
    esac \
 && printf '{"sha":"%s"}\n' "$VERITIER_SHA" > /usr/share/nginx/html/version.json \
 && rm /etc/nginx/conf.d/default.conf
COPY docker/nginx.conf /etc/nginx/nginx.conf
COPY --chmod=755 docker/40-veritier-config.sh /docker-entrypoint.d/40-veritier-config.sh
USER 101
# Only the JSON access log and errors reach the container's output.
ENV NGINX_ENTRYPOINT_QUIET_LOGS=1
EXPOSE 8080
