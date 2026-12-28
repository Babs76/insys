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
# The Preview's keycloak-events action (Ade, 28 November 2026; IAM-006, row 43), against a stateful stub of Keycloak's event configuration:
# master and insys end up storing sign-in and admin events with details for 90 days, every type; each realm's listeners are sent back as
# they were; a second run changes nothing; a read-back that differs fails; no password or token is printed. No network, no Keycloak.
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
p=$repo/deploy/preview/preview.sh
s=$repo/deploy/keycloak/realm-events.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  keycloak-events)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; keycloak_events$' || bad "the action does more than keycloak_events"
grep -q "fromJSON('\[.*\"keycloak-events\"" "$repo/.github/workflows/preview.yml" || bad "keycloak-events needs its confirm word"
sed -n '/^keycloak_events()/,/^}/p' "$p" | grep -q 'realm-events.sh insys master insys' || bad "keycloak_events doesn't set both master and insys"
# shellcheck disable=SC2016 # a pattern over the script's text
if ! grep -q 'kc PUT "$realm/events/config" body' "$s" || grep -qE 'kc (PUT|POST|DELETE) "\$realm"( |$)' "$s"; then bad "realm-events.sh writes more than each realm's event configuration"; fi

bin=$work/bin; mkdir -p "$bin"
cat > "$bin/kubectl" <<'STUB'
#!/usr/bin/env bash
case "$*" in port-forward*) sleep 30 ;; esac
STUB
cat > "$bin/curl" <<'STUB'
#!/usr/bin/env bash
url="${*: -1}"; method=GET
for a in "$@"; do [ "${prev:-}" = -X ] && method=$a; prev=$a; done
case "$url" in
  */protocol/openid-connect/token) cat > /dev/null; echo '{"access_token":"sample-token-Zq81x"}' ;;
  */realms/master) : ;;
  */admin/realms/*/events/config)
    realm=${url%/events/config}; realm=${realm##*/}; f=$STATE/$realm.json
    if [ ! -f "$f" ]; then
      if [ -n "${START:-}" ]; then cp "$START" "$f"
      else echo '{"eventsEnabled":false,"eventsListeners":["jboss-logging"],"enabledEventTypes":[],"adminEventsEnabled":false,"adminEventsDetailsEnabled":false}' > "$f"; fi
    fi
    if [ "$method" = PUT ]; then
      body=$(cat); echo "PUT $realm" >> "$STATE/log"
      # As Keycloak does (run 46218103408): an empty list of event types is read back as its full list.
      if [ -n "${START:-}" ] && jq -e '.enabledEventTypes == []' <<<"$body" >/dev/null; then body=$(jq -c --slurpfile s "$START" '.enabledEventTypes = $s[0].enabledEventTypes' <<<"$body"); fi
      [ "${FAULT:-}" = ignore ] || printf '%s' "$body" > "$f"
    else cat "$f"; fi ;;
  *) echo "unexpected: $method $url" >&2; exit 22 ;;
esac
STUB
chmod +x "$bin"/*
password=sample-admin-password-Zq81x
run() { # state directory, fault; prints the exit status
  local status=0
  printf '%s\n' "$password" | STATE=$1 FAULT=${2:-} START=${3:-} PATH="$bin:$PATH" bash "$s" insys master insys > "$1/out" 2>&1 || status=$?
  echo "$status"
}
d=$work/first; mkdir -p "$d"
[ "$(run "$d")" = 0 ] || bad "setting the events failed: $(cat "$d/out")"
for realm in master insys; do
  jq -e '.eventsEnabled == true and .adminEventsEnabled == true and .adminEventsDetailsEnabled == true and .eventsExpiration == 7776000 and .enabledEventTypes == []' "$d/$realm.json" >/dev/null \
    || bad "$realm doesn't store every event with details for 90 days: $(cat "$d/$realm.json")"
  jq -e '.eventsListeners == ["jboss-logging"]' "$d/$realm.json" >/dev/null || bad "$realm's listeners changed: $(cat "$d/$realm.json")"
done
[ "$(grep -c '^PUT ' "$d/log")" = 2 ] || bad "not one change per realm: $(cat "$d/log")"
if [ "$(run "$d")" != 0 ] || [ "$(grep -c '^PUT ' "$d/log")" != 2 ]; then bad "a second run changed something"; fi
grep -q 'already stores sign-in and admin events' "$d/out" || bad "a second run doesn't say the realms are already set"
d=$work/ignored; mkdir -p "$d"
[ "$(run "$d" ignore)" != 0 ] || bad "a change Keycloak didn't keep passed"
grep -q 'FAIL  master: after the change' "$d/out" || bad "the failed read-back isn't named"
# Keycloak's real configuration of master before run 46218103408: 103 event types, jboss-logging. The four settings change; the types and
# listeners come back as they were, and the read-back passes (it failed on the types in that run).
real=$repo/deploy/helm/tests/keycloak-events/master-before-run-46218103408.json
d=$work/real; mkdir -p "$d"
[ "$(run "$d" "" "$real")" = 0 ] || bad "Keycloak's real configuration failed: $(cat "$d/out")"
for realm in master insys; do
  jq -e '.eventsEnabled == true and .adminEventsEnabled == true and .adminEventsDetailsEnabled == true and .eventsExpiration == 7776000' "$d/$realm.json" >/dev/null \
    || bad "$realm (real configuration) doesn't store events with details for 90 days"
  [ "$(jq -c '.enabledEventTypes' "$d/$realm.json")" = "$(jq -c '.enabledEventTypes' "$real")" ] || bad "$realm's event types changed"
  jq -e '.eventsListeners == ["jboss-logging"]' "$d/$realm.json" >/dev/null || bad "$realm's listeners changed (real configuration)"
done
grep -q 'PASS  master: now stores .* event types unchanged (103)' "$d/out" || bad "master's pass doesn't name its 103 event types: $(cat "$d/out")"
if [ "$(run "$d" "" "$real")" != 0 ] || [ "$(grep -c '^PUT ' "$d/log")" != 2 ]; then bad "a second run on the real configuration changed something"; fi
for n in first ignored real; do only_masks "$work/$n/out" "$password" sample-token-Zq81x || bad "$n printed the password or token"; done

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "keycloak-events: every case as expected"
