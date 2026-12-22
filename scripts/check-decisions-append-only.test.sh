#!/usr/bin/env bash
# Tests check-decisions-append-only.sh in a throwaway repository.
set -euo pipefail

script="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/check-decisions-append-only.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
git init --quiet
git config user.name test
git config user.email test@example.invalid
git config core.autocrlf false
git config commit.gpgsign false
mkdir docs
failures=0

commit() { git add -A; git commit --quiet --allow-empty -m "$1"; }
expect() { # <name> <PASS|FAIL> <base>
  local output
  output=$(bash "$script" "$3" 2>&1) || true
  if [[ "$output" == "$2:"* ]]; then echo "ok   $1"; else echo "FAIL $1: $output"; failures=$((failures + 1)); fi
}

commit empty
empty=$(git rev-parse HEAD)
expect "file missing in HEAD" FAIL "$empty"
printf 'one\ntwo\n' > docs/decisions.md; commit base
base=$(git rev-parse HEAD)
expect "new file" PASS "$empty"
expect "unchanged" PASS "$base"
expect "unknown base" FAIL "no-such-revision"

try() { # <name> <PASS|FAIL> <content>
  git reset --quiet --hard "$base"
  printf '%b' "$3" > docs/decisions.md; commit "$1"
  expect "$1" "$2" "$base"
}
try "appended" PASS 'one\ntwo\nthree\n'
try "inserted above" FAIL 'zero\none\ntwo\n'
try "edited" FAIL 'one\nTWO\nthree\n'
try "truncated" FAIL 'one\n'
git reset --quiet --hard "$base"
git rm --quiet docs/decisions.md; commit deleted
expect "deleted" FAIL "$base"

if [ "$failures" -gt 0 ]; then echo "RESULT: FAIL ($failures)"; exit 1; fi
echo "RESULT: PASS (9/9)"
