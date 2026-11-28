#!/usr/bin/env bash
# ============================================================================
# OPENFACTOR TECHNOLOGY GROUP
# CONFIDENTIAL AND PROPRIETARY SOFTWARE
# ============================================================================
# Copyright (c) 2026 OpenFactor Technology Group.
# All rights reserved.
# PRODUCT       : INSYS
# COMPONENT     : Build
# CONFIDENTIALITY AND INTELLECTUAL PROPERTY NOTICE
# This source code and its associated documentation contain confidential and
# proprietary information belonging to OpenFactor Technology Group or its
# applicable intellectual property rights holder.
# This material is provided solely for authorised development, maintenance,
# operation or evaluation purposes, as applicable. No person may reproduce,
# modify, distribute, disclose, publish or otherwise use this material except
# as expressly permitted by an applicable written agreement or licence.
# No ownership rights or licence to any intellectual property are granted
# by the inclusion of this notice, except as expressly provided in an
# applicable written agreement or licence.
# Third-party software, open-source components and customer-owned materials
# remain subject to their respective ownership rights and applicable licences
# or agreements.
# UNAUTHORISED ACCESS, USE, COPYING OR DISCLOSURE IS PROHIBITED.
# ============================================================================
# The Preview upgrade's release check (deploy/preview/preview.sh: running_release; Ade, 27 and 28 November 2026), against a stubbed server
# and a small fake repository: it passes only when the database's applied migrations are exactly the release's, with the same checksums,
# and every ready API pod reports release_commit at /health/version. Anything else fails the run. No network, no server.
# shellcheck disable=SC2034,SC2329,SC2001 # the stubs and variables are read by preview.sh's functions, sourced at run time
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

awk '/^release_commit=/{on=1} on{print} on&&/^release_migration=/{exit}' "$repo/deploy/preview/preview.sh" > "$tmp/functions.sh"
sed -n '/^show_running()/,/^}/p;/^migrations_match()/,/^}/p;/^running_release()/,/^}/p;/^counts()/,/^}/p;/^api_commits()/,/^}/p;/^api_reports()/,/^}/p' \
  "$repo/deploy/preview/preview.sh" >> "$tmp/functions.sh"
for f in running_release counts show_running migrations_match api_commits api_reports; do
  grep -q "^$f()" "$tmp/functions.sh" || { echo "$f not found in preview.sh"; exit 1; }
done
release=$(sed -n 's/^release_commit=\([0-9a-f]\{40\}\)$/\1/p' "$repo/deploy/preview/preview.sh")
[ -n "$release" ] || { echo "preview.sh names no release_commit of 40 hex"; exit 1; }

# A fake checkout: db/migrations, with V0001 to V0003 in the release and V0004 after it.
fake="$tmp/repo"
mkdir -p "$fake/deploy/preview" "$fake/db/migrations"
for v in 1 2 3 4; do printf 'SELECT %s;\n' "$v" > "$fake/db/migrations/V000${v}__m$v.sql"; done
release_sums() { for v in 1 2 3; do echo "$v $(sha256sum "$fake/db/migrations/V000${v}__m$v.sql" | cut -d' ' -f1)"; done; }

run() { # applied migrations, then what each ready pod's /health/version answers (a commit, 404, or none for no ready pod), space-separated
  printf '%s\n' "$1" > "$tmp/applied"
  answers=$2
  (
    set -euo pipefail
    here="$fake/deploy/preview"
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/functions.sh"
    release_migration=3
    fail() { echo "FAILED: $*"; exit 1; }
    on_server() {
      case "$*" in
        *"ready==true"*) n=0; for a in $answers; do [ "$a" = none ] || printf '10.42.0.%s ' $((n += 1)); done ;;
        *"/health/version"*) ip=${*##*http://}; ip=${ip%%:*}; a=$(cut -d' ' -f"${ip##*.}" <<<"$answers")
          if [ "$a" = 404 ]; then printf ' HTTP 404'; else printf '{"commit":"%s"} HTTP 200' "$a"; fi ;;
        *psql*) if grep -q schema_migration; then cat "$tmp/applied"; else echo "parties 1"; fi ;;
        *) echo "  (what is running)" ;;
      esac
    }
    running_release
  ) 2>&1
}

good=$(release_sums)
other=ca1bf2ba3ce755991a14df2fdd671caf473ddcc8
failures=0
expect() { # name, pass or fail, applied, answers
  local out status=0
  out=$(run "$3" "$4") || status=$?
  if { [ "$2" = pass ] && [ $status -eq 0 ] && grep -q "The back end running is " <<<"$out"; } || { [ "$2" = fail ] && [ $status -ne 0 ] && grep -q '^FAILED: ' <<<"$out"; }; then
    echo "PASS $1$( [ "$2" = fail ] && grep '^FAILED: ' <<<"$out" | sed 's/^/: /')"
  else
    echo "FAIL $1 (status $status):"; sed 's/^/  /' <<<"$out"; failures=$((failures + 1))
  fi
}
expect the-release-passes pass "$good" "$release"
expect two-pods-of-the-release-pass pass "$good" "$release $release"
expect a-missing-migration-fails fail "$(head -n 2 <<<"$good")" "$release"
expect a-later-migration-fails fail "$good
4 $(sha256sum "$fake/db/migrations/V0004__m4.sql" | cut -d' ' -f1)" "$release"
expect a-changed-checksum-fails fail "$(sed '2s/ .*/ 0000000000000000000000000000000000000000000000000000000000000000/' <<<"$good")" "$release"
expect an-empty-database-fails fail "" "$release"
expect another-api-commit-fails fail "$good" "$other"
expect one-pod-of-another-commit-fails fail "$good" "$release $other"
expect an-api-without-health-version-fails fail "$good" "404"
expect no-ready-api-pod-fails fail "$good" "none"
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "10 scenarios passed"
