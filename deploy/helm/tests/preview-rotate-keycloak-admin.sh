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
# The Preview's rotate-keycloak-admin action (Ade, 28 November 2026), against a stateful stub of Keycloak and of insys-secrets: on success
# Keycloak and the Secret hold the same new password, admin's sessions are ended, and no value is printed; when the new password doesn't sign
# in, or the Secret doesn't take it, the old one is back on both. No network, no server, no Keycloak.
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
p=$repo/deploy/preview/preview.sh
s=$repo/deploy/keycloak/admin-rotate.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  rotate-keycloak-admin)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; rotate_keycloak_admin$' || bad "the action does more than rotate_keycloak_admin"
grep -q "fromJSON('\[.*\"rotate-keycloak-admin\"" "$repo/.github/workflows/preview.yml" || bad "rotate-keycloak-admin needs its confirm word"
sed -n '/^rotate_keycloak_admin()/,/^}/p' "$p" | grep -qE 'helm |kubectl (apply|delete|set|rollout)|seed|encrypt' && bad "rotate_keycloak_admin does more than the password"
# shellcheck disable=SC2016 # a pattern over the script's text
grep -qE 'echo [^|]*\$(new|old)\b|printf [^|]*\$(new|old)[^|]*$' "$s" && bad "admin-rotate.sh prints a password"

bin=$work/bin; mkdir -p "$bin"
# State: kc (Keycloak's password), secret (insys-secrets' value), sessions, and the scenario's FAULT.
cat > "$bin/curl" <<'STUB'
#!/usr/bin/env bash
state=$STATE; url="${*: -1}"
case "$url" in
  */protocol/openid-connect/token)
    pw=$(cat)
    if [ "$pw" = "$(cat "$state/kc")" ] && { [ "${FAULT:-}" != new-sign-in ] || [ "$pw" = "$(cat "$state/first")" ]; }; then echo '{"access_token":"sample-token-Zq81x"}'; else echo '{"error":"invalid_grant"}'; fi ;;
  */realms/master) : ;;
  *"/users?username=admin&exact=true") echo '[{"id":"u1"}]' ;;
  */users/u1/reset-password) jq -j .value > "$state/kc"; echo "reset" >> "$state/log" ;;
  */users/u1/sessions) echo '[{"id":"s1"},{"id":"s2"}]' ;;
  */users/u1/logout) echo "logout" >> "$state/log" ;;
  *) echo "unexpected: $url" >&2; exit 22 ;;
esac
STUB
cat > "$bin/kubectl" <<'STUB'
#!/usr/bin/env bash
state=$STATE
case "$*" in
  port-forward*) sleep 30 ;;
  "patch secret insys-secrets"*) v=$(jq -r .stringData.keycloakAdminPassword); [ "${FAULT:-}" = secret ] && [ "$v" != "$(cat "$state/first")" ] && exit 1; printf '%s' "$v" > "$state/secret" ;;
  "get secret insys-secrets -o jsonpath={.data.keycloakAdminPassword}") base64 -w0 < "$state/secret" ;;
  *) echo "unexpected kubectl $*" >&2; exit 1 ;;
esac
STUB
chmod +x "$bin"/*

scenario() { # name, fault; prints the outcome
  local d=$work/$1; mkdir -p "$d"
  printf '%s' sample-old-password-Zq81x | tee "$d/kc" "$d/secret" > "$d/first"
  : > "$d/log"
  if printf '%s\n' sample-old-password-Zq81x | STATE=$d FAULT=$2 PATH="$bin:$PATH" bash "$s" insys > "$d/out" 2>&1; then echo ok; else echo fail; fi
}
[ "$(scenario rotates "")" = ok ] || bad "a rotation failed: $(cat "$work/rotates/out")"
d=$work/rotates
[ "$(cat "$d/kc")" = "$(cat "$d/secret")" ] || bad "Keycloak and insys-secrets don't hold the same password"
[ "$(cat "$d/kc")" != sample-old-password-Zq81x ] || bad "the password didn't change"
[ "$(wc -c < "$d/kc")" -eq 40 ] || bad "the new password isn't 40 characters"
grep -qx logout "$d/log" || bad "admin's sessions weren't ended"
only_masks "$d/out" "$(cat "$d/kc")" sample-old-password-Zq81x sample-token-Zq81x || bad "a password or token is in the output"
[ "$(grep -c '^PASS' "$d/out")" = 6 ] || bad "not six steps passed: $(cat "$d/out")"

[ "$(scenario new-does-not-sign-in new-sign-in)" = fail ] || bad "a new password that doesn't sign in passed"
d=$work/new-does-not-sign-in
if [ "$(cat "$d/kc")" != sample-old-password-Zq81x ] || [ "$(cat "$d/secret")" != sample-old-password-Zq81x ]; then bad "after a failed sign-in the old password isn't back on both"; fi
grep -q 'FAIL  3.' "$d/out" || bad "the failed step isn't named"

[ "$(scenario secret-refuses secret)" = fail ] || bad "a Secret that refused the new password passed"
d=$work/secret-refuses
if [ "$(cat "$d/kc")" != sample-old-password-Zq81x ] || [ "$(cat "$d/secret")" != sample-old-password-Zq81x ]; then bad "after the Secret refused, the old password isn't back on both"; fi
if ! grep -q 'The old password is set back on Keycloak' "$d/out" || ! grep -q 'insys-secrets holds the old password' "$d/out"; then bad "it doesn't say what was set back: $(cat "$d/out")"; fi
for n in rotates new-does-not-sign-in secret-refuses; do only_masks "$work/$n/out" "$(cat "$work/$n/kc")" sample-old-password-Zq81x sample-token-Zq81x || bad "$n printed a secret"; done

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "rotate-keycloak-admin: every case as expected"
