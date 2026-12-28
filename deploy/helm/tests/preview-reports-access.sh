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
# The Preview's verify action (deploy/preview/preview.sh: verify; Ade, 28 November 2026), against a stubbed server, web and seed tool: it only
# The Preview's reports-access action (Ade, 29 November 2026), against stubbed commands: it runs the seed's --reports-access only when the API's
# deployment says its environment is Preview, passes that environment on, signs in through the tunnel with the admin password in the environment (never
# on a command line), stops on the seed's refusal (an approver's authority not in force), and prints no secret outside its mask. No network, no server.
# shellcheck disable=SC2034,SC2329,SC2016,SC2001 # stubs read by preview.sh's functions; patterns over its text, as written
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
p="$repo/deploy/preview/preview.sh"
w="$repo/.github/workflows/preview.yml"
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  reports-access)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; reports_access$' || bad "the action does more than open SSH and reports_access"
grep -q "fromJSON('\[.*\"reports-access\"" "$w" || bad "reports-access needs its confirm word"
grep -q 'options: \[.* reports-access,' "$w" || bad "reports-access isn't one of the workflow's actions"
fn=$(sed -n '/^reports_access()/,/^}/p' "$p")
grep -q -- '--reports-access true --environment "$environment"' <<<"$fn" || bad "the seed isn't told the environment the deployment reported"
grep -qE 'psql|kubectl exec' <<<"$fn" && bad "reports-access reaches the database other than through the API"
grep -q -- '--platform-2' <<<"$fn" && bad "reports-access names a second platform user (it needs only one, and signs in by impersonation)"
if ! grep -q 'KeycloakSignIn.ModeFor(impersonate)' "$repo/tools/Insys.Seed/Program.cs" || ! grep -q 'var impersonate = readOnly || reportsAccess || frenchOftza || rolesSync || rolesPrune;' "$repo/tools/Insys.Seed/Program.cs"; then
  bad "the seed's reports-access doesn't sign in by impersonation (it would set passwords)"
fi

sed -n '/^reports_access()/,/^}/p;/^mask() *{/p' "$p" > "$tmp/functions.sh"
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
admin_sample=sample-admin-password-not-a-secret-4Rk

run() { # the deployment's environment, the seed's exit status
  (
    set -euo pipefail
    environment_value=$1 seed_status=$2 operator_tenant=x
    fail() { echo "FAILED: $*"; exit 1; }
    summary() { echo "SUMMARY: $*"; }
    exec 9>&1
    tunnel() { echo "TUNNEL" >> "$tmp/calls"; }
    on_server() {
      case "$*" in
        *"get deploy insys-api -o json"*) jq -n --arg e "$environment_value" '{spec: {template: {spec: {containers: [{name: "api", env: [{name: "ASPNETCORE_ENVIRONMENT", value: $e}]}]}}}}' ;;
        *keycloakAdminPassword*) echo "$admin_sample" ;;
        *) : ;;
      esac
    }
    dotnet() {
      case "$1" in build) return 0 ;; esac
      { echo "ARGS $*"; echo "ENV ${INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD:-none}"; } >> "$tmp/calls"
      case "$seed_status" in
        0) echo "reports-access: OFTZA: role functions to add 11; catalogue rows to add 9"; echo "reports-access: every report function and catalogue row is in force." ;;
        1) echo "reports-access: stopped before any change: COMPLIANCE_OFFICER has no STATIC_DATA_T2 authority in force (to approve the catalogue rows)." >&2 ;;
      esac
      return "$seed_status"
    }
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/functions.sh"
    reports_access
  ) 2>&1
}
expect() { # name, pass or fail, what the output must say, settings...
  local name=$1 want=$2 says=$3 out status=0; shift 3
  rm -f "$tmp/calls"
  out=$(run "$@") || status=$?
  only_masks <(printf '%s\n' "$out") "$admin_sample" || { bad "$name printed Keycloak's admin password outside its mask"; return; }
  if [ -f "$tmp/calls" ] && grep '^ARGS ' "$tmp/calls" | grep -qF -- "$admin_sample"; then bad "$name put the admin password on the seed's command line"; return; fi
  if [ "$want" = pass ] && [ $status -eq 0 ] && grep -q -- "$says" <<<"$out"; then echo "PASS $name"; return; fi
  if [ "$want" = fail ] && [ $status -ne 0 ] && grep -q -- "$says" <<<"$out"; then echo "PASS $name"; return; fi
  bad "$name (status $status):"; sed 's/^/  /' <<<"$out"
}
expect the-preview pass 'every report function and catalogue row is in force' Preview 0
grep -q '^ARGS .*--reports-access true --environment Preview ' "$tmp/calls" || bad "the seed wasn't run with the Preview's environment"
grep -qx "ENV $admin_sample" "$tmp/calls" || bad "the seed didn't get the admin password in its environment"
expect another-environment fail "the API's environment is 'Production', not Preview" Production 0
[ ! -f "$tmp/calls" ] || bad "another environment still opened the tunnel or ran the seed: $(cat "$tmp/calls")"
expect no-environment fail "the API's environment is '', not Preview" "" 0
[ ! -f "$tmp/calls" ] || bad "a deployment without an environment still ran the seed"
expect authority-not-in-force fail 'reports-access stopped (exit 1)' Preview 1
grep -q 'no STATIC_DATA_T2 authority in force' <<<"$(run Preview 1 || true)" || bad "the seed's reason for stopping isn't shown"

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "reports-access: every case as expected"
