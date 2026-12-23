#!/usr/bin/env bash
# Tests ghcr-tag-state.sh with sample answers of `docker buildx imagetools inspect`. Uses no network.
set -uo pipefail

script="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/ghcr-tag-state.sh"
stub=$(mktemp)
trap 'rm -f "$stub"' EXIT
echo 'printf "%s\n" "$STUB_OUTPUT"; exit "$STUB_STATUS"' > "$stub"
ref=ghcr.io/owner/veritier-api:abc
digest=$(printf 'a%.0s' {1..64})
failures=0
count=0

expect() { # <exists|missing|error> <name> <exit code> <output>
  local got
  got=$(STUB_STATUS=$3 STUB_OUTPUT=$4 INSPECT="bash $stub" bash "$script" "$ref" 2> /dev/null) || got=error
  count=$((count + 1))
  if [ "$got" = "$1" ]; then echo "ok   $2"; else echo "FAIL $2: expected $1, got $got"; failures=$((failures + 1)); fi
}

expect exists "tag found" 0 "Name:      $ref"$'\n'"Digest:    sha256:$digest"
expect missing "tag not found" 1 "ERROR: $ref: not found"
expect missing "manifest unknown" 1 "ERROR: failed to resolve: MANIFEST_UNKNOWN: manifest unknown"
expect error "another tag not found" 1 "ERROR: ghcr.io/owner/other:abc: not found"
expect error "unauthorized" 1 "ERROR: failed to authorize: failed to fetch oauth token: 401 Unauthorized"
expect error "denied" 1 "ERROR: unexpected status from HEAD request to https://ghcr.io/v2/: 403 Forbidden"
expect error "server error" 1 "ERROR: unexpected status from HEAD request to https://ghcr.io/v2/: 503 Service Unavailable"
expect error "no network" 1 "ERROR: dial tcp: lookup ghcr.io: no such host"
expect error "malformed answer" 0 "<html>Service page</html>"
expect error "malformed digest" 0 "Digest:    sha256:abc"
expect error "empty answer" 0 ""
expect error "empty error" 1 ""
expect error "buildx missing" 127 "bash: docker: command not found"

if [ "$failures" -gt 0 ]; then echo "RESULT: FAIL ($failures)"; exit 1; fi
echo "RESULT: PASS ($count/$count)"
