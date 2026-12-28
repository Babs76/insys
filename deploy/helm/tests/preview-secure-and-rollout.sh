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
# The Preview's secure-and-rollout action (Ade, 28 November 2026): keycloak-admin-signins, rotate-keycloak-admin, then the API restart, under
# one approval. Each step runs only if the one before passed, each result goes to the run summary, and a stop changes nothing more. Against
# stubbed steps (the sign-in check through its real function, with the server's verdict stubbed): a clean pass, and a stop at each step.
# shellcheck disable=SC2034,SC2329 # the stubs and variables are read by preview.sh's functions, sourced at run time
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
p=$repo/deploy/preview/preview.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  secure-and-rollout)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; secure_and_rollout$' || bad "the action does more than secure_and_rollout"
grep -q "fromJSON('\[.*\"secure-and-rollout\"" "$repo/.github/workflows/preview.yml" || bad "secure-and-rollout needs its confirm word"
grep -q '^api_restart() { api_rollout_from; backup_now; images; pull_secret; chart; api_serves_revision; upgrade_counts; }$' "$p" \
  || bad "the restart isn't api-rollout's steps up to the counts, with the API check"
sed -n '/^chain_step()/,/^}/p;/^api_restart()/p;/^secure_and_rollout()/,/^}/p;/^admin_signins()/,/^}/p;/^signins_since=/p' "$p" > "$work/functions.sh"
for f in chain_step api_restart secure_and_rollout admin_signins; do grep -q "^$f()" "$work/functions.sh" || bad "$f not found in preview.sh"; done

run() { # name; FAIL_AT names the stub that fails, VERDICT the sign-in check's exit (0 clear, 3 not INSYS's)
  local d=$work/$1; mkdir -p "$d"; : > "$d/calls"; : > "$d/summary"
  (
    set -euo pipefail
    here=$repo/deploy/preview revision=1111111111111111111111111111111111111111
    GITHUB_STEP_SUMMARY=$d/summary
    fail() { echo "FAILED: $*"; exit 1; }
    summary() { printf '%s\n' "$*" >> "$GITHUB_STEP_SUMMARY"; }
    on_server() { case "$*" in *"| /root/insys-check/admin-signins.sh "*) echo "VERDICT: stubbed"; return "${VERDICT:-0}" ;; *) cat > /dev/null; return 0 ;; esac; }
    for f in rotate_keycloak_admin api_rollout_from backup_now images pull_secret chart api_serves_revision upgrade_counts; do
      eval "$f() { echo $f >> '$d/calls'; [ \"\${FAIL_AT:-}\" != $f ] || return 1; }"
    done
    # shellcheck disable=SC1091 # extracted at run time
    . "$work/functions.sh"
    secure_and_rollout
  ) > "$d/out" 2>&1 < /dev/null
}
expect() { # name, ok|stopped, the steps that ran (space-separated), settings...
  local name=$1 want=$2 ran=$3 got=ok; shift 3
  env "$@" bash -c "$(declare -f run); $(declare -p work repo); run $name" || got=stopped
  [ "$got" = "$want" ] || bad "$name: $got, not $want: $(tail -n 3 "$work/$name/out")"
  [ "$(tr '\n' ' ' < "$work/$name/calls" | sed 's/ $//')" = "$ran" ] || bad "$name ran: $(tr '\n' ' ' < "$work/$name/calls"), not: $ran"
}
all="rotate_keycloak_admin api_rollout_from backup_now images pull_secret chart api_serves_revision upgrade_counts"
expect a-clean-pass ok "$all" VERDICT=0
grep -c '^\*\*Step [123], .*: passed\.\*\*$' "$work/a-clean-pass/summary" | grep -qx 3 || bad "a clean pass doesn't record three passed steps: $(cat "$work/a-clean-pass/summary")"
grep -q '^All three steps passed' "$work/a-clean-pass/summary" || bad "a clean pass has no closing line"

expect someone-else-signed-in stopped "" VERDICT=3
grep -q "isn't INSYS's own runs" "$work/someone-else-signed-in/out" || bad "a foreign sign-in isn't named as the reason"
if ! grep -q '^\*\*Step 1, .*: failed\*\*' "$work/someone-else-signed-in/summary" || ! grep -q '^Step 2: not run\.$' "$work/someone-else-signed-in/summary" \
  || ! grep -q '^Step 3: not run\.$' "$work/someone-else-signed-in/summary"; then bad "step 1's stop isn't in the summary with steps 2 and 3 not run"; fi
expect the-sign-in-read-fails stopped "" VERDICT=1
expect the-rotation-fails stopped "rotate_keycloak_admin" VERDICT=0 FAIL_AT=rotate_keycloak_admin
if ! grep -q '^\*\*Step 2, .*: failed\*\*' "$work/the-rotation-fails/summary" || ! grep -q '^Step 3: not run\.$' "$work/the-rotation-fails/summary"; then bad "step 2's stop isn't in the summary"; fi
expect the-api-running-is-unexpected stopped "rotate_keycloak_admin api_rollout_from" VERDICT=0 FAIL_AT=api_rollout_from
expect the-chart-fails stopped "rotate_keycloak_admin api_rollout_from backup_now images pull_secret chart" VERDICT=0 FAIL_AT=chart
expect the-restart-cant-be-confirmed stopped "rotate_keycloak_admin api_rollout_from backup_now images pull_secret chart api_serves_revision" VERDICT=0 FAIL_AT=api_serves_revision
grep -q '^\*\*Step 3, .*: failed\*\*' "$work/the-restart-cant-be-confirmed/summary" || bad "step 3's stop isn't in the summary"
! grep -q '^All three steps passed' "$work/the-restart-cant-be-confirmed/summary" || bad "a stopped run says all three passed"

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "secure-and-rollout: every case as expected"
