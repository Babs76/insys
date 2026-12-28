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
# The Preview's keycloak-admin-signins action (Ade, 28 November 2026): read only. The action does nothing but admin_signins; its server
# script, deploy/keycloak/admin-signins.sh, makes GET requests only (the one POST is the token grant), takes the password on stdin, and
# prints no secret. Run against stubbed kubectl and curl. No network, no server, no Keycloak.
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
p=$repo/deploy/preview/preview.sh
s=$repo/deploy/keycloak/admin-signins.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  keycloak-admin-signins)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; admin_signins$' || bad "the action does more than admin_signins"
grep -q "fromJSON('\[.*\"keycloak-admin-signins\"" "$repo/.github/workflows/preview.yml" || bad "keycloak-admin-signins needs its confirm word"
sed -n '/^admin_signins()/,/^}/p' "$p" | grep -qE 'kubectl (apply|delete|patch|set|create|exec [^|]*-- (sh|bash))|helm (upgrade|install|rollback|uninstall)' \
  && bad "admin_signins changes something on the server"
sed -n '/^admin_signins()/,/^}/p' "$p" | grep -q "default_transaction_read_only=on" || bad "admin_signins' SQL isn't read only"
# The server script: curl with no method but the token's POST (-d), and no -X at all.
# shellcheck disable=SC2016 # patterns over the script's text, as written
grep -nE 'curl ' "$s" | grep -vE 'curl -s -o /dev/null "http://127\.0\.0\.1:\$port/realms/master"|grant_type=password|curl -sS --fail-with-body -H @<' > "$work/curls" || true
if [ -s "$work/curls" ] || grep -qE -- '-X |--request|--data-binary|-T ' "$s"; then bad "admin-signins.sh sends something other than GET: $(cat "$work/curls")"; fi
grep -q 'IFS= read -r password' "$s" || bad "admin-signins.sh doesn't take the password on stdin"

# A run against stubs: Keycloak answers as the admin API would; the password must not appear in the output.
bin=$work/bin; mkdir -p "$bin"
cat > "$bin/kubectl" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  port-forward*) sleep 30 ;;
  "get pods"*) echo 2026-11-24T07:56:46Z ;;
  logs*) [ "${SCENARIO:-}" != failed-sign-in ] || echo '2026-11-28 10:40:01,000 WARN  [org.keycloak.events] type="LOGIN_ERROR", realmId="master", realmName="master", clientId="security-admin-console", userId="null", ipAddress="203.0.113.9", error="invalid_user_credentials", username="admin"' ;;
esac
STUB
cat > "$bin/curl" <<'STUB'
#!/usr/bin/env bash
url="${*: -1}"
case "$url" in
  */protocol/openid-connect/token) cat > /dev/null; echo '{"access_token":"sample-token-Zq81x"}' ;;
  */admin/realms/master) echo '{"eventsEnabled":false,"adminEventsEnabled":false}' ;;
  */realms/master) : ;;
  *"/users?username=admin&exact=true") echo '[{"id":"u1","enabled":true,"createdTimestamp":1763970000000,"requiredActions":[]}]' ;;
  */users/u1/credentials) echo '[{"type":"password","createdDate":1763970000000}]' ;;
  *"/users?max=500"*) echo '[{"username":"admin","createdTimestamp":1763970000000}]' ;;
  */users/u1/sessions)
    if [ "${SCENARIO:-}" = foreign-session ]; then echo '[{"start":1764325200000,"lastAccess":1764325260000,"ipAddress":"127.0.0.1","clients":{"c":"admin-cli"}},{"start":1764325300000,"lastAccess":1764325400000,"ipAddress":"198.51.100.4","clients":{"c":"security-admin-console"}}]'
    else echo '[{"start":1764325200000,"lastAccess":1764325260000,"ipAddress":"127.0.0.1","clients":{"c":"admin-cli"}}]'; fi ;;
  *) echo "unexpected: $url" >&2; exit 22 ;;
esac
STUB
chmod +x "$bin"/*
password=sample-admin-password-Zq81x
scenario() { # name; prints the exit status
  local status=0
  printf '%s\n' "$password" | SCENARIO=$1 PATH="$bin:$PATH" bash "$s" insys 2026-11-28T10:19:00Z > "$work/$1.out" 2>&1 || status=$?
  echo "$status"
}
[ "$(scenario clean)" = 0 ] || bad "a clean account didn't pass: $(tail -n 3 "$work/clean.out")"
grep -q '^VERDICT: clear' "$work/clean.out" || bad "a clean account has no clear verdict"
grep -q 'login events stored false' "$work/clean.out" || bad "it doesn't say whether the master realm stores login events"
grep -q 'Credentials created since 2026-11-28T10:19:00Z: 0' "$work/clean.out" || bad "it doesn't count the credentials created since the leak"
grep -q '127.0.0.1 admin-cli' "$work/clean.out" || bad "it doesn't list the admin's sessions"
[ "$(scenario foreign-session)" = 3 ] || bad "a session from another address didn't stop it (exit 3)"
grep -q "^VERDICT: not INSYS's: 1 session(s) not from INSYS's runs" "$work/foreign-session.out" || bad "the foreign session isn't named in the verdict"
[ "$(scenario failed-sign-in)" = 3 ] || bad "a failed sign-in in Keycloak's log didn't stop it (exit 3)"
grep -q 'LOGIN_ERROR.*203.0.113.9' "$work/failed-sign-in.out" || bad "it doesn't show the failed login from the pod's log"
grep -q "^VERDICT: not INSYS's: 1 failed sign-in(s)" "$work/failed-sign-in.out" || bad "the failed sign-in isn't named in the verdict"
for n in clean foreign-session failed-sign-in; do only_masks "$work/$n.out" "$password" sample-token-Zq81x || bad "$n printed the password or the token"; done

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "keycloak-admin-signins: every check as expected"
