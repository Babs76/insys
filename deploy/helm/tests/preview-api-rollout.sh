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
# The API serving is the one just deployed (Ade, 28 November 2026). Upgrade run 45986530877 migrated the database but left the old API
# serving, so its upgrade check asked an API that didn't know the new approval types. Now upgrade and api-rollout wait for the API's
# rollout, then require every ready API pod to report the run's commit at /health/version, before the upgrade check. Against a stubbed
# server: the new API passes; the old one (an old commit, or a 404 from an API without /health/version) fails the run; and api-rollout
# stops before anything changes unless the API running is the expected image. No network, no server.
# shellcheck disable=SC2034,SC2329,SC2153 # the stubs and variables (IMAGE, ROLLOUT, VERSION from the scenario) are read by preview.sh's functions, sourced at run time
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
p=$repo/deploy/preview/preview.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# The order: the API check after the chart and before the counts and the upgrade check, in both actions.
# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; running_release; backup_now; os_policy; cluster; images; pull_secret; chart; api_serves_revision; upgrade_counts; upgrade_check; check_tls$' "$p" \
  || bad "upgrade doesn't check the API serving after the chart and before the upgrade check"
# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  api-rollout)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; api_rollout_from; backup_now; images; pull_secret; chart; api_serves_revision; upgrade_counts; upgrade_check; check_tls$' \
  || bad "api-rollout doesn't check what runs first, then the API serving before the upgrade check"
grep -q "fromJSON('\[.*\"api-rollout\"" "$repo/.github/workflows/preview.yml" || bad "api-rollout needs its confirm word"

sed -n '/^api_commits()/,/^}/p;/^api_reports()/,/^}/p;/^api_serves_revision()/,/^}/p;/^api_rollout_from()/,/^}/p;/^rollout_from_image=/p' "$p" > "$work/functions.sh"
for f in api_serves_revision api_rollout_from; do grep -q "^$f()" "$work/functions.sh" || bad "$f not found in preview.sh"; done
new=1111111111111111111111111111111111111111
old=ca1bf2ba3ce755991a14df2fdd671caf473ddcc8

run() { # function, then the scenario: ROLLOUT ok|fail, VERSION <commit>|404|none, IMAGE <imageID>
  (
    set -euo pipefail
    revision=$new
    fail() { echo "FAILED: $*"; exit 1; }
    sleep() { :; }
    show_running() { echo "running: shown"; }
    read_release() { release_name=da130c1; echo "release: read"; }
    migrations_match() { echo "migrations: V0162"; }
    counts() { echo "parties 30"; }
    on_server() {
      case "$*" in
        *"rollout status deploy/insys-api"*) [ "$ROLLOUT" = ok ] ;;
        *"ready==true"*) [ "$VERSION" = none ] || echo "10.42.0.7 " ;;
        *"/health/version"*) case "$VERSION" in 404) printf ' HTTP 404' ;; *) printf '{"commit":"%s"} HTTP 200' "$VERSION" ;; esac ;;
        *imageID*) echo "docker.io/library/insys-api@$IMAGE " ;;
        *) echo "unexpected: $*" >&2; return 1 ;;
      esac
    }
    # shellcheck disable=SC1091 # extracted at run time
    . "$work/functions.sh"
    "$1"
  ) 2>&1
}
expect() { # name, pass|fail, function, then the scenario's settings; the output must also hold the last argument's text when given
  local name=$1 want=$2 fn=$3 out status=0; shift 3
  out=$(env "$@" bash -c "$(declare -f run); $(declare -p work new old); run $fn") || status=$?
  if { [ "$want" = pass ] && [ $status -eq 0 ]; } || { [ "$want" = fail ] && [ $status -ne 0 ]; }; then echo "PASS $name"; else bad "$name (status $status): $out"; fi
  printf '%s' "$out" > "$work/$name.out"
}
expected_image=sha256:26b0e94e06cdb6d60c8ccad0b3e3c14fe1d963598e7aca00b247ba4cef48be71
expect the-new-api-passes pass api_serves_revision ROLLOUT=ok VERSION=$new IMAGE=$expected_image
expect the-old-commit-fails fail api_serves_revision ROLLOUT=ok VERSION=$old IMAGE=$expected_image
if ! grep -q "isn't $new" "$work/the-old-commit-fails.out" || ! grep -q "$old" "$work/the-old-commit-fails.out"; then bad "the failure doesn't name what the API reported"; fi
expect an-api-without-health-version-fails fail api_serves_revision ROLLOUT=ok VERSION=404 IMAGE=$expected_image
grep -q '404' "$work/an-api-without-health-version-fails.out" || bad "the failure doesn't show the 404"
expect a-failed-rollout-fails fail api_serves_revision ROLLOUT=fail VERSION=$new IMAGE=$expected_image
expect no-ready-pod-fails fail api_serves_revision ROLLOUT=ok VERSION=none IMAGE=$expected_image
expect rollout-from-the-expected-image-passes pass api_rollout_from ROLLOUT=ok VERSION=$new IMAGE=$expected_image
expect rollout-from-another-image-stops fail api_rollout_from ROLLOUT=ok VERSION=$new IMAGE=sha256:0000000000000000000000000000000000000000000000000000000000000000
grep -q 'stopped before anything changed' "$work/rollout-from-another-image-stops.out" || bad "a different running image doesn't stop before anything changes"

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "the API serving: every case as expected"
