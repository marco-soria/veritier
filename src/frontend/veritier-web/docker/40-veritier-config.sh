#!/bin/sh
# Runs before nginx starts. Writes the SPA's runtime config and the trusted-proxy settings from environment variables.
# A bad value stops the container; the message names the variable, never the value.
set -euf

directory=/tmp/veritier

fail() {
    echo "veritier-web: $1" >&2
    exit 1
}

# grep looks at one line at a time, so a value with a line break is refused before the pattern is tried.
matches() {
    [ "$(printf '%s' "$1" | wc -l)" -eq 0 ] && printf '%s' "$1" | grep -Eiq "$2"
}

require() {
    [ -n "$2" ] || fail "$1 is missing."
    matches "$2" "$3" || fail "$1 has an invalid format."
}

# src/runtimeConfig.ts checks the same three patterns.
require ENTRA_CLIENT_ID "${ENTRA_CLIENT_ID:-}" '^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$'
require ENTRA_AUTHORITY "${ENTRA_AUTHORITY:-}" '^https://[a-z0-9-]+\.ciamlogin\.com/[a-z0-9.-]+$'
require ENTRA_API_SCOPE "${ENTRA_API_SCOPE:-}" '^api://[a-z0-9.-]+/[a-z0-9._-]+$'

mkdir -p "$directory"
printf '{"auth":{"mode":"entra","clientId":"%s","authority":"%s","apiScope":"%s"}}\n' \
    "$ENTRA_CLIENT_ID" "$ENTRA_AUTHORITY" "$ENTRA_API_SCOPE" > "$directory/runtime-config.json"

# Empty trusts nobody: the client's address is the TCP peer and X-Forwarded-* from callers is ignored.
cidr_error='TRUSTED_PROXY_CIDR must be a comma-separated list of CIDR ranges, and none may cover every address.'
trusted=${TRUSTED_PROXY_CIDR:-}
[ -z "$trusted" ] || matches "$trusted" '^[0-9a-f:./, ]*$' || fail "$cidr_error"
ranges=$(printf '%s' "$trusted" | tr ',' ' ')
for range in $ranges; do
    matches "$range" '^[0-9a-f:.]+/[1-9][0-9]{0,2}$' || fail "$cidr_error"
done
{
    echo 'geo $realip_remote_addr $veritier_trusted_peer {'
    echo '    default 0;'
    for range in $ranges; do
        echo "    $range 1;"
    done
    echo '}'
    for range in $ranges; do
        echo "set_real_ip_from $range;"
    done
    echo 'real_ip_header X-Forwarded-For;'
    echo 'real_ip_recursive on;'
} > "$directory/trusted-proxy.conf"

# nginx knows whether each range is real. Its own message would repeat the value.
nginx -t -q 2> /dev/null || fail "$cidr_error"
