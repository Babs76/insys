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
# The Preview's keycloak-locale action (French plan step 1, Ade, 2 December 2026): it runs only deploy/keycloak/realm-locale.sh, on the
# server, with the chart's realm file and the master admin's password on stdin; it needs its confirm word; and the script writes only the
# realm's three language settings, the console-locale scope and the four console clients' default scopes. The script itself is proved
# against a real Keycloak by deploy/helm/tests/keycloak-locale.sh; no value of insys-secrets in its output by preview-every-action-secrets.sh.
# shellcheck disable=SC2016 # patterns over the scripts' text, as written
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
p=$repo/deploy/preview/preview.sh
s=$repo/deploy/keycloak/realm-locale.sh
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

# shellcheck disable=SC2016 # the lines of preview.sh, as written
grep -A1 '^  keycloak-locale)' "$p" | grep -q '^    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; keycloak_locale$' || bad "the action does more than keycloak_locale"
grep -q "fromJSON('\[.*\"keycloak-locale\"" "$repo/.github/workflows/preview.yml" || bad "keycloak-locale needs its confirm word"
grep -q 'options: \[.*keycloak-locale' "$repo/.github/workflows/preview.yml" || bad "keycloak-locale isn't offered"
body=$(sed -n '/^keycloak_locale()/,/^}/p' "$p")
grep -q "base64 -d | /root/insys-check/realm-locale.sh insys insys /root/insys-check/insys-realm.json" <<<"$body" || bad "keycloak_locale doesn't run realm-locale.sh on insys with the realm file, the password on stdin"
grep -q '< "$here/../helm/insys/files/insys-realm.json"' <<<"$body" || bad "keycloak_locale doesn't send the chart's realm file"
[ "$(grep -c 'on_server' <<<"$body")" = 3 ] || bad "keycloak_locale runs more on the server than copying the script and the file, and running it"
# Every write the script makes: the realm's languages, the scope's creation, a client's default scope.
writes=$(grep -oE 'kc (PUT|POST|DELETE) [^ ]+' "$s" | sort -u | tr '\n' ' ')
[ "$writes" = 'kc POST /client-scopes kc PUT "" kc PUT "/clients/$cid/default-client-scopes/$id" ' ] || bad "realm-locale.sh writes more than it should: $writes"
grep -q 'kc PUT "" body <<<"$wanted"' "$s" || bad "the realm PUT sends more than the three language settings"
grep -q "^languages() { jq -c '{internationalizationEnabled: (.internationalizationEnabled // false), supportedLocales: (.supportedLocales // \[\] | sort), defaultLocale: (.defaultLocale // null)}'; }$" "$s" \
  || bad "the language settings aren't exactly internationalizationEnabled, supportedLocales and defaultLocale"

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "keycloak-locale: every case as expected"
