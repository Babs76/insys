#!/usr/bin/env bash
# ============================================================================
# OPENFACTOR TECHNOLOGY GROUP
# CONFIDENTIAL AND PROPRIETARY SOFTWARE
# ============================================================================
# Copyright (c) 2026 OpenFactor Technology Group.
# All rights reserved.
# PRODUCT       : OFTSure UIP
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
# The Preview upgrade's release check (deploy/preview/preview.sh: read_release and running_release; Ade, 27 and 28 November and 3 December
# 2026), against a stubbed server and a small real git repository. The release is read from the Helm record (its last revision deployed, and
# the API commit it set), never from a value in the code: the run passes only when this checkout descends from that commit, the database's
# applied migrations are exactly that commit's, with this checkout's checksums, and every ready API pod reports it at /health/version.
# Anything else fails the run. No network, no server.
# shellcheck disable=SC2034,SC2329,SC2001 # the stubs and variables are read by preview.sh's functions, sourced at run time
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
p="$repo/deploy/preview/preview.sh"

# Nothing in preview.sh names a release by hand any more.
if grep -nE '^(release_commit|release_migration)=[^ ]' "$p"; then echo "FAIL preview.sh sets the release by hand"; exit 1; fi
echo "PASS no-release-set-by-hand"

sed -n '/^show_running()/,/^}/p;/^read_release()/,/^}/p;/^migrations_match()/,/^}/p;/^running_release()/,/^}/p;/^counts()/,/^}/p;/^api_commits()/,/^}/p;/^api_reports()/,/^}/p' \
  "$p" > "$tmp/functions.sh"
for f in read_release running_release counts show_running migrations_match api_commits api_reports; do
  grep -q "^$f()" "$tmp/functions.sh" || { echo "$f not found in preview.sh"; exit 1; }
done

# A small real repository. old: V0001 to V0003 (what a hand-set value would have named when the code was written). moved: V0004 added, and
# deployed since (the Preview has moved on). head: this checkout, a later commit with V0005. side: a commit head doesn't descend from.
fake="$tmp/repo"
mkdir -p "$fake/deploy/preview" "$fake/db/migrations"
g() { git -C "$fake" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false "$@"; }
g init -q
mig() { printf 'SELECT %s;\n' "$1" > "$fake/db/migrations/V000${1}__m$1.sql"; }
for v in 1 2 3; do mig "$v"; done
echo 'R' > "$fake/db/migrations/R__repeatable.sql"
g add -A && g commit -qm old && old=$(g rev-parse HEAD)
mig 4; g add -A && g commit -qm moved && moved=$(g rev-parse HEAD)
g checkout -qb side "$old"; echo side > "$fake/side.txt"; g add -A && g commit -qm side && side=$(g rev-parse HEAD)
g checkout -q -; mig 5; g add -A && g commit -qm head && head=$(g rev-parse HEAD)
sums() { for v in "$@"; do echo "$v $(sha256sum "$fake/db/migrations/V000${v}__m$v.sql" | cut -d' ' -f1)"; done; }

run() { # Helm status, Helm's API tag, applied migrations, then what each ready pod's /health/version answers (a commit, 404, or none)
  printf '%s\n' "$3" > "$tmp/applied"
  helm_status=$1 helm_tag=$2 answers=$4
  (
    set -euo pipefail
    here="$fake/deploy/preview"
    revision=$head
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/functions.sh"
    fail() { echo "FAILED: $*"; exit 1; }
    on_server() {
      case "$*" in
        *"helm get values"*) printf '%s\n%s\n' "$helm_status" "$helm_tag" ;;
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

failures=0
expect() { # name, pass or "fail:<words the failure must contain>", Helm status, Helm tag, applied, answers
  local out status=0
  out=$(run "$3" "$4" "$5" "$6") || status=$?
  if { [ "$2" = pass ] && [ $status -eq 0 ] && grep -q "The back end running is " <<<"$out"; } \
    || { [ "$2" != pass ] && [ $status -ne 0 ] && grep '^FAILED: ' <<<"$out" | grep -qF -- "${2#fail:}"; }; then
    echo "PASS $1$( [ "$2" != pass ] && grep '^FAILED: ' <<<"$out" | sed 's/^/: /')"
  else
    echo "FAIL $1 (status $status):"; sed 's/^/  /' <<<"$out"; failures=$((failures + 1))
  fi
}
m3=$(sums 1 2 3); m4=$(sums 1 2 3 4)
# The Preview has moved on since the code was written: it runs moved (V0004), which no value in the code names. The check follows the Helm
# record, so it passes, and holds the database to moved's migrations, not the older ones.
expect the-preview-moved-on-passes pass deployed "$moved" "$m4" "$moved"
expect the-preview-moved-on-with-the-old-migrations-fails "fail:migrations aren't" deployed "$moved" "$m3" "$moved"
expect the-preview-moved-on-with-the-old-api-fails "fail:API serving isn't" deployed "$moved" "$m4" "$old"
expect the-older-release-passes pass deployed "$old" "$m3" "$old"
expect two-pods-of-the-release-pass pass deployed "$moved" "$m4" "$moved $moved"
expect a-missing-migration-fails "fail:migrations aren't" deployed "$moved" "$(head -n 3 <<<"$m4")" "$moved"
expect a-later-migration-fails "fail:migrations aren't" deployed "$moved" "$(sums 1 2 3 4 5)" "$moved"
expect a-changed-checksum-fails "fail:migrations aren't" deployed "$moved" "$(sed '2s/ .*/ 0000000000000000000000000000000000000000000000000000000000000000/' <<<"$m4")" "$moved"
expect an-empty-database-fails "fail:migrations aren't" deployed "$moved" "" "$moved"
expect one-pod-of-another-commit-fails "fail:API serving isn't" deployed "$moved" "$m4" "$moved $old"
expect an-api-without-health-version-fails "fail:API serving isn't" deployed "$moved" "$m4" "404"
expect no-ready-api-pod-fails "fail:API serving isn't" deployed "$moved" "$m4" "none"
expect a-failed-helm-revision-fails "fail:is failed, not deployed" failed "$moved" "$m4" "$moved"
expect a-pending-helm-revision-fails "fail:is pending-upgrade, not deployed" pending-upgrade "$moved" "$m4" "$moved"
expect no-helm-release-fails "fail:is unknown, not deployed" "" "" "$m4" "$moved"
expect a-helm-tag-that-isnt-a-commit-fails "fail:names no API commit" deployed latest "$m4" "$moved"
expect an-unknown-commit-fails "fail:isn't in this repository" deployed 0123456789abcdef0123456789abcdef01234567 "$m4" "$moved"
expect a-release-this-checkout-doesnt-descend-from-fails "fail:doesn't descend from" deployed "$side" "$m3" "$side"
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "19 scenarios passed"
