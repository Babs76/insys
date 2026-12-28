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
[ "$(sed -n 's/^upgrade_steps() { \(.*\); }$/\1/p' "$p")" = "running_release; upgrade_after_release" ] || bad "upgrade_steps isn't the release check, then the upgrade"
[ "running_release; $(sed -n 's/^upgrade_after_release() { \(.*\); }$/\1/p' "$p")" = "$want" ] || bad "step 1's upgrade isn't the upgrade action's steps ($want)"
grep -q '^theme_exit() { theme_unwind; close_ssh; }$' "$p" || bad "keycloak-theme's exit isn't the unwind, then closing SSH"
sed -n '/^chain_step()/,/^}/p;/^upgrade_after_release()/p;/^upgrade_steps()/p;/^undeployed_paths=/p;/^deployed_anyway=/p;/^deploys_the_same()/,/^}/p;/^upgrade_or_checks()/,/^}/p;/^theme_step()/p;/^french_upgrade()/,/^}/p' "$p" > "$work/functions.sh"
for f in chain_step upgrade_after_release upgrade_steps deploys_the_same upgrade_or_checks theme_step french_upgrade; do grep -q "^$f()" "$work/functions.sh" || bad "$f not found in preview.sh"; done

steps1="running_release backup_now os_policy cluster images pull_secret chart api_serves_revision upgrade_counts upgrade_check check_tls"
checks1="running_release upgrade_counts upgrade_check check_tls"   # step 1 when the Preview already runs what it would deploy
# A small real repository for step 1's comparison: base; docs (base plus docs, the CI workflow and the chart's tests only); built (base
# plus a change under src/); chart (base plus a change to the chart's values); and one commit for each file under deploy/preview/ and for
# the Preview's workflow, each changing only that file, as each feeds the deployment.
fake=$work/repo
mkdir -p "$fake/src" "$fake/docs" "$fake/.github/workflows" "$fake/deploy/preview" "$fake/deploy/helm/insys" "$fake/deploy/helm/tests"
g() { git -C "$fake" -c user.name=t -c user.email=t@example.invalid -c commit.gpgsign=false "$@"; }
g init -q
previews="deploy/preview/values.yaml deploy/preview/backup.yaml deploy/preview/traefik.yaml deploy/preview/preview.sh deploy/preview/check-traefik.sh .github/workflows/preview.yml"
for f in src/a.cs docs/a.md .github/workflows/ci.yml deploy/helm/insys/values.yaml deploy/helm/tests/t.sh $previews; do echo 1 > "$fake/$f"; done
g add -A && g commit -qm base && base=$(g rev-parse HEAD)
for f in docs/a.md .github/workflows/ci.yml deploy/helm/tests/t.sh; do echo 2 > "$fake/$f"; done
g add -A && g commit -qm docs && docs=$(g rev-parse HEAD)
g checkout -q "$base"; echo 2 > "$fake/src/a.cs"; g add -A && g commit -qm built && built=$(g rev-parse HEAD)
g checkout -q "$base"; echo 2 > "$fake/deploy/helm/insys/values.yaml"; g add -A && g commit -qm chart && chart=$(g rev-parse HEAD)
declare -A only=()
for f in $previews; do g checkout -q "$base"; echo 2 > "$fake/$f"; g add -A && g commit -qm "$f" && only[$f]=$(g rev-parse HEAD); done
run() { # name; FAIL_AT names the stub that fails
  local d=$work/$1; mkdir -p "$d/theme"; : > "$d/calls"; : > "$d/summary"; echo 2222222 > "$d/theme/insys.commit"
  (
    set -euo pipefail
    here=$fake/deploy/preview revision=${REV:-$built} theme_files=$d/theme
    GITHUB_STEP_SUMMARY=$d/summary
    fail() { echo "FAILED: $*"; exit 1; }
    summary() { printf '%s\n' "$*" >> "$GITHUB_STEP_SUMMARY"; }
    for f in $steps1 keycloak_theme theme_unwind close_ssh french_oftza verify; do
      eval "$f() { echo $f >> '$d/calls'; [ \"\${FAIL_AT:-}\" != $f ] || return 1; }"
    done
    # shellcheck disable=SC1091 # extracted at run time
    . "$work/functions.sh"
    eval "running_release() { echo running_release >> '$d/calls'; release_commit=\${RUNNING:-$base}; release_name=\${release_commit:0:7}; [ \"\${FAIL_AT:-}\" != running_release ] || return 1; }"
    french_upgrade
  ) > "$d/out" 2>&1 < /dev/null
}
expect() { # name, ok|stopped, the steps that ran (space-separated), settings...
  local name=$1 want=$2 ran=$3 got=ok; shift 3
  env "$@" bash -c "$(declare -f run); $(declare -p work repo steps1 checks1 fake base docs built chart previews only); run $name" || got=stopped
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

# Step 1 again (Ade, 3 December 2026): the Preview already runs what it would deploy, so the upgrade is skipped and only its read-only checks
# run; a commit that differs in what is built or in the chart is upgraded as before.
expect the-preview-already-runs-the-target ok "$checks1 keycloak_theme theme_unwind french_oftza verify" "RUNNING=$built" "REV=$built"
grep -q '^The upgrade is skipped: the Preview runs ' "$work/the-preview-already-runs-the-target/out" || bad "a skipped upgrade doesn't say so"
expect only-docs-workflows-and-scripts-differ ok "$checks1 keycloak_theme theme_unwind french_oftza verify" "RUNNING=$base" "REV=$docs"
grep -q "they differ only in docs, the chart's tests and workflows other than the Preview's" "$work/only-docs-workflows-and-scripts-differ/out" || bad "a skip over a docs-only difference doesn't say why"
expect the-built-code-differs ok "$steps1 keycloak_theme theme_unwind french_oftza verify" "RUNNING=$base" "REV=$built"
expect the-chart-differs ok "$steps1 keycloak_theme theme_unwind french_oftza verify" "RUNNING=$base" "REV=$chart"
# Each file under deploy/preview/, and the Preview's workflow, feeds the deployment: a change to it alone means the upgrade runs.
for f in $previews; do
  expect "only-$f-differs" ok "$steps1 keycloak_theme theme_unwind french_oftza verify" "RUNNING=$base" "REV=${only[$f]}"
done
expect a-skipped-upgrades-check-fails stopped "running_release upgrade_counts upgrade_check" "RUNNING=$built" "REV=$built" FAIL_AT=upgrade_check
expect the-release-check-fails-before-any-skip stopped "running_release" "RUNNING=$built" "REV=$built" FAIL_AT=running_release

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "french-upgrade: every case as expected"
