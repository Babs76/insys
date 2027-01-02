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
# French plan step 1 (Ade, 2 December 2026): the realm offers en and fr (and pt, NFR-022), en by default, and the language chosen on the sign-in page reaches the
# console in the ID token only. Keycloak 26.7.5 (the chart's) runs with the committed realm file and theme, mounted as docker-compose.yml mounts
# them, and a throwaway user signs in through the sign-in form with PKCE, as insys-web does. Checked:
#   - with no choice, the page is English (the default unchanged);
#   - the page's language selector offers French, and choosing it (its kc_locale link) gives a French page, and Keycloak stores fr as the user's locale;
#   - the ID token carries locale fr; the access token carries no locale, only its existing claims (sub, tenant_id and Keycloak's own);
#   - after signing out, the next sign-in in the same browser starts in French; a new browser starts in English, or in French when the console sends ui_locales=fr;
#   - insys-seed, not a console client, gets no locale claim scope.
# Passwords are made here at random and never printed.
#
#   deploy/helm/tests/keycloak-locale.sh      prints PASS per check, or the first failure, and exits non-zero on it
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$here/../../.."
image=quay.io/keycloak/keycloak:26.7.5
port=${KEYCLOAK_LOCALE_PORT:-18095}
base="http://127.0.0.1:$port"
work=$(mktemp -d)
name="insys-locale-test-$$"
trap 'docker rm -f "$name" >/dev/null 2>&1 || true; rm -rf "$work"' EXIT
fail() { echo "FAIL  $*" >&2; exit 1; }
pass() { echo "PASS  $*"; }
secret() { head -c 24 /dev/urandom | base64 | tr -d '/+=' ; }
b64url() { tr '+/' '-_' | tr -d '=\n'; }
claims() { cut -d. -f2 | tr '_-' '/+' | awk '{ n = length($0) % 4; if (n == 2) $0 = $0 "=="; else if (n == 3) $0 = $0 "="; print }' | base64 -d; }

[ "$(jq -c '[.internationalizationEnabled, .supportedLocales, .defaultLocale]' "$root/deploy/keycloak/insys-realm.json")" = '[true,["en","fr","pt"],"en"]' ] \
  || fail "the realm file doesn't offer en, fr and pt with en the default"
cmp -s "$root/deploy/keycloak/insys-realm.json" "$root/deploy/helm/insys/files/insys-realm.json" || fail "the chart's realm file differs from deploy/keycloak's"
pass "the realm file offers en, fr and pt (NFR-022), en by default, and the chart's copy is the same"
[ "$(jq -c '[.clients[] | select(.defaultClientScopes // [] | index("console-locale")) | .clientId] | sort' "$root/deploy/keycloak/insys-realm.json")" \
  = '["broker-portal","insys-web","member-portal","provider-portal"]' ] || fail "console-locale isn't a default scope of exactly the four console clients"
[ "$(jq -c '.clientScopes[] | select(.name == "console-locale") | [.protocolMappers[] | [.config["claim.name"], .config["id.token.claim"], .config["access.token.claim"], .config["userinfo.token.claim"]]]' "$root/deploy/keycloak/insys-realm.json")" \
  = '[["locale","true","false","false"]]' ] || fail "console-locale's one mapper isn't locale in the ID token only"
pass "console-locale: one mapper, locale in the ID token only, a default scope of the four console clients and no other"

signin_checks() { # realm file to import, a step before the sign-ins, the case name
  admin_password=$(secret); dev_password=$(secret); user_password=$(secret)
  docker run -d --name "$name" -p "127.0.0.1:$port:8080" -e KC_BOOTSTRAP_ADMIN_USERNAME=admin -e KC_BOOTSTRAP_ADMIN_PASSWORD="$admin_password" \
    -e INSYS_DEV_ADMIN_PASSWORD="$dev_password" \
    -v "$1:/opt/keycloak/data/import/insys-realm.json:ro" \
    -v "$root/deploy/helm/insys/files/keycloak-theme/insys:/opt/keycloak/themes/insys:ro" \
    "$image" start-dev --import-realm >/dev/null
  for _ in $(seq 1 120); do curl -sf -o /dev/null "$base/realms/insys" && break; sleep 2; done
  curl -sf -o /dev/null "$base/realms/insys" || { docker logs "$name" 2>&1 | tail -30 >&2; fail "Keycloak didn't start with the realm"; }
  "$2"   # what to do to the realm before signing in

  token=$(printf '%s' "$admin_password" | curl -sS --fail-with-body -d grant_type=password -d client_id=admin-cli -d username=admin \
    --data-urlencode "password@-" "$base/realms/master/protocol/openid-connect/token" | jq -r .access_token)
  kc() { curl -sS --fail-with-body -X "$1" -H @<(printf 'Authorization: Bearer %s\n' "$token") -H 'Content-Type: application/json' \
    ${3:+--data-binary @-} "$base/admin/realms/insys$2"; }
  jq -nc '{username: "locale-check", email: "locale-check@example.com", emailVerified: true, firstName: "Locale", lastName: "Check", enabled: true,
    attributes: {tenant_id: ["00000000-0000-4000-8000-000000000001"]}}' | kc POST /users body >/dev/null
  user=$(kc GET "/users?username=locale-check&exact=true" | jq -r '.[0].id')
  jq -nc --arg p "$user_password" '{type: "password", value: $p, temporary: false}' | kc PUT "/users/$user/reset-password" body >/dev/null
  [ "$(kc GET "/users/$user" | jq -c '.attributes.locale // null')" = null ] || fail "the new user already has a locale"

  # One browser: a cookie jar. The sign-in page for insys-web with PKCE; extra query parameters as the console or the selector would send them.
  page() { # jar, extra query; prints the page
    curl -sS -c "$1" -b "$1" "$base/realms/insys/protocol/openid-connect/auth?client_id=insys-web&response_type=code&scope=openid&redirect_uri=http%3A%2F%2Flocalhost%3A5173%2Fcallback&code_challenge=$challenge&code_challenge_method=S256$2"
  }
  lang() { sed -n 's/.*<html[^>]* lang="\([a-z-]*\)".*/\1/p' | head -1; }
  verifier=$(secret)$(secret); challenge=$(printf '%s' "$verifier" | openssl dgst -sha256 -binary | base64 | b64url)

  [ "$(page "$work/$3-fresh" "" | lang)" = en ] || fail "with no choice the sign-in page isn't English"
  pass "$3: with no choice the sign-in page is English"

  jar="$work/$3-browser"
  # The page's language selector: each option's value is the page's own link with kc_locale, as the user's choice sends it.
  choice=$(page "$jar" "" | grep -oE 'value="[^"]*kc_locale=fr"' | head -1 | sed 's/^value="//;s/"$//;s/&amp;/\&/g')
  [ -n "$choice" ] || fail "the English sign-in page offers no French in its language selector"
  html=$(curl -sS -c "$jar" -b "$jar" "$base$choice")
  [ "$(lang <<<"$html")" = fr ] || fail "choosing French in the selector didn't give a French sign-in page"
  action=$(sed -n 's/.*id="kc-form-login"[^>]* action="\([^"]*\)".*/\1/p;s/.*action="\([^"]*\)"[^>]* id="kc-form-login".*/\1/p' <<<"$html" | head -1 | sed 's/&amp;/\&/g')
  [ -n "$action" ] || fail "no sign-in form on the French page"
  location=$(printf '%s' "$user_password" | curl -sS -o /dev/null -w '%{redirect_url}' -c "$jar" -b "$jar" --data-urlencode username=locale-check \
    --data-urlencode "password@-" "$action")
  code=$(sed -n 's/.*[?&]code=\([^&]*\).*/\1/p' <<<"$location")
  [ -n "$code" ] || fail "the sign-in didn't return to the console with a code"
  pass "$3: the selector offers French; choosing it gives a French sign-in page, and the sign-in returns a code"

  tokens=$(curl -sS --fail-with-body -d grant_type=authorization_code -d client_id=insys-web -d "code=$code" -d "code_verifier=$verifier" \
    -d redirect_uri=http://localhost:5173/callback "$base/realms/insys/protocol/openid-connect/token")
  [ "$(kc GET "/users/$user" | jq -c '.attributes.locale')" = '["fr"]' ] || fail "Keycloak didn't store fr as the user's locale"
  pass "$3: Keycloak stores the sign-in page's choice as the user's locale (fr)"
  [ "$(jq -r .id_token <<<"$tokens" | claims | jq -r .locale)" = fr ] || fail "the ID token has no locale fr"
  pass "$3: the ID token carries locale fr"
  access=$(jq -r .access_token <<<"$tokens" | claims)
  jq -e 'has("locale") | not' <<<"$access" >/dev/null || fail "the access token carries a locale"
  extra=$(jq -c 'keys - ["sub","tenant_id","aud","exp","iat","auth_time","jti","iss","typ","azp","sid","acr","scope","amr"]' <<<"$access")
  [ "$extra" = '[]' ] || fail "the access token carries claims beyond its existing ones: $extra"
  pass "$3: the access token carries no locale, and no claim beyond its existing ones"

  # Sign out as the console does (end session with the ID token), so the next sign-in shows the page again.
  status=$(curl -sS -o /dev/null -w '%{http_code}' -c "$jar" -b "$jar" --get --data-urlencode "id_token_hint=$(jq -r .id_token <<<"$tokens")" \
    -d client_id=insys-web --data-urlencode post_logout_redirect_uri=http://localhost:5173/ "$base/realms/insys/protocol/openid-connect/logout")
  [ "$status" = 302 ] || fail "signing out returned HTTP $status"
  [ "$(page "$jar" "" | lang)" = fr ] || fail "the next sign-in in the same browser doesn't start in French"
  pass "$3: after signing out, the next sign-in in the same browser starts in French"
  [ "$(page "$work/$3-new" "" | lang)" = en ] || fail "a new browser doesn't start in English"
  [ "$(page "$work/$3-hinted" "&ui_locales=fr" | lang)" = fr ] || fail "ui_locales=fr doesn't start the sign-in in French"
  pass "$3: a new browser starts in English, or in French when the console sends ui_locales=fr"
  docker rm -f "$name" >/dev/null
}

nothing() { :; }
signin_checks "$root/deploy/keycloak/insys-realm.json" nothing "the realm file"

# The Preview's realm as it is before this change: the same file without the languages, the scope and its four uses. realm-locale.sh, as the
# keycloak-locale action runs it on the server (the port-forward stubbed), sets them; a second run changes nothing.
jq 'del(.internationalizationEnabled, .supportedLocales, .defaultLocale) | .clientScopes |= map(select(.name != "console-locale"))
  | .clients |= map(if .defaultClientScopes then .defaultClientScopes -= ["console-locale"] else . end)' "$root/deploy/keycloak/insys-realm.json" > "$work/before.json"
mkdir -p "$work/bin"; printf '#!/usr/bin/env bash\nsleep 300\n' > "$work/bin/kubectl"; chmod +x "$work/bin/kubectl"
apply() { printf '%s' "$admin_password" | KEYCLOAK_LOCAL_PORT=$port PATH="$work/bin:$PATH" "$root/deploy/keycloak/realm-locale.sh" insys insys "$root/deploy/helm/insys/files/insys-realm.json"; }
locale_script() {
  local out
  out=$(apply) || fail "realm-locale.sh failed on the realm before the change: $out"
  grep -q '^PASS  languages: now ' <<<"$out" && grep -q '^  console-locale: made' <<<"$out" && [ "$(grep -c ': now has console-locale$' <<<"$out")" = 4 ] \
    || fail "realm-locale.sh didn't set the languages, make the scope and give it to the four clients: $out"
  out=$(apply) || fail "a second run of realm-locale.sh failed: $out"
  if grep -qE ': now |made' <<<"$out"; then fail "a second run of realm-locale.sh changed something: $out"; fi
  if grep -qF "$admin_password" <<<"$out"; then fail "realm-locale.sh printed the admin password"; fi
  pass "realm-locale.sh sets the languages, makes console-locale and gives it to the four console clients; a second run changes nothing"
}
signin_checks "$work/before.json" locale_script "the Preview's realm after realm-locale.sh"
