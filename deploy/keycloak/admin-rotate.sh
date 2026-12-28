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
# The master realm admin's password, rotated on the server (Ade, 28 November 2026, after verify run 46111295910 printed it). The current
# password comes in on stdin (from insys-secrets); the new one is made here, on the server, and never leaves it: no value is printed, put
# on a command line or written to a file. In order:
#   1. sign in with the current password, and find the master realm's admin;
#   2. make a new password, and set it on admin (reset-password, not temporary);
#   3. sign in with the new one, to prove it;
#   4. end admin's other sessions (a session opened with the leaked password would outlive the change);
#   5. put the new one in insys-secrets' keycloakAdminPassword, and read it back to compare;
#   6. sign in again with what insys-secrets now holds.
# If 3 fails, the current password is set back. If 5 or 6 fails, the old password is set back on Keycloak and in insys-secrets, so the two
# match again; what it could and couldn't set back is said. It prints steps and PASS or FAIL only.
#
#   admin-rotate.sh <release>
set -euo pipefail
release=${1:?the release name}
port=${KEYCLOAK_LOCAL_PORT:-18090}
IFS= read -r old || [ -n "$old" ]
[ -n "$old" ] || { echo "FAIL  no current password on stdin" >&2; exit 1; }

kubectl port-forward "svc/$release-keycloak" "$port:8080" >/dev/null 2>&1 &
forward=$!
trap 'kill $forward 2>/dev/null || true' EXIT
for _ in $(seq 1 30); do curl -s -o /dev/null "http://127.0.0.1:$port/realms/master" && break; sleep 1; done
base=http://127.0.0.1:$port

token_for() { # password on stdin; prints the access token, or nothing
  curl -sS -d grant_type=password -d client_id=admin-cli -d username=admin --data-urlencode "password@-" "$base/realms/master/protocol/openid-connect/token" 2>/dev/null \
    | jq -r '.access_token // empty'
}
api() { # method, path under /admin/realms/master, token; a body, if any, on stdin
  curl -sS --fail-with-body -X "$1" -H @<(printf 'Authorization: Bearer %s\n' "$3") -H 'Content-Type: application/json' \
    ${4:+--data-binary @-} "$base/admin/realms/master$2"
}
set_password() { # user id, token; the password on stdin
  jq -Rc '{type: "password", value: ., temporary: false}' | api PUT "/users/$1/reset-password" "$2" body >/dev/null
}
secret_put() { # the password on stdin, into insys-secrets' keycloakAdminPassword
  jq -Rc '{stringData: {keycloakAdminPassword: .}}' | kubectl patch secret "$release-secrets" --type merge --patch-file /dev/stdin >/dev/null
}
secret_hash() { kubectl get secret "$release-secrets" -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | sha256sum | cut -d' ' -f1; }

token=$(printf '%s' "$old" | token_for)
[ -n "$token" ] || { echo "FAIL  1. signing in with the current password (insys-secrets'): nothing was changed" >&2; exit 1; }
id=$(api GET "/users?username=admin&exact=true" "$token" | jq -r '.[0].id // empty')
[ -n "$id" ] || { echo "FAIL  1. no user admin in the master realm: nothing was changed" >&2; exit 1; }
echo "PASS  1. signed in with the current password; found admin"

new=$(head -c 48 /dev/urandom | base64 | tr -d '/+=\n' | head -c 40)
[ "${#new}" -eq 40 ] || { echo "FAIL  2. couldn't make a new password: nothing was changed" >&2; exit 1; }
printf '%s' "$new" | set_password "$id" "$token" || { echo "FAIL  2. setting the new password on admin: nothing was changed" >&2; exit 1; }
echo "PASS  2. the new password is set on admin"

back_to_old() { # why. With the first sign-in's token while its session lasts (the new password may not sign in), else a new sign-in.
  local t
  if printf '%s' "$old" | set_password "$id" "$token" 2>/dev/null; then
    echo "  The old password is set back on Keycloak ($1)." >&2
    return 0
  fi
  t=$(printf '%s' "$new" | token_for)
  if [ -n "$t" ] && printf '%s' "$old" | set_password "$id" "$t"; then
    echo "  The old password is set back on Keycloak ($1)." >&2
  else
    echo "  The old password could NOT be set back on Keycloak ($1): Keycloak has the new one, which is only in this run's memory and is now lost; insys-secrets has the old one. Set it in Keycloak's admin console." >&2
  fi
}
newtoken=$(printf '%s' "$new" | token_for)
[ -n "$newtoken" ] || { echo "FAIL  3. signing in with the new password" >&2; back_to_old "the new one didn't sign in"; exit 1; }
echo "PASS  3. signed in with the new password"

sessions=$(api GET "/users/$id/sessions" "$newtoken" | jq 'length')
api POST "/users/$id/logout" "$newtoken" >/dev/null || { echo "FAIL  4. ending admin's sessions" >&2; back_to_old "the sessions couldn't be ended"; exit 1; }
echo "PASS  4. ended admin's $sessions session(s), this run's included"

if ! printf '%s' "$new" | secret_put || [ "$(secret_hash)" != "$(printf '%s' "$new" | sha256sum | cut -d' ' -f1)" ]; then
  echo "FAIL  5. putting the new password in insys-secrets" >&2
  back_to_old "insys-secrets didn't take the new one"
  printf '%s' "$old" | secret_put && [ "$(secret_hash)" = "$(printf '%s' "$old" | sha256sum | cut -d' ' -f1)" ] \
    && echo "  insys-secrets holds the old password." >&2 || echo "  insys-secrets' keycloakAdminPassword is in an unknown state: check it." >&2
  exit 1
fi
echo "PASS  5. insys-secrets' keycloakAdminPassword holds the new password (compared by hash)"

if [ -z "$(kubectl get secret "$release-secrets" -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | token_for)" ]; then
  echo "FAIL  6. signing in with what insys-secrets holds" >&2
  back_to_old "insys-secrets' value didn't sign in"
  printf '%s' "$old" | secret_put || true
  exit 1
fi
echo "PASS  6. signed in with what insys-secrets holds: later runs sign in"
unset old new token newtoken
