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
# Every Preview action (Ade, 28 November 2026): no value of insys-secrets, nor any other secret the script handles, appears in an action's
# output or its job summary, except as its own mask line. Each action of preview.sh runs for real against stubbed commands (ssh, hcloud,
# curl, docker, dotnet, age, node, sleep): every read of insys-secrets answers a sample value per key, as do OpenBao's init, Keycloak's
# token, the registry's bearer and the seed's account passwords. A stub answers what the script needs to carry on, so an action may still
# stop early on a stub's answer: the test prints how far each one got ("finished", or its last error) so the coverage can be read. No
# network, no server.
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
# shellcheck source=deploy/helm/tests/secret-output.sh disable=SC1091 # sourced at run time
. "$repo/deploy/helm/tests/secret-output.sh"
work=$(mktemp -d)
if [ -n "${KEEP:-}" ]; then echo "work: $work"; else trap 'rm -rf "$work"' EXIT; fi
bin=$work/bin
mkdir -p "$bin"

# The sample secrets: one per insys-secrets key, and the rest the script reads or makes. None is real.
keys="migrationConnection connectionTemplate rolePassword postgresPassword hashKey kmsToken objectStoreAccessKey objectStoreSecretKey keycloakAdminPassword"
for k in $keys; do printf 'sample-%s-Zq81x\n' "$k"; done > "$work/secrets"
printf '%s\n' sample-unseal-key-Zq81x sample-root-token-Zq81x sample-kms-token-Zq81x sample-keycloak-token-Zq81x sample-registry-bearer-Zq81x \
  sample-account-password-Zq81x sample-generated-password-Zq81x sample-hcloud-token-Zq81x sample-pull-token-Zq81x >> "$work/secrets"

cat > "$bin/ssh" <<'STUB'
#!/usr/bin/env bash
# The server: the remote command is the last argument; stdin is drained.
cmd="${*: -1}"
cat > /dev/null 2>&1 || true
for k in migrationConnection connectionTemplate rolePassword postgresPassword hashKey kmsToken objectStoreAccessKey objectStoreSecretKey keycloakAdminPassword; do
  case "$cmd" in
    # Only a read whose output comes back here: one piped on into a script on the server stays there, as on the real server.
    *"get secret insys-secrets -o jsonpath='{.data.$k}' | base64 -d") printf 'sample-%s-Zq81x' "$k"; exit 0 ;;
    *"get secret insys-secrets -o jsonpath='{.data.$k}'") printf 'sample-%s-Zq81x' "$k" | base64 -w0; exit 0 ;;
    *"get secret insys-secrets -o jsonpath='{.data.$k}'"*) exit 0 ;;
  esac
done
case "$cmd" in
  *"get secret insys-secrets -o json"*)
    printf '{"data":{'; first=1
    for k in migrationConnection connectionTemplate rolePassword postgresPassword hashKey kmsToken objectStoreAccessKey objectStoreSecretKey keycloakAdminPassword; do
      [ $first = 1 ] || printf ','; first=0; printf '"%s":"%s"' "$k" "$(printf 'sample-%s-Zq81x' "$k" | base64 -w0)"
    done; printf '}}\n' ;;
  *"openbao.sh init"*) echo '{"keys_base64":["sample-unseal-key-Zq81x"],"root_token":"sample-root-token-Zq81x"}' ;;
  *"openbao.sh configure"*) echo "sample-kms-token-Zq81x" ;;
  *"openbao.sh sealed"*) echo false ;;
  # The API's deployment, so reports-access gets past its environment check to the secret read and the seed.
  *"get deploy insys-api -o json"*) echo '{"spec":{"template":{"spec":{"containers":[{"name":"api","env":[{"name":"ASPNETCORE_ENVIRONMENT","value":"Preview"}]}]}}}}' ;;
  *) : ;;
esac
STUB
cat > "$bin/curl" <<'STUB'
#!/usr/bin/env bash
cat > /dev/null 2>&1 || true
case "$*" in
  *openid-connect/token*) echo '{"access_token":"sample-keycloak-token-Zq81x"}' ;;
  *"/token?scope="*) echo '{"token":"sample-registry-bearer-Zq81x"}' ;;
  *"/clients?clientId="*) echo '[{"id":"sample-client-id","redirectUris":[],"webOrigins":[]}]' ;;
  *"/clients/"*) echo '{"id":"sample-client-id","redirectUris":[],"webOrigins":[],"attributes":{}}' ;;
  *http_code*) printf 200 ;;
  *) echo '{}' ;;
esac
STUB
cat > "$bin/dotnet" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  build*) exit 0 ;;
  *--accounts\ true*) echo '{"accounts":[{"username":"sample01","password":"sample-account-password-Zq81x"}]}' ;;
  *--upgrade-check*) echo "upgrade-check: clear" ;;
  *--segregation-conflicts*) echo "segregation-conflicts: OFTZA: none" ;;
  *--reports-access\ true*) echo "reports-access: every report function and catalogue row is in force." ;;
  *--roles-prune\ true*) echo "roles-prune: rows ended 56, drafted by oftza-admin-1, approved by oftza-admin-2" ;;
  *--roles-sync\ true*) echo "roles-sync: every OFTZA role holds its template's functions; 0 held beyond the template, left as they are." ;;
  *--roles-diff\ true*) echo "roles-diff: OFTZA: 1 roles with a template, 0 functions to add, 0 held beyond the template (listed only, never removed); * privileged" ;;
  *--reports-menu\ true*) echo "reports-menu: AUDITOR: PASS: Reports in the menu yes; reports listed 9 of 9" ;;
  *) : ;;
esac
STUB
cat > "$bin/hcloud" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  *"primary-ip describe"*"format"*) echo 192.0.2.10 ;;
  *"-o json"*) echo '{"location":{"name":"fsn1"},"status":"running"}' ;;
  *) : ;;
esac
STUB
cat > "$bin/age" <<'STUB'
#!/usr/bin/env bash
out=/dev/null; while [ $# -gt 0 ]; do [ "$1" = -o ] && out=$2; shift; done
cat > "$out"
STUB
cat > "$bin/openssl" <<'STUB'
#!/usr/bin/env bash
# A generated password (theme_check's temporary user) is a secret too; nothing else is answered (no network).
case "$1" in rand) echo sample-generated-password-Zq81x ;; *) cat > /dev/null 2>&1 || true ;; esac
STUB
for c in docker node sleep ssh-keygen kubectl helm scp; do printf '#!/usr/bin/env bash\ncat >/dev/null 2>&1 || true\nexit 0\n' > "$bin/$c"; done
chmod +x "$bin"/*

actions=$(sed -n 's/^ *options: \[\(check, .*\)\]$/\1/p' "$repo/.github/workflows/preview.yml" | head -n 1 | tr -d ' ' | tr ',' ' ')
[ -n "$actions" ] || { echo "FAIL: no actions found in preview.yml"; exit 1; }
failures=0
for action in ${ONLY:-$actions}; do
  dir=$work/$action; mkdir -p "$dir"
  status=finished
  ( cd "$repo" && env -i PATH="$bin:$PATH" HOME="$dir" RUNNER_TEMP="$dir" RUNNER_IP=192.0.2.20 GITHUB_STEP_SUMMARY="$dir/summary" GITHUB_RUN_ID=1 \
      HCLOUD_TOKEN=sample-hcloud-token-Zq81x PREVIEW_SSH_KEY=sample-ssh-key PREVIEW_CONSOLE_PULL_TOKEN=sample-pull-token-Zq81x \
      PREVIEW_DOMAIN=preview.example PREVIEW_AGE_RECIPIENT=age1sample PREVIEW_ACME=production PREVIEW_LOCATION=fsn1 PREVIEW_SERVER_TYPE=cx33 \
      timeout 60 bash deploy/preview/preview.sh "$action" 198.51.100.7 < /dev/null ) > "$dir/out" 2>&1 || status="stopped (exit $?): $(grep -v '^::add-mask::' "$dir/out" | grep -m1 '::error::' | cut -c1-140 || true)"
  touch "$dir/summary"
  mapfile -t values < "$work/secrets"
  if ! only_masks "$dir/out" "${values[@]}" 2>"$dir/leak" || ! only_masks "$dir/summary" "${values[@]}" 2>>"$dir/leak"; then
    echo "FAIL $action: a secret outside its mask line"; sed 's/^/  /' "$dir/leak"; failures=$((failures + 1))
  else
    echo "PASS $action: $status"
  fi
done
[ "$failures" -eq 0 ] || { echo "$failures action(s) printed a secret"; exit 1; }
echo "every action: no secret outside its mask line"
