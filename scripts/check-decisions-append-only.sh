#!/usr/bin/env bash
# Fails unless docs/decisions.md at the base revision is an exact prefix of the version in HEAD.
# Usage: check-decisions-append-only.sh <base-revision>
set -euo pipefail

base="${1:?usage: check-decisions-append-only.sh <base-revision>}"
file="docs/decisions.md"

git rev-parse --verify --quiet "${base}^{commit}" > /dev/null || { echo "FAIL: unknown base revision: ${base}"; exit 1; }
git cat-file -e "HEAD:${file}" 2> /dev/null || { echo "FAIL: ${file} is missing in HEAD"; exit 1; }
if ! git cat-file -e "${base}:${file}" 2> /dev/null; then
  echo "PASS: ${file} is new"
  exit 0
fi

size=$(git cat-file -s "${base}:${file}")
if cmp --silent --bytes="${size}" <(git show "${base}:${file}") <(git show "HEAD:${file}"); then
  echo "PASS: ${file} only grew at the end"
else
  echo "FAIL: ${file} is append-only: add a new entry at the end that supersedes the old one"
  exit 1
fi
