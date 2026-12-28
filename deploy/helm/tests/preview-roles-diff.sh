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
# The Preview's roles-diff action (Ade, 29 November 2026), against stubbed commands: read only. It runs only the seed's --roles-diff (no write mode,
# no database session), with the admin password in the environment (never on a command line), prints the seed's lines and its total in the
# summary, fails when the read fails, and prints no secret outside its mask. No network, no server.
# shellcheck disable=SC2034,SC2329,SC2016,SC2001 # stubs read by preview.sh's functions; patterns over its text, as written
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
p="$repo/deploy/preview/preview.sh"
w="$repo/.github/workflows/preview.yml"
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

grep -A1 '^  roles-diff)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; roles_diff$' || bad "the action does more than open SSH and roles_diff"
grep -q "fromJSON('\[.*\"roles-diff\"" "$w" || bad "roles-diff needs its confirm word"
grep -q 'options: \[.* roles-diff,' "$w" || bad "roles-diff isn't one of the workflow's actions"
fn=$(sed -n '/^roles_diff()/,/^}/p' "$p")
grep -q -- '--roles-diff true' <<<"$fn" || bad "roles-diff doesn't run the seed's --roles-diff"
grep -qE -- '--reports-access|--accounts|psql|kubectl exec|kubectl (apply|set|patch|delete)' <<<"$fn" && bad "roles-diff does more than read"
grep -q 'var readOnly = upgradeCheck || segregationRead || reportsMenu || rolesDiff;' "$repo/tools/Insys.Seed/Program.cs" \
  || bad "the seed's roles-diff isn't read only (impersonation, no write)"

sed -n '/^roles_diff()/,/^}/p;/^mask() *{/p' "$p" > "$tmp/functions.sh"
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
admin_sample=sample-admin-password-not-a-secret-9Wd

run() { # the seed's exit status
  (
    set -euo pipefail
    seed_status=$1 operator_tenant=x
    fail() { echo "FAILED: $*"; exit 1; }
    summary() { echo "SUMMARY: $*"; }
    exec 9>&1
    tunnel() { :; }
    on_server() { case "$*" in *keycloakAdminPassword*) echo "$admin_sample" ;; *) : ;; esac; }
    dotnet() {
      case "$1" in build) return 0 ;; esac
      { echo "ARGS $*"; echo "ENV ${INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD:-none}"; } >> "$tmp/calls"
      if [ "$seed_status" = 0 ]; then
        echo "roles-diff: DATA_PROTECTION_OFFICER: lacks 1 (PARTY_DECIDE_MATCH); holds 0 its template no longer has"
        echo "roles-diff: OFTZA: 2 roles with a template, 1 functions to add, 0 held beyond the template (listed only, never removed); * privileged"
      else echo "roles-diff: unread: GET /api/v1/identity/role-templates: 403" >&2; fi
      return "$seed_status"
    }
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/functions.sh"
    roles_diff
  ) 2>&1
}
expect() { # name, pass or fail, what the output must say, seed status
  local name=$1 want=$2 says=$3 out status=0; shift 3
  rm -f "$tmp/calls"
  out=$(run "$@") || status=$?
  only_masks <(printf '%s\n' "$out") "$admin_sample" || { bad "$name printed Keycloak's admin password outside its mask"; return; }
  if [ -f "$tmp/calls" ] && grep '^ARGS ' "$tmp/calls" | grep -qF -- "$admin_sample"; then bad "$name put the admin password on the seed's command line"; return; fi
  if [ "$want" = pass ] && [ $status -eq 0 ] && grep -q -- "$says" <<<"$out"; then echo "PASS $name"; return; fi
  if [ "$want" = fail ] && [ $status -ne 0 ] && grep -q -- "$says" <<<"$out"; then echo "PASS $name"; return; fi
  bad "$name (status $status):"; sed 's/^/  /' <<<"$out"
}
expect a-read pass 'SUMMARY: \*\*roles-diff\*\* (read only): OFTZA: 2 roles with a template, 1 functions to add' 0
grep -q '^ARGS .*--roles-diff true ' "$tmp/calls" || bad "the seed wasn't run with --roles-diff"
grep -qx "ENV $admin_sample" "$tmp/calls" || bad "the seed didn't get the admin password in its environment"
expect an-unread-fails fail "roles-diff couldn't read OFTZA's roles (exit 3)" 3

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "roles-diff: every case as expected"
