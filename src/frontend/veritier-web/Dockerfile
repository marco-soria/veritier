# The web entry container (ADR-0006, ADR-0007): the SPA, forwarding to the api, security headers and the runtime config
# written at start. Build context: this folder. Base images are pinned by the digest of
# the multi-platform index, as Dependabot writes it: build with --platform linux/amd64.

# pnpm at the version in package.json's packageManager field: change both together.
FROM ghcr.io/pnpm/pnpm:12.29.0-alpine@sha256:8d85b4dffb4b325c009f4819ab10ac24b240d8bef894e54acc07351ecf926a85 AS pnpm

FROM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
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

FROM nginxinc/nginx-unprivileged:stable-alpine@sha256:f5116ed4606f3eb015dd4a8e28cb9b351476dc0ad4bc6e9f93b19cec130cdf03
COPY --from=build /src/dist /usr/share/nginx/html
# The full commit SHA from CI; "dev" for local builds.
ARG VERITIER_SHA=dev
LABEL org.opencontainers.image.revision=$VERITIER_SHA \
      org.opencontainers.image.source=https://github.com/marco-soria/veritier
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
