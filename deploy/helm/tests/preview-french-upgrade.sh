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
# The Preview's french-upgrade action (Ade, 2 December 2026): upgrade, keycloak-theme, french-oftza, then verify, under one approval. Each step
# runs only if the one before passed, each result goes to the run summary, and a stop changes nothing more. Against stubbed steps: a clean
# pass, and a stop at each step; a failed theme check is unwound in its own step without closing SSH.
# shellcheck disable=SC2034,SC2329 # the stubs and variables are read by preview.sh's functions, sourced at run time
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
p=$repo/deploy/preview/preview.sh
w=$repo/.github/workflows/preview.yml
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A2 '^  french-upgrade)' "$p" | sed -n '2,3p' | tr '\n' '|' | grep -qx '    theme_in_checkout|    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; french_upgrade|' \
  || bad "the action isn't the theme's preflight, then SSH and french_upgrade"
grep -q "fromJSON('\[.*\"french-upgrade\"" "$w" || bad "french-upgrade needs its confirm word"
grep -q 'options: \[.* french-upgrade,' "$w" || bad "french-upgrade isn't one of the workflow's actions"
grep -q "if: .*inputs.action == 'french-upgrade'" "$w" || bad "french-upgrade's theme check has no browser"
# Step 1 is upgrade's own steps, exactly as the upgrade action runs them after SSH.
# shellcheck disable=SC2016 # the line of preview.sh, as written
want=$(grep -A1 '^  upgrade)' "$p" | sed -n 2p | sed 's/^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; //')
[ "$(sed -n 's/^upgrade_steps() { \(.*\); }$/\1/p' "$p")" = "$want" ] || bad "step 1 isn't the upgrade action's steps ($want)"
grep -q '^theme_exit() { theme_unwind; close_ssh; }$' "$p" || bad "keycloak-theme's exit isn't the unwind, then closing SSH"
sed -n '/^chain_step()/,/^}/p;/^upgrade_steps()/p;/^theme_step()/p;/^french_upgrade()/,/^}/p' "$p" > "$work/functions.sh"
for f in chain_step upgrade_steps theme_step french_upgrade; do grep -q "^$f()" "$work/functions.sh" || bad "$f not found in preview.sh"; done

steps1="running_release backup_now os_policy cluster images pull_secret chart api_serves_revision upgrade_counts upgrade_check check_tls"
run() { # name; FAIL_AT names the stub that fails
  local d=$work/$1; mkdir -p "$d/theme"; : > "$d/calls"; : > "$d/summary"; echo 2222222 > "$d/theme/insys.commit"
  (
    set -euo pipefail
    revision=1111111111111111111111111111111111111111 theme_files=$d/theme
    GITHUB_STEP_SUMMARY=$d/summary
    fail() { echo "FAILED: $*"; exit 1; }
    summary() { printf '%s\n' "$*" >> "$GITHUB_STEP_SUMMARY"; }
    for f in $steps1 keycloak_theme theme_unwind close_ssh french_oftza verify; do
      eval "$f() { echo $f >> '$d/calls'; [ \"\${FAIL_AT:-}\" != $f ] || return 1; }"
    done
    # shellcheck disable=SC1091 # extracted at run time
    . "$work/functions.sh"
    french_upgrade
  ) > "$d/out" 2>&1 < /dev/null
}
expect() { # name, ok|stopped, the steps that ran (space-separated), settings...
  local name=$1 want=$2 ran=$3 got=ok; shift 3
  env "$@" bash -c "$(declare -f run); $(declare -p work repo steps1); run $name" || got=stopped
  [ "$got" = "$want" ] || bad "$name: $got, not $want: $(tail -n 3 "$work/$name/out")"
  [ "$(tr '\n' ' ' < "$work/$name/calls" | sed 's/ $//')" = "$ran" ] || bad "$name ran: $(tr '\n' ' ' < "$work/$name/calls"), not: $ran"
}
expect a-clean-pass ok "$steps1 keycloak_theme theme_unwind french_oftza verify"
grep -c '^\*\*Step [1234], .*: passed\.\*\*$' "$work/a-clean-pass/summary" | grep -qx 4 || bad "a clean pass doesn't record four passed steps: $(cat "$work/a-clean-pass/summary")"
grep -q '^All four steps passed' "$work/a-clean-pass/summary" || bad "a clean pass has no closing line"
grep -q '^== Step 4 of 4: verify' "$work/a-clean-pass/out" || bad "the steps aren't numbered of four"
grep -q "the console's commit 2222222" "$work/a-clean-pass/summary" || bad "the theme's commit isn't named"

expect the-release-isnt-the-expected-one stopped "running_release" FAIL_AT=running_release
if ! grep -q '^\*\*Step 1, .*: failed\*\*' "$work/the-release-isnt-the-expected-one/summary" \
  || [ "$(grep -c '^Step [234]: not run\.$' "$work/the-release-isnt-the-expected-one/summary")" != 3 ]; then bad "step 1's stop isn't in the summary with steps 2 to 4 not run"; fi
expect the-chart-fails stopped "running_release backup_now os_policy cluster images pull_secret chart" FAIL_AT=chart
expect the-upgrade-check-lists-a-type stopped "${steps1% check_tls}" FAIL_AT=upgrade_check
expect the-theme-check-fails stopped "$steps1 keycloak_theme theme_unwind" FAIL_AT=keycloak_theme
if ! grep -q '^\*\*Step 2, .*: failed\*\*' "$work/the-theme-check-fails/summary" || [ "$(grep -c '^Step [34]: not run\.$' "$work/the-theme-check-fails/summary")" != 2 ]; then
  bad "step 2's stop isn't in the summary with steps 3 and 4 not run"
fi
expect french-oftza-refuses stopped "$steps1 keycloak_theme theme_unwind french_oftza" FAIL_AT=french_oftza
grep -q '^Step 4: not run\.$' "$work/french-oftza-refuses/summary" || bad "step 3's stop doesn't say step 4 didn't run"
expect verify-finds-a-fault stopped "$steps1 keycloak_theme theme_unwind french_oftza verify" FAIL_AT=verify
grep -q '^\*\*Step 4, .*: failed\*\*' "$work/verify-finds-a-fault/summary" || bad "step 4's stop isn't in the summary"
! grep -q '^All four steps passed' "$work/verify-finds-a-fault/summary" || bad "a stopped run says all four passed"
! grep -q close_ssh "$work"/*/calls || bad "a step closed SSH before the run's end"

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "french-upgrade: every case as expected"
