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
# Sign-in and admin events stored in a realm (Ade, 28 November 2026; IAM-006, register row 43): login events, admin events with their
# details (what changed), the event types the realm records left as they are (Keycloak's full list unless changed), kept 90 days until the audit retention period (row 20) is decided. Through the admin API on a
# port-forward; the master admin's password comes in on stdin, never on a command line or in a log. It changes only those four settings,
# reads them back, and prints them; a realm already set is left alone. It prints no secret.
#
#   realm-events.sh <release> <realm>...
set -euo pipefail
release=${1:?the release name}; shift
[ $# -gt 0 ] || { echo "Name at least one realm." >&2; exit 1; }
port=${KEYCLOAK_LOCAL_PORT:-18091}
expiration=7776000   # 90 days, in seconds
IFS= read -r password || [ -n "$password" ]

kubectl port-forward "svc/$release-keycloak" "$port:8080" >/dev/null 2>&1 &
forward=$!
trap 'kill $forward 2>/dev/null || true' EXIT
for _ in $(seq 1 30); do curl -s -o /dev/null "http://127.0.0.1:$port/realms/master" && break; sleep 1; done
token=$(printf '%s' "$password" | curl -sS --fail-with-body -d grant_type=password -d client_id=admin-cli -d username=admin \
  --data-urlencode "password@-" "http://127.0.0.1:$port/realms/master/protocol/openid-connect/token" | jq -r .access_token)
unset password
kc() { # method, realm; the body, if any, on stdin. The token goes in a header file, not on the command line.
  curl -sS --fail-with-body -X "$1" -H @<(printf 'Authorization: Bearer %s\n' "$token") -H 'Content-Type: application/json' \
    ${3:+--data-binary @-} "http://127.0.0.1:$port/admin/realms/$2"
}
# The four settings this changes. The realm's event types are not among them: Keycloak reads an empty list back as its full list of types
# (keycloak-events run 46218103408 failed on master so, 29 November 2026), so they are sent back as they are and only checked unchanged.
settings() { jq -c '{eventsEnabled: (.eventsEnabled // false), eventsExpiration: (.eventsExpiration // null), adminEventsEnabled: (.adminEventsEnabled // false), adminEventsDetailsEnabled: (.adminEventsDetailsEnabled // false)}'; }
types() { jq -c '.enabledEventTypes // [] | sort'; }
wanted=$(jq -nc --argjson e "$expiration" '{eventsEnabled: true, eventsExpiration: $e, adminEventsEnabled: true, adminEventsDetailsEnabled: true}')

for realm in "$@"; do
  # The realm's whole event configuration, so its listeners (jboss-logging, which logs failed sign-ins) are sent back as they are.
  current=$(kc GET "$realm/events/config")
  if [ "$(settings <<<"$current")" = "$wanted" ]; then
    echo "PASS  $realm: already stores sign-in and admin events, with details, for 90 days."
    continue
  fi
  listeners=$(jq -c '.eventsListeners // []' <<<"$current")
  before_types=$(types <<<"$current")
  echo "  $realm before: $(settings <<<"$current"), listeners $listeners, $(jq length <<<"$before_types") event types"
  jq -c --argjson w "$wanted" '. + $w' <<<"$current" | kc PUT "$realm/events/config" body >/dev/null
  after=$(kc GET "$realm/events/config")
  [ "$(settings <<<"$after")" = "$wanted" ] || { echo "FAIL  $realm: after the change it reads $(settings <<<"$after")" >&2; exit 1; }
  [ "$(jq -c '.eventsListeners // []' <<<"$after")" = "$listeners" ] || { echo "FAIL  $realm: its event listeners changed" >&2; exit 1; }
  [ "$(types <<<"$after")" = "$before_types" ] || { echo "FAIL  $realm: its event types changed" >&2; exit 1; }
  echo "PASS  $realm: now stores sign-in and admin events, with details, for 90 days; listeners unchanged ($listeners); event types unchanged ($(jq length <<<"$before_types"))."
done
