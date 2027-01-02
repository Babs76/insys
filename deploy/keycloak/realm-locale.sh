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
# The realm's languages and the console's locale claim (French plan step 1, Ade, 2 December 2026), on a realm that already exists: the chart's
# realm import never touches one, so this sets what the realm file says, through the admin API on a port-forward. From the realm file:
#   - internationalizationEnabled, supportedLocales and defaultLocale (en, fr and pt, en by default; pt for NFR-022);
#   - the client scope console-locale (the locale claim in the ID token only, never the access token), made if missing; one that differs
#     from the file is reported and left alone, never changed;
#   - console-locale as a default scope of each client the file gives it to (the four console clients), and of no other.
# Nothing else changes: no user, client setting, theme, mapper of another scope or the access token's claims. Idempotent: a second run
# changes nothing. Everything is read back. The master admin's password comes in on stdin, never on a command line or in a log.
#
#   realm-locale.sh <release> <realm> <realm-file>      prints PASS per setting, or FAIL and exits non-zero
set -euo pipefail
release=${1:?the release name}
realm=${2:?the realm}
file=${3:?the realm file}
port=${KEYCLOAK_LOCAL_PORT:-18093}
scope_name=console-locale
IFS= read -r password || [ -n "$password" ]
kubectl port-forward "svc/$release-keycloak" "$port:8080" >/dev/null 2>&1 &
forward=$!
trap 'kill $forward 2>/dev/null || true' EXIT
for _ in $(seq 1 30); do curl -s -o /dev/null "http://127.0.0.1:$port/realms/master" && break; sleep 1; done
token=$(printf '%s' "$password" | curl -sS --fail-with-body -d grant_type=password -d client_id=admin-cli -d username=admin \
  --data-urlencode "password@-" "http://127.0.0.1:$port/realms/master/protocol/openid-connect/token" | jq -r .access_token)
unset password
kc() { # method, path under the realm; the body, if any, on stdin. The token goes in a header file, not on the command line.
  curl -sS --fail-with-body -X "$1" -H @<(printf 'Authorization: Bearer %s\n' "$token") -H 'Content-Type: application/json' \
    ${3:+--data-binary @-} "http://127.0.0.1:$port/admin/realms/$realm$2"
}
fail() { echo "FAIL  $*" >&2; exit 1; }
languages() { jq -c '{internationalizationEnabled: (.internationalizationEnabled // false), supportedLocales: (.supportedLocales // [] | sort), defaultLocale: (.defaultLocale // null)}'; }
# A scope as compared: its protocol and its mappers' kind and settings, without the ids Keycloak gives them.
shape() { jq -S -c '{protocol, mappers: ([.protocolMappers[]? | {name, protocolMapper, config}] | sort_by(.name))}'; }

wanted=$(languages < "$file")
[ "$(jq -r .internationalizationEnabled <<<"$wanted")" = true ] || fail "the realm file doesn't enable internationalisation"
if [ "$(kc GET "" | languages)" = "$wanted" ]; then
  echo "PASS  languages: already $wanted"
else
  echo "  languages before: $(kc GET "" | languages)"
  kc PUT "" body <<<"$wanted" >/dev/null
  [ "$(kc GET "" | languages)" = "$wanted" ] || fail "languages: after the change the realm reads $(kc GET "" | languages)"
  echo "PASS  languages: now $wanted"
fi

scope=$(jq -c --arg n "$scope_name" '.clientScopes[] | select(.name == $n)' "$file")
[ -n "$scope" ] || fail "the realm file has no client scope $scope_name"
find_scope() { kc GET /client-scopes | jq -r --arg n "$scope_name" '.[] | select(.name == $n) | .id'; }
id=$(find_scope)
if [ -z "$id" ]; then
  kc POST /client-scopes body <<<"$scope" >/dev/null
  id=$(find_scope)
  [ -n "$id" ] || fail "$scope_name: made, but not found after"
  echo "  $scope_name: made"
fi
[ "$(kc GET "/client-scopes/$id" | shape)" = "$(shape <<<"$scope")" ] \
  || fail "$scope_name differs from the realm file's, and is left as it is: $(kc GET "/client-scopes/$id" | shape)"
echo "PASS  $scope_name: as the realm file has it, $(shape <<<"$scope")"

expected=$(jq -c --arg n "$scope_name" '[.clients[] | select(.defaultClientScopes // [] | index($n)) | .clientId] | sort' "$file")
for client in $(jq -r '.[]' <<<"$expected"); do
  cid=$(kc GET "/clients?clientId=$client" | jq -r '.[0].id // empty')
  [ -n "$cid" ] || fail "the realm has no client $client"
  if kc GET "/clients/$cid/default-client-scopes" | jq -e --arg n "$scope_name" 'any(.[]; .name == $n)' >/dev/null; then
    echo "PASS  $client: already has $scope_name"
  else
    kc PUT "/clients/$cid/default-client-scopes/$id" >/dev/null
    kc GET "/clients/$cid/default-client-scopes" | jq -e --arg n "$scope_name" 'any(.[]; .name == $n)' >/dev/null || fail "$client: $scope_name not kept"
    echo "PASS  $client: now has $scope_name"
  fi
done
holders=$(for cid in $(kc GET /clients | jq -r '.[].id'); do
  if kc GET "/clients/$cid/default-client-scopes" | jq -e --arg n "$scope_name" 'any(.[]; .name == $n)' >/dev/null; then kc GET "/clients/$cid" | jq -r .clientId; fi
done | jq -Rsc 'split("\n") | map(select(length > 0)) | sort')
[ "$holders" = "$expected" ] || fail "$scope_name is a default scope of $holders, not only $expected"
echo "PASS  $scope_name is a default scope of $expected and no other client"
