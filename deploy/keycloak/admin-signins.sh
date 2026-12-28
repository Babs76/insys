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
# Read only (Ade, 28 November 2026, after verify run 46111295910 printed the master realm admin's password): who signed in as the master
# realm's admin since a time, and what changed on that account, through the admin API on a port-forward. GET requests only. The admin's
# password comes in on stdin, never on a command line or in a log; it prints no secret, only times, types, addresses, clients and counts.
#
#   admin-signins.sh <release> <since, UTC, yyyy-mm-ddThh:mm:ssZ>
#
# It ends with a verdict (Ade, 28 November 2026): "VERDICT: clear", or "VERDICT: not INSYS's: <what>" and exit 3, when admin has a session
# or a stored login event from anywhere but INSYS's own runs (127.0.0.1, the port-forward, with client admin-cli), or Keycloak's log shows a
# failed sign-in to the master realm since the time (INSYS's runs sign in with the password they hold, so they don't fail).
#
# What Keycloak keeps: login events only if the master realm stores events (eventsEnabled, off by default), and admin events only if
# adminEventsEnabled; this says which. Its jboss-logging listener logs failed logins (WARN) whether or not events are stored, so the pod's
# log since the time is read too, while the pod has run since then. Current sessions show their start, last access and address. This
# check's own sign-in comes from 127.0.0.1 (the port-forward), at the time it prints.
set -euo pipefail
release=${1:?the release name}
since=${2:?the time to read from, UTC}
port=${KEYCLOAK_LOCAL_PORT:-18089}
IFS= read -r password || [ -n "$password" ]
date -u -d "$since" >/dev/null 2>&1 || { echo "since isn't a time: $since" >&2; exit 1; }
since_ms=$(( $(date -u -d "$since" +%s) * 1000 ))

kubectl port-forward "svc/$release-keycloak" "$port:8080" >/dev/null 2>&1 &
forward=$!
trap 'kill $forward 2>/dev/null || true' EXIT
for _ in $(seq 1 30); do curl -s -o /dev/null "http://127.0.0.1:$port/realms/master" && break; sleep 1; done
echo "This check signs in as admin from 127.0.0.1 (the port-forward) at $(date -u +%Y-%m-%dT%H:%M:%SZ)."
token=$(printf '%s' "$password" | curl -sS --fail-with-body -d grant_type=password -d client_id=admin-cli -d username=admin \
  --data-urlencode "password@-" "http://127.0.0.1:$port/realms/master/protocol/openid-connect/token" | jq -r .access_token)
unset password
get() { # path under /admin/realms/master, GET only; the token in a header from a process substitution
  curl -sS --fail-with-body -H @<(printf 'Authorization: Bearer %s\n' "$token") "http://127.0.0.1:$port/admin/realms/master$1"
}
ms() { if [ "${1:-null}" = null ]; then echo unknown; else date -u -d "@$(( $1 / 1000 ))" +%Y-%m-%dT%H:%M:%SZ; fi; }

realm=$(get "")
echo "Master realm: login events stored $(jq -r '.eventsEnabled // false' <<<"$realm") (kept $(jq -r '.eventsExpiration // "forever"' <<<"$realm") s), admin events stored $(jq -r '.adminEventsEnabled // false' <<<"$realm")."

admin=$(get "/users?username=admin&exact=true" | jq -c '.[0] // empty')
[ -n "$admin" ] || { echo "No user admin in the master realm." >&2; exit 1; }
id=$(jq -r .id <<<"$admin")
echo "admin: enabled $(jq -r .enabled <<<"$admin"), created $(ms "$(jq -r .createdTimestamp <<<"$admin")"), required actions $(jq -r '(.requiredActions // []) | if length == 0 then "none" else join(", ") end' <<<"$admin")."
echo "admin's credentials (type, created): $(get "/users/$id/credentials" | jq -r 'map("\(.type) \(if .createdDate then (.createdDate / 1000 | floor | todate) else "unknown" end)") | join("; ")')."
changed=$(get "/users/$id/credentials" | jq --argjson s "$since_ms" '[.[] | select((.createdDate // 0) >= $s)] | length')
echo "Credentials created since $since: $changed."
echo "Master realm users created since $since: $(get "/users?max=500&briefRepresentation=true" | jq -r --argjson s "$since_ms" '[.[] | select((.createdTimestamp // 0) >= $s) | .username] | if length == 0 then "none" else join(", ") end')."

echo "admin's sessions now (start, last access, address, clients):"
sessions=$(get "/users/$id/sessions")
jq -r '.[] | "  \(.start / 1000 | floor | todate) \(.lastAccess / 1000 | floor | todate) \(.ipAddress) \((.clients // {}) | [.[]] | join(","))"' <<<"$sessions"
foreign=()
others=$(jq '[.[] | select(.ipAddress != "127.0.0.1" or ((.clients // {}) | [.[]] | any(. != "admin-cli")))] | length' <<<"$sessions")
[ "$others" -eq 0 ] || foreign+=("$others session(s) not from INSYS's runs")

if [ "$(jq -r '.eventsEnabled // false' <<<"$realm")" = true ]; then
  echo "admin's stored login events since $since (time, type, address, client, error):"
  events=$(get "/events?user=$id&dateFrom=${since%%T*}&max=500")
  jq -r --argjson s "$since_ms" '.[] | select(.time >= $s) | "  \(.time / 1000 | floor | todate) \(.type) \(.ipAddress) \(.clientId // "-") \(.error // "-")"' <<<"$events"
  others=$(jq --argjson s "$since_ms" '[.[] | select(.time >= $s and (.ipAddress != "127.0.0.1" or (.clientId // "") != "admin-cli" or .error != null))] | length' <<<"$events")
  [ "$others" -eq 0 ] || foreign+=("$others stored login event(s) not from INSYS's runs")
else
  echo "No stored login events to read: the master realm doesn't store them."
fi

started=$(kubectl get pods -l app.kubernetes.io/name=keycloak -o jsonpath='{.items[0].status.startTime}')
echo "Keycloak's pod started $started; its log since $since, master realm sign-in events only, as logged:"
failed=$(kubectl logs deploy/"$release"-keycloak --since-time="$since" 2>/dev/null | grep -E 'realmId="?master|realmName="?master' \
  | grep -E 'type="?(LOGIN|LOGIN_ERROR|CODE_TO_TOKEN|UPDATE_PASSWORD|UPDATE_CREDENTIAL|UPDATE_TOTP|REMOVE_CREDENTIAL|CLIENT_LOGIN)' | cut -c1-300 | head -n 200 || true)
[ -z "$failed" ] || while IFS= read -r line; do echo "  $line"; done <<<"$failed"
logged=$(grep -c 'type="\?LOGIN_ERROR' <<<"$failed" || true)
[ "${logged:-0}" -eq 0 ] || foreign+=("$logged failed sign-in(s) in Keycloak's log")
echo "(Failed logins are logged at WARN by default; a successful one only at DEBUG, so a success shows here only as a session or stored event.)"
if [ "${#foreign[@]}" -eq 0 ]; then
  echo "VERDICT: clear: no session, stored sign-in or failed sign-in of admin since $since but INSYS's own"
else
  echo "VERDICT: not INSYS's: $(IFS=';'; echo "${foreign[*]}")"
  exit 3
fi
