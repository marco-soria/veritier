#!/usr/bin/env bash
# Prints "exists" or "missing" for one image tag in the registry, so images.yml never overwrites a full-SHA tag.
# Only the registry's clear "not found" counts as missing. Any other error or an unexpected answer fails.
# Private images need a `docker login` first. INSPECT replaces the command in ghcr-tag-state.test.sh.
set -uo pipefail

ref=${1:?usage: ghcr-tag-state.sh <registry/repository:tag>}
# shellcheck disable=SC2086 # INSPECT is a command with arguments.
output=$(${INSPECT:-docker buildx imagetools inspect} "$ref" 2>&1)
status=$?

if [ "$status" -eq 0 ] && grep -Eq '^Digest: +sha256:[0-9a-f]{64}$' <<< "$output"; then
  echo exists
elif [ "$status" -ne 0 ] && { grep -Fxq "ERROR: ${ref}: not found" <<< "$output" ||
  grep -Eiq '^ERROR: .*manifest unknown' <<< "$output"; }; then
  echo missing
else
  echo "Could not read the state of ${ref} (exit ${status}); not assuming that it is missing." >&2
  echo "$output" >&2
  exit 1
fi
