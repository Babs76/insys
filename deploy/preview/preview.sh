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
# The INSYS Preview's actions (docs/plans/insys-preview.md), run by .github/workflows/preview.yml on a GitHub runner:
#   check             what a first provision needs (Hetzner token, server type in the location, SSH key, age recipient, pull token),
#                     checked without creating anything; once the server exists, also whether OpenBao is sealed, over SSH opened for
#                     the runner only and closed at the end with any other SSH rule
#   provision         the server, its firewall and address, k3s, the images, the chart, OpenBao, the seed and the accounts
#   upgrade           the images and the chart at this ref; data and passwords stay. Then the upgrade check: the run fails if any existing tenant
#                     has an approval type no role holding the authority and the function can decide (Ade, 26 November 2026)
#   upgrade-check     read only: that check alone, against the version serving now
#   read-authority    read only: OFTZA's STATIC_DATA_T1 authority rows, DEMO_CHECKER's authority for the five new types and STATIC_DATA_T1,
#                     and the demo users' roles with the delegation table's functions, in a read-only session (Ade, 26 November 2026)
#   open-ssh <ip>     SSH from that address, until the next run closes it (for Ade to unseal OpenBao); check closes it soonest
#   diagnose          read only: what rebooted the server or restarted k3s (boots, package runs, needrestart, the journal, Hetzner's actions)
#   os-update         the server's packages updated, nothing restarted or rebooted; says what would need a restart or reboot
#   reboot            the server rebooted (the rebuild plan's 0A.2, each run approved by Ade), only after a backup taken today; then a check
#                     that it booted again, on which kernel, that k3s and the pods came back, and what OpenBao reports (sealed, as after any reboot)
#   rotate-ssh-key    PREVIEW_SSH_KEY_NEW put in place of PREVIEW_SSH_KEY: on the server, every other key removed; and in Hetzner
#   keycloak-theme    Keycloak only (BR-168): the console's login theme insys, as synced into the chart's files, mounted in the running
#                     Keycloak as the chart would and set on the realm; then a sign-in, two-factor setup and one-time code check as a
#                     temporary Keycloak-only user, removed at the end. If the check fails, the realm's previous login theme is set back at once
#   keycloak-theme-revert  Keycloak only: the realm's login theme set back to the one keycloak-theme recorded (or Keycloak's default), then the same check
#   reset             everything removed and made again from the seed, with new passwords and a new OpenBao
#   rotate-passwords  new passwords for the accounts
#   keycloak-admin-signins  read only: who signed in as the master realm's admin since verify run 46111295910 and what changed on the
#                     account (deploy/keycloak/admin-signins.sh), and which API is serving
#   rotate-keycloak-admin  the master realm admin's password only: made on the server, set on Keycloak and in insys-secrets, each proved
#                     by a sign-in, admin's other sessions ended; a failed step sets the old one back (deploy/keycloak/admin-rotate.sh)
#   api-rollout       the API built from this commit, onto a database already at the release's migrations: it stops first unless the
#                     API running is rollout_from_image; then backup, images, chart, the rollout and /health/version checked, counts,
#                     the upgrade check and the certificates (Ade, 28 November 2026)
#   secure-and-rollout  under one approval: keycloak-admin-signins, rotate-keycloak-admin, then the API restart onto this commit with its
#                     rollout and /health/version confirmed; each step only after the one before passed, each result in the summary
#   keycloak-events   Keycloak only: the master realm and insys store sign-in and admin events, with details, for 90 days (row 43)
#   french-oftza      the console's pinned image, then OFTZA in English and French only, English the default, and its report names in French, maker and checker (French plan step 5)
#   keycloak-locale   Keycloak only: the realm insys offers en, fr and pt (en by default), and the console clients' ID tokens carry the sign-in
#                     page's language (the console-locale scope), from the realm file; nothing else (French plan, Ade, 2 December 2026)
#   roles-sync        every function OFTZA's roles lack against their templates, the approved count only, drafted by one administrator and approved by
#                     the other; adds only; refuses unless the API's environment is Preview
#   roles-prune       DE-058: the data-subject request functions ended on the seven OFTZA roles holding them beyond their templates, the approved
#                     count only, drafted by one administrator and approved by the other; refuses unless the API's environment is Preview
#   roles-diff        read only: for each OFTZA role with a template, the functions its template holds now that it lacks, and those it holds beyond
#                     its template (listed only)
#   reports-access    OFTZA's report functions, report catalogue rows and new types' approval authority it lacks, through the API, a maker and a
#                     different checker for each; it refuses unless the API's environment is Preview, and stops before any change if an
#                     approver's authority isn't in force; the demo roles get the report functions, and the catalogue rows they're missing
#                     from are widened to them by a new version (Ade, 30 November 2026)
#   console-image     the console's image only (Ade, 25 and 28 November 2026): deploy/insys-console set to the digest pinned in the chart's values,
#                     with no Helm upgrade and no back-end image, chart, migration, seed, data, Keycloak or OpenBao change; it stops first if
#                     the pinned image doesn't resolve with the pull credentials; then the console check, and if that fails the previous image is set back
#   destroy           the server and its firewall; the address is kept, so the DNS records stay right
#
# Secrets: Hetzner's token and the SSH key come from the environment, set by Ade in GitHub. The server's own secrets are generated on the
# server's first provision and stay there. Passwords, OpenBao's unseal key and root token exist only in memory here, until encrypted to Ade's
# age key into $RUNNER_TEMP/preview-secrets.age; they are masked in the log and never on a command line or in a file in clear.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
action=${1:?an action}
: "${HCLOUD_TOKEN:?}" "${PREVIEW_DOMAIN:?}"
name=insys-preview
# No defaults: the reserved IPv4 is made in the location and can't move to another, so a provision without them stops (infrastructure).
location=${PREVIEW_LOCATION:-}
server_type=${PREVIEW_SERVER_TYPE:-}
k3s_version=${PREVIEW_K3S_VERSION:-v1.33.5+k3s1}
helm_version=v3.19.0
operator_tenant=0199f000-0000-7000-8000-000000000001
key="$RUNNER_TEMP/preview-ssh"
out="$RUNNER_TEMP/preview-secrets.age"

# A mask is a workflow command only on a line of its own in the step's output: printed into a captured result it lands mid-line, isn't
# a command, and prints the value (verify run 46111295910 printed Keycloak's admin password so, 28 November 2026). So mask writes to
# fd 9, the step's own output opened here before anything is captured, on a new line, whatever captures or pipes surround the call.
exec 9>&1
mask() { [ -n "${1:-}" ] || return 0; printf '\n::add-mask::%s\n' "$1" >&9; }
fail() { echo "::error::$*" >&2; exit 1; }
summary() { [ -z "${GITHUB_STEP_SUMMARY:-}" ] || printf '%s\n\n' "$*" >> "$GITHUB_STEP_SUMMARY"; }
# Let's Encrypt's service (Ade, 27 November 2026): PREVIEW_ACME is staging or production, from the run's acme input or the Environment's
# variable, and there is no default. Every run checks it before it touches anything: a staging default on a Preview with production
# certificates would switch Traefik's CA and empty acme.json (acme_ca), and leave the hosts without a trusted certificate.
acme_service() {
  case "${PREVIEW_ACME:-}" in
    staging | production) ;;
    "") fail "PREVIEW_ACME isn't set: set the Environment preview's variable PREVIEW_ACME to staging or production, or choose acme for this run" ;;
    *) fail "PREVIEW_ACME is '$PREVIEW_ACME': it must be staging or production" ;;
  esac
}
acme_service
# Which run initialised the server's OpenBao, and so whose encrypted file holds its unseal key: "<run id> <yyyy-mm-dd>", written by openbao().
openbao_run_note=/var/lib/rancher/k3s/server/insys-openbao-run

ssh_key() {
  : "${PREVIEW_SSH_KEY:?}"
  install -m 600 /dev/null "$key"
  printf '%s\n' "$PREVIEW_SSH_KEY" > "$key"
}

address() { hcloud primary-ip describe "$name" -o format='{{.IP}}'; }
on_server() { ssh -i "$key" -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile="$RUNNER_TEMP/known_hosts" -o ConnectTimeout=20 "root@$(address)" "$@"; }

# SSH is closed except during a run: only 443 is open.
close_ssh() {
  hcloud firewall describe "$name" >/dev/null 2>&1 || return 0
  printf '[{"direction":"in","protocol":"tcp","port":"443","source_ips":["0.0.0.0/0","::/0"],"description":"HTTPS"}]' > "$RUNNER_TEMP/rules.json"
  hcloud firewall replace-rules "$name" --rules-file "$RUNNER_TEMP/rules.json" >/dev/null
}

open_ssh() {
  hcloud firewall add-rule "$name" --direction in --protocol tcp --port 22 --source-ips "$1/32" --description "SSH for run ${GITHUB_RUN_ID:-local}" >/dev/null
}

infrastructure() {
  local ip_location
  [ -n "$location" ] && [ -n "$server_type" ] || fail "Set PREVIEW_LOCATION and PREVIEW_SERVER_TYPE in the Environment preview first: the reserved IPv4 can't move between locations."
  hcloud ssh-key describe "$name" >/dev/null 2>&1 || hcloud ssh-key create --name "$name" --public-key "$(ssh-keygen -y -f "$key")" >/dev/null
  hcloud primary-ip describe "$name" >/dev/null 2>&1 || hcloud primary-ip create --name "$name" --type ipv4 --location "$location" --auto-delete=false >/dev/null
  ip_location=$(hcloud primary-ip describe "$name" -o json | jq -r .location.name)   # location: Hetzner removed datacenter from Primary IPs, 1 July 2026
  [ "$ip_location" = "$location" ] || fail "The reserved IPv4 is in $ip_location, not $location, and can't move: set PREVIEW_LOCATION=$ip_location, or delete the address in Hetzner's console (and repoint the DNS records)."
  hcloud firewall describe "$name" >/dev/null 2>&1 || hcloud firewall create --name "$name" >/dev/null
  close_ssh
  if ! hcloud server describe "$name" >/dev/null 2>&1; then
    hcloud server create --name "$name" --type "$server_type" --image ubuntu-24.04 --location "$location" --ssh-key "$name" \
      --firewall "$name" --primary-ipv4 "$name" --without-ipv6 --enable-backup >/dev/null
  fi
  echo "The server's address is $(address). Point both A records at it: $PREVIEW_DOMAIN and id.$PREVIEW_DOMAIN."
}

wait_for_ssh() {
  for _ in $(seq 1 60); do on_server true 2>/dev/null && return 0; sleep 5; done
  fail "the server didn't answer on SSH"
}

# k3s with its bundled Traefik, which gets Let's Encrypt on 443; helm and jq for the steps run on the server.
# helm reads the cluster from k3s.yaml, given each time: unlike k3s's kubectl, it doesn't look there itself.
cluster() {
  local ca=https://acme-staging-v02.api.letsencrypt.org/directory
  [ "$PREVIEW_ACME" = production ] && ca=https://acme-v02.api.letsencrypt.org/directory
  on_server "command -v k3s >/dev/null || curl -sfL --retry 3 --retry-all-errors --retry-delay 5 https://get.k3s.io | INSTALL_K3S_VERSION='$k3s_version' sh -s - --write-kubeconfig-mode 600"
  on_server "command -v jq >/dev/null || (apt-get update -qq && apt-get install -y -qq jq >/dev/null)"
  on_server "command -v helm >/dev/null || (curl -sfL --retry 3 --retry-all-errors --retry-delay 5 https://get.helm.sh/helm-$helm_version-linux-amd64.tar.gz | tar -xz -C /tmp && install /tmp/linux-amd64/helm /usr/local/bin/helm)"
  sed -e "s#ACME_CA#$ca#" -e "s#ACME_EMAIL#${PREVIEW_ACME_EMAIL:-}#" "$here/traefik.yaml" | on_server "cat > /var/lib/rancher/k3s/server/manifests/traefik-config.yaml"
  on_server "until kubectl get nodes 2>/dev/null | grep -q ' Ready'; do sleep 5; done"
  acme_ca "$ca"
}

# Traefik keeps its certificates in acme.json when its CA changes: v3.3.2 resets only the ACME account (pkg/provider/acme/provider.go) and
# renews a certificate only in its last 30 days, so a switch from staging to production would go on serving staging's for about two months.
# So the CA the certificates came from is noted on the server, and on a change, once Traefik runs with the new CA, acme.json is emptied and
# Traefik restarted: it then asks the new CA for both hosts. No note means staging, the only CA used before this was written.
acme_ca() {
  on_server "CA='$1' bash -s" <<'EOF'
set -euo pipefail
note=/var/lib/rancher/k3s/server/insys-acme-ca
was=$(cat "$note" 2>/dev/null || echo https://acme-staging-v02.api.letsencrypt.org/directory)
[ "$was" = "$CA" ] && exit 0
for _ in $(seq 1 120); do
  kubectl -n kube-system get deploy traefik -o jsonpath='{.spec.template.spec.containers[0].args}' 2>/dev/null \
    | grep -qF -- "--certificatesresolvers.le.acme.caServer=$CA" && break
  sleep 5
done
kubectl -n kube-system get deploy traefik -o jsonpath='{.spec.template.spec.containers[0].args}' | grep -qF -- "--certificatesresolvers.le.acme.caServer=$CA" \
  || { echo "Traefik didn't get the new CA, $CA, within 10 minutes"; exit 1; }
kubectl -n kube-system rollout status deploy/traefik --timeout=600s >/dev/null
kubectl -n kube-system exec deploy/traefik -- sh -c ': > /data/acme.json'
kubectl -n kube-system rollout restart deploy/traefik >/dev/null
kubectl -n kube-system rollout status deploy/traefik --timeout=600s >/dev/null
printf '%s' "$CA" > "$note"
echo "Traefik's certificates from $was were cleared, so it asks $CA for new ones."
EOF
}

# Each image records its commit (Ade, 27 November 2026): the OCI revision label, a tag with the commit, and, for the API, its
# /health/version. The chart runs the commit's tag, so the release shows it too; preview stays as a second tag.
revision=$(git -C "$here/../.." rev-parse HEAD)
images() {
  docker build -q -f deploy/docker/api.Dockerfile --build-arg REVISION="$revision" -t insys-api:preview -t "insys-api:$revision" . >/dev/null
  docker build -q -f deploy/docker/migrator.Dockerfile --build-arg REVISION="$revision" -t insys-migrator:preview -t "insys-migrator:$revision" . >/dev/null
  docker save insys-api:preview "insys-api:$revision" insys-migrator:preview "insys-migrator:$revision" | on_server "k3s ctr images import -" >/dev/null
  echo "Images built from $revision: insys-api:$revision and insys-migrator:$revision."
}

# The server's own secrets, generated once on the server and kept only in its Secret. The API's OpenBao token comes later.
server_secrets() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'kubectl get secret insys-secrets >/dev/null 2>&1 && exit 0
    r() { head -c 32 /dev/urandom | base64 | tr -d "/+=" | head -c 32; }
    owner=$(r); role=$(r)
    kubectl create secret generic insys-secrets \
      --from-literal=migrationConnection="Host=insys-postgres;Database=insys;Username=insys_owner;Password=$owner" \
      --from-literal=connectionTemplate="Host=insys-postgres;Database=insys;Username={role};Password=$role" \
      --from-literal=rolePassword="$role" --from-literal=postgresPassword="$owner" \
      --from-literal=hashKey="$(head -c 32 /dev/urandom | base64)" --from-literal=kmsToken=pending \
      --from-literal=objectStoreAccessKey="$(r)" --from-literal=objectStoreSecretKey="$(r)" \
      --from-literal=keycloakAdminPassword="$(r)" >/dev/null'
}

# The console's image is private: a pull secret for ghcr.io from the read-only token, handed to the cluster on stdin.
pull_secret() {
  : "${PREVIEW_CONSOLE_PULL_TOKEN:?the pull token for the console image, a classic PAT with read:packages only}"
  mask "$PREVIEW_CONSOLE_PULL_TOKEN"
  jq -nc --arg user "${PREVIEW_CONSOLE_PULL_USER:-babs76}" --arg token "$PREVIEW_CONSOLE_PULL_TOKEN" \
    '{auths: {"ghcr.io": {auth: ("\($user):\($token)" | @base64)}}}' \
    | on_server "kubectl create secret generic ghcr --type=kubernetes.io/dockerconfigjson --from-file=.dockerconfigjson=/dev/stdin --dry-run=client -o yaml | kubectl apply -f - >/dev/null"
}

# The API reads Keycloak's keys inside the cluster, not through the public address and its certificate; its tokens' issuer stays the public one.
# The same settings render the theme's ConfigMap for keycloak-theme (theme_ship), so it is what this chart would install.
chart_set="--set ingress.host=$PREVIEW_DOMAIN,ingress.apiPath=/api/,console.environmentName=preview,keycloak.ingressHost=id.$PREVIEW_DOMAIN,keycloak.hostname=https://id.$PREVIEW_DOMAIN \
    --set authentication.authority=http://insys-keycloak:8080/realms/insys,authentication.requireHttpsMetadata=false \
    --set authentication.issuer=https://id.$PREVIEW_DOMAIN/realms/insys,console.issuer=https://id.$PREVIEW_DOMAIN/realms/insys"
chart() {
  tar -C deploy -cz helm/insys preview/values.yaml preview/backup.yaml openbao/openbao.sh keycloak/realm-name.sh keycloak/realm-login-theme.sh keycloak/user-admin-secret.sh keycloak/realm-smtp.sh keycloak/smtp-test.sh | on_server "rm -rf /root/insys && mkdir -p /root/insys && tar -C /root/insys -xz"
  on_server "cd /root/insys && KUBECONFIG=/etc/rancher/k3s/k3s.yaml helm upgrade --install insys helm/insys -f preview/values.yaml \
    $chart_set --set image.api.tag=$revision,image.migrator.tag=$revision"
  on_server "kubectl wait --for=condition=complete job -l app.kubernetes.io/name=migrate --timeout=900s && kubectl rollout status statefulset/insys-openbao --timeout=600s"
  alert_secret
  on_server "kubectl apply -f /root/insys/preview/backup.yaml >/dev/null"
  realm_name
  realm_login_theme
  user_admin
  storage_check
  realm_smtp
  smtp_check
}

# The sign-in page's name, from the values, on an existing realm too: the chart's import names only a new one. The admin password stays on the server.
realm_name() {
  local label   # not name: that's the server's, which on_server reads
  label=$(sed -n 's/^keycloak:.*realmDisplayName: "\([^"]*\)".*/\1/p' deploy/preview/values.yaml)
  [ -n "$label" ] || fail "deploy/preview/values.yaml sets no keycloak.realmDisplayName"
  on_server "kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null && kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' \
    | base64 -d | /root/insys/keycloak/realm-name.sh insys insys $(printf '%q' "$label")"
}

# The realm's login theme, from the values (keycloak.loginTheme, BR-168), on an existing realm too, as realm_name names it: the chart's import
# sets it only on a new realm. Nothing when the values set none. The chart has already mounted the theme from its files, or refused to render.
realm_login_theme() {
  local theme
  theme=$(sed -n 's/^keycloak:.*loginTheme: "\{0,1\}\([A-Za-z0-9._-]*\)"\{0,1\}[,}].*/\1/p' deploy/preview/values.yaml)
  [ -n "$theme" ] || return 0
  on_server "kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null && kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' \
    | base64 -d | /root/insys/keycloak/realm-login-theme.sh insys $(printf '%q' "$theme")"
}

# OpenBao made new: initialised, unsealed and configured. Its unseal key and root token go only into the encrypted file.
openbao() {
  local init token
  init=$(on_server "cd /root/insys && openbao/openbao.sh init insys")
  mask "$(jq -r '.keys_base64[0]' <<<"$init")"; mask "$(jq -r .root_token <<<"$init")"
  jq -r '.keys_base64[0]' <<<"$init" | on_server "cd /root/insys && openbao/openbao.sh unseal insys"
  token=$(jq -r .root_token <<<"$init" | on_server "cd /root/insys && openbao/openbao.sh configure insys transit insys")
  mask "$token"
  jq -nc --arg t "$token" '{stringData: {kmsToken: $t}}' | on_server "kubectl patch secret insys-secrets --type merge --patch-file /dev/stdin >/dev/null"
  on_server "kubectl rollout restart deploy/insys-api && kubectl rollout status deploy/insys-api --timeout=600s && kubectl rollout status deploy/insys-keycloak --timeout=900s"
  OPENBAO_INIT=$init
  on_server "printf '%s %s\n' '${GITHUB_RUN_ID:-local}' '$(date -u +%F)' > $openbao_run_note"
  summary "**This run's file, preview-secrets, holds the unseal key and root token of the OpenBao it initialised: the only copy.** Download it and keep it offline; every unseal needs it. GitHub deletes the artifact after 90 days."
}

# OpenBao's state, and what would explain a seal: OpenBao starts sealed whenever its container starts, so the pod's start and restarts, the
# container's last stop and its reason (OOMKilled, Error), when k3s last started, and when the server booted. Times are UTC.
openbao_state() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'sealed=$(/root/insys/openbao/openbao.sh sealed insys 2>/dev/null || echo unknown)
    set -- $(kubectl get pod insys-openbao-0 -o jsonpath="{.status.startTime} {.status.containerStatuses[0].restartCount} {.status.containerStatuses[0].lastState.terminated.finishedAt} {.status.containerStatuses[0].lastState.terminated.reason}")
    echo "sealed ${sealed:-unknown}; pod started ${1:-?}, restarts ${2:-?}${3:+, container last stopped $3 (${4:-no reason})}; k3s started $(systemctl show k3s -p ActiveEnterTimestamp --value); server booted $(uptime -s)"'
}

# A port-forward is closed by the port it holds, never by its command line (french-upgrade run 47075049262, 3 December 2026: 18080 was held by
# a kubectl that pgrep -f "^kubectl port-forward svc/insys-api 18080:" didn't find, so every pkill of that form had left the old forwards
# running; k3s's kubectl runs under another path). close_port, on the server: the processes listening on the port, from ss, are stopped
# if they are kubectl or k3s (a TERM, then a KILL), and the port waited for until free; anything else on it stops the run, untouched.
# shellcheck disable=SC2016 # it runs on the server, which expands it
close_port_sh='close_port() {
  for signal in TERM KILL; do
    [ -n "$(ss -Htln "sport = :$1")" ] || return 0
    pids=$(ss -Htlnp "sport = :$1" | grep -o "pid=[0-9]*" | cut -d= -f2 | sort -u)
    [ -n "$pids" ] || { echo "Port $1 is in use, and ss names no process holding it:"; ss -Htln "sport = :$1"; return 1; }
    for pid in $pids; do
      comm=$(ps -o comm= -p "$pid" 2>/dev/null || true)
      case "$comm" in
        kubectl|k3s) kill -s "$signal" "$pid" 2>/dev/null || true ;;
        *) echo "Port $1 is held by ${comm:-an unknown process} (pid $pid), not a port-forward: left running."; ss -Htlnp "sport = :$1"; return 1 ;;
      esac
    done
    for _ in $(seq 1 30); do [ -z "$(ss -Htln "sport = :$1")" ] && return 0; sleep 1; done
  done
  echo "Port $1 is still in use after a TERM and a KILL:"; ss -Htlnp "sport = :$1"; return 1
}'
close_forwards() { on_server "$close_port_sh"'
  close_port 18080; close_port 18081' || true; }

# The API's and Keycloak's port-forwards on the server, each waited for until its health or realm answers 200 (a fixed sleep 3 left
# rotate-passwords run 41929744851 with curl's empty reply, 52). If one doesn't, the pods' states and the forwards' own output say why.
# Each forward is to the Service, never a pod, and is opened only (Ade, 3 December 2026; french-upgrade run 47055003540, whose Keycloak
# forward found 18081 still bound and whose API forward lost its pod as the rollout replaced it):
#   - after both rollouts are complete and no API or Keycloak pod is terminating or not ready, so the pod kubectl picks behind the Service
#     isn't one the rollout is removing;
#   - after whatever forward holds its port has been closed and the port is free (close_port).
# Each forward's process ID is kept (/tmp/forward-<app>.pid): one that exits while its URL is being waited for (its pod replaced
# mid-check) is opened again the same way, up to twice. The forwards stay open for the step that asked for them, which closes them
# (close_forwards); the next forwards close whatever is left on their ports.
forwards() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server "$close_port_sh"'
    settled() { # app: no pod terminating or not ready, for up to 120 s
      for _ in $(seq 1 120); do
        left=$(kubectl get pods -l "app.kubernetes.io/name=$1" -o json \
          | jq "[.items[] | select(.status.phase != \"Succeeded\") | select(.metadata.deletionTimestamp != null or ((.status.containerStatuses // []) as \$c | (\$c | length) == 0 or (\$c | map(.ready) | all | not)))] | length")
        [ "$left" = 0 ] && return 0
        sleep 1
      done
      echo "Some $1 pods are still terminating or not ready after 120 s:"; kubectl get pods -o wide; return 1
    }
    alive() { [ -s "/tmp/forward-$1.pid" ] && kill -0 "$(cat "/tmp/forward-$1.pid")" 2>/dev/null; }
    open_forward() { # service, port, app
      kubectl rollout status "deploy/$1" --timeout=600s >/dev/null || { kubectl get pods -o wide; return 1; }
      settled "$3" || return 1
      close_port "$2" || return 1
      (nohup kubectl port-forward "svc/$1" "$2:8080" >"/tmp/forward-$3.log" 2>&1 & echo $! >"/tmp/forward-$3.pid")
    }
    for spec in "insys-api 18080 api /health/ready" "insys-keycloak 18081 keycloak /realms/insys"; do
      set -- $spec
      open_forward "$1" "$2" "$3" || exit 1
    done
    for spec in "insys-api 18080 api /health/ready" "insys-keycloak 18081 keycloak /realms/insys"; do
      set -- $spec
      reopened=0
      for _ in $(seq 1 90); do
        code=$(curl -s -o /dev/null -w "%{http_code}" "http://127.0.0.1:$2$4"); [ "$code" = 200 ] && continue 2
        if ! alive "$3" && [ "$reopened" -lt 2 ]; then
          reopened=$((reopened + 1)); echo "The $3 forward exited (its pod replaced?); opening it again ($reopened of 2)."
          open_forward "$1" "$2" "$3" || exit 1
        fi
        sleep 1
      done
      echo "http://127.0.0.1:$2$4 answered HTTP $code, not 200, for 90 s. The pods, then the forwards'\'' own output:"
      kubectl get pods -o wide; tail -n 10 /tmp/forward-api.log /tmp/forward-keycloak.log; exit 1
    done' || fail "a port-forward on the server didn't answer: see the pods and the forwards' output above"
}

# The realm's own emails (invitations to set a password) go through Google Workspace's SMTP relay for openfactorgroup.com (Ade, 6 November):
# it takes mail only from this server's address, over STARTTLS on 587, with no password, and only from addresses in Ade's domain. Nothing
# goes to a reserved test address (ReservedEmailAddresses, in the API), so the seed's generic accounts are sent nothing. The API that holds
# that rule must be the one running before Keycloak can send, so an older API pod can't retry a parked invitation without it.
smtp='{"host":"smtp-relay.gmail.com","port":587,"from":"insys-preview@openfactorgroup.com","fromDisplayName":"OFTSure UIP Preview","starttls":true,"ssl":false,"auth":false}'
realm_smtp() {
  on_server "kubectl rollout status deploy/insys-api --timeout=600s >/dev/null && kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null"
  on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | /root/insys/keycloak/realm-smtp.sh insys insys $(printf '%q' "$smtp")"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'n=$(printf "%s" "SELECT count(*) FROM integration.parked_delivery WHERE prerequisite_code = '\''KEYCLOAK_EMAIL_UNSENT'\'' AND status IN ('\''PARKED'\'', '\''RETRYING'\'')" | kubectl exec -i insys-postgres-0 -- psql -U insys_owner -d insys -At)
    echo "Invitations still parked as KEYCLOAK_EMAIL_UNSENT: $n. Those to reserved test addresses resolve unsent at their next retry (every 15 minutes)."' || true
}

# Outbound 587 from the server to the relay, and its STARTTLS with a certificate that verifies: Keycloak's mail leaves from here.
smtp_check() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  if on_server 'out=$(timeout 25 openssl s_client -starttls smtp -connect smtp-relay.gmail.com:587 -servername smtp-relay.gmail.com -verify_return_error -brief </dev/null 2>&1)
      printf "%s\n" "$out" | grep -E "^(CONNECTION ESTABLISHED|Protocol version|Verification|Peer certificate)" | head -n 4
      printf "%s\n" "$out" | grep -q "^Verification: OK"'; then
    echo "SMTP relay: outbound 587 from the server is open, and STARTTLS verifies."
  else
    echo "::warning::SMTP relay: outbound 587 from the server to smtp-relay.gmail.com failed or didn't verify, so Keycloak can't send its emails (see above)."
  fi
}

# Document storage, proven with the API's own keys before anyone relies on it: a short-lived pod stores an object in the documents bucket,
# reads it back and deletes it, signing as the API does (S3, SigV4) with insys-secrets' objectStoreAccessKey and objectStoreSecretKey. The
# keys reach curl as a config on stdin, never on a command line or in the log. SeaweedFS's keys had come from empty values (rotate-passwords
# run 42080719155: the first document, 500).
storage_check() {
  on_server "kubectl rollout status statefulset/insys-seaweedfs --timeout=600s >/dev/null && kubectl delete pod insys-storage-check --ignore-not-found --wait=true >/dev/null"
  on_server "kubectl apply -f - >/dev/null" <<'EOF'
apiVersion: v1
kind: Pod
metadata: {name: insys-storage-check}
spec:
  restartPolicy: Never
  containers:
    - name: check
      image: curlimages/curl:8.23.0@sha256:3fb7e13e5d179a845c97d78204f3f1064d1907037f26a3ebf91710571151fd93
      env:
        - {name: ACCESS_KEY, valueFrom: {secretKeyRef: {name: insys-secrets, key: objectStoreAccessKey}}}
        - {name: SECRET_KEY, valueFrom: {secretKeyRef: {name: insys-secrets, key: objectStoreSecretKey}}}
      command:
        - sh
        - -c
        - |
          set -eu
          obj="http://insys-seaweedfs:8333/insys-documents/preview-check/$(date +%s)"
          cfg() { printf 'user = "%s:%s"\n' "$ACCESS_KEY" "$SECRET_KEY"; }
          s3() { cfg | curl -sS --fail-with-body --retry 3 --retry-all-errors --retry-delay 5 -K - --aws-sigv4 "aws:amz:us-east-1:s3" "$@"; }
          printf 'INSYS storage check' > /tmp/body
          s3 -T /tmp/body "$obj" > /dev/null
          got=$(s3 "$obj")
          s3 -X DELETE "$obj" > /dev/null
          [ "$got" = "INSYS storage check" ] || { echo "read back something else"; exit 1; }
          echo "Document storage: stored, read back and deleted an object with the API's keys."
EOF
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'for _ in $(seq 1 60); do phase=$(kubectl get pod insys-storage-check -o jsonpath="{.status.phase}"); case "$phase" in Succeeded|Failed) break ;; esac; sleep 3; done
    kubectl logs insys-storage-check 2>&1 | tail -n 5; kubectl delete pod insys-storage-check --wait=false >/dev/null; [ "$phase" = Succeeded ]' \
    || fail "document storage refused the API's keys, or didn't answer: see above"
}

# The API makes each user's Keycloak account through the realm's client insys-user-admin, whose secret Keycloak generated on import: copied
# into insys-secrets on the server, from Keycloak to the Secret only, by deploy/keycloak/user-admin-secret.sh (it restarts the API when it
# changes). Without it, rotate-passwords run 41983797927 parked the first administrators' accounts (KEYCLOAK_UNAVAILABLE).
user_admin() {
  on_server "test -x /root/insys/keycloak/user-admin-secret.sh" || fail "the server has no keycloak/user-admin-secret.sh: run upgrade first"
  on_server "kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null && kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' \
    | base64 -d | /root/insys/keycloak/user-admin-secret.sh insys insys"
}

# The seed and the accounts, through tunnels to the API and Keycloak. The accounts' passwords come back on the seed's stdout only.
# The forwards are closed by their ports (close_forwards), not by their command lines.
seed() {
  local admin
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  user_admin
  storage_check
  tunnel
  clients "$admin"
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null
  ACCOUNTS=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --api http://127.0.0.1:18080 \
    --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin --platform-2 insys-admin-2 --accounts true \
    2> >(tee "$RUNNER_TEMP/seed.err" >&2)) || {
    on_server "kubectl logs deploy/insys-api --tail=400 | grep -E 'IDX[0-9]+|Bearer|metadata|SSL|certificate' | tail -n 20" || true   # why, from the API: IDX messages hide the token
    events || true
    failure_state "$(sleep 1; grep -o '"traceId":"[^"]*"' "$RUNNER_TEMP/seed.err" 2>/dev/null | tail -n 1 | cut -d'"' -f4)" || true
    fail "the seed failed"
  }
  while read -r password; do mask "$password"; done < <(jq -r '.accounts[].password' <<<"$ACCOUNTS")
  close_forwards
}

# The API and Keycloak on the runner's 18080 and 18081: port-forwards on the server, and an SSH tunnel to them, each answering 200.
tunnel() {
  local code
  forwards
  # Once per run: a later check reuses the runner's end (verify run 46285902669: its second check's ssh -L found 18080 in use and failed). The
  # server's forwards are made again above, as a check before it stopped them.
  if [ ! -f "$RUNNER_TEMP/tunnel-open" ]; then
    ssh -i "$key" -o UserKnownHostsFile="$RUNNER_TEMP/known_hosts" -fN -L 18080:127.0.0.1:18080 -L 18081:127.0.0.1:18081 "root@$(address)"
    : > "$RUNNER_TEMP/tunnel-open"
  fi
  for url in http://127.0.0.1:18080/health/ready http://127.0.0.1:18081/realms/insys; do   # the runner's end of the tunnel too
    for _ in $(seq 1 30); do code=$(curl -s -o /dev/null -w '%{http_code}' "$url"); [ "$code" = 200 ] && continue 2; sleep 1; done
    fail "through the runner's tunnel, $url answered HTTP $code, not 200"
  done
}

# The upgrade check (Ade, 26 November 2026): on each existing tenant, every approval type with no role holding both the authority and the function to
# decide it, from the tenant's readiness (APPROVAL_AUTHORITY), as the API now serving computes it: tools/Insys.Seed --upgrade-check, as the bootstrap's
# platform administrator, which reads only. It changes no password or other credential on any account and enables no client (Ade, 26 November 2026):
# Keycloak's administrator (the existing keycloakAdminPassword, read, never changed) impersonates that user, the back office's own client takes the
# session through its Authorization Code flow, and the check ends that session after. In upgrade it runs after chart, so the new version, which knows the new approval types, answers: by then that version is serving, so
# "the upgrade stops" means this run fails with the list, and the plan's next steps wait until it is empty (docs/plans/preview-rebuild-beta.md).
upgrade_check() {
  local admin report code=0 listed
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building the upgrade check (tools/Insys.Seed)"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --upgrade-check true --api http://127.0.0.1:18080 \
    --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin) || code=$?
  close_forwards
  printf '%s\n' "$report"
  case $code in
    0)
      summary "**Upgrade check:** clear. Every tenant checked has, for each approval type it can raise, a role holding the authority and the function to decide it."
      ;;
    1)
      listed=$(grep -E ': [A-Z0-9_]+(, [A-Z0-9_]+)*$' <<<"$report" | grep -v ': none$' || true)
      summary "**Upgrade check: not clear.** Approval types no role can decide, by tenant (enter their authority and check again; the plan's next steps wait until this is empty):" "$(printf '\n    %s' "$listed")"
      fail "the upgrade check lists approval types no role can decide: $(tr '\n' ';' <<<"$listed")"
      ;;
    *)
      fail "the upgrade check couldn't read every tenant's readiness (exit $code, see above): an unread list isn't an empty one"
      ;;
  esac
}

# Whether the API's outbox relay and its consumers are working, for a seed that failed waiting on a checker's step: per schema, events not
# yet published (with their oldest age and most attempts) and when one was last published; parked deliveries by consumer and reason; and
# the API's relay log lines. Counts and codes only, never a payload.
events() {
  local sql="SELECT 'integration' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM integration.outbox_event UNION ALL SELECT 'sdm' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM sdm.outbox_event UNION ALL SELECT 'party' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM party.outbox_event UNION ALL SELECT 'product' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM product.outbox_event UNION ALL SELECT 'rating' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM rating.outbox_event UNION ALL SELECT 'rules' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM rules.outbox_event UNION ALL SELECT 'workflow' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM workflow.outbox_event UNION ALL SELECT 'document' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM document.outbox_event UNION ALL SELECT 'billing' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM billing.outbox_event UNION ALL SELECT 'payment' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM payment.outbox_event UNION ALL SELECT 'claims' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM claims.outbox_event UNION ALL SELECT 'life' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM life.outbox_event UNION ALL SELECT 'general' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM general.outbox_event UNION ALL SELECT 'health' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM health.outbox_event UNION ALL SELECT 'finance' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM finance.outbox_event UNION ALL SELECT 'commission' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM commission.outbox_event UNION ALL SELECT 'reinsurance' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM reinsurance.outbox_event UNION ALL SELECT 'reporting' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM reporting.outbox_event UNION ALL SELECT 'iam' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM iam.outbox_event UNION ALL SELECT 'audit' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM audit.outbox_event UNION ALL SELECT 'assist' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM assist.outbox_event UNION ALL SELECT 'communication' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM communication.outbox_event UNION ALL SELECT 'sales' AS schema, count(*) FILTER (WHERE published_at IS NULL) AS unpublished, coalesce(max(publish_attempts) FILTER (WHERE published_at IS NULL), 0) AS attempts, coalesce(extract(epoch FROM now() - min(created_at) FILTER (WHERE published_at IS NULL))::int, 0) AS oldest_s, to_char(max(published_at), 'HH24:MI:SS') AS last_published FROM sales.outbox_event ORDER BY unpublished DESC, schema"
  echo "Outbox, per schema (unpublished, most attempts, oldest in seconds, last published UTC):"
  printf '%s' "$sql" | on_server "kubectl exec -i statefulset/insys-postgres -- psql -U insys_owner -d insys -AF ' ' -t"
  echo "Parked deliveries (consumer, event type, status, prerequisite, count):"
  printf '%s' "SELECT consumer, event_type, status, coalesce(prerequisite_code, '-'), count(*) FROM integration.parked_delivery GROUP BY 1, 2, 3, 4 ORDER BY 5 DESC LIMIT 20" \
    | on_server "kubectl exec -i statefulset/insys-postgres -- psql -U insys_owner -d insys -AF ' ' -t"
  echo "The API's relay log, last 30 minutes:"
  on_server "kubectl logs deploy/insys-api --since=30m | grep -E 'Outbox|dead-letter|[Pp]arked|relay pass' | tail -n 20"
}

# For a seed that failed on the API's own fault (a 500): the API's line for the failed request's trace (the exception's types, a database
# error's SQLSTATE and constraint, a client library's error code; never a message), else its last few 500s; and the stores a request
# leans on: SeaweedFS (its pod, whether its S3 config has an empty key, its buckets) and OpenBao (sealed or not). No key or secret is printed.
failure_state() { # trace id, if the seed's error gave one
  local trace=${1:-}
  echo "The API's unhandled errors${trace:+ for trace $trace} (types and codes only):"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'lines=$(kubectl logs deploy/insys-api --since=90m | grep -F "Unhandled " | grep -F -- "'"${trace:-Unhandled}"'" | tail -n 5)
    [ -n "$lines" ] || lines=$(kubectl logs deploy/insys-api --since=90m | grep -F "Unhandled " | tail -n 5)
    printf "%s\n" "${lines:-none in the last 90 minutes}"' || true
  echo "SeaweedFS (pod, restarts; S3 identities with an empty key; buckets):"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'kubectl get pod insys-seaweedfs-0 -o jsonpath="{.status.phase} {.status.containerStatuses[0].restartCount}{\"\n\"}"
    kubectl exec insys-seaweedfs-0 -c seaweedfs -- sh -c "grep -o \"accessKey\\\": \\\"\\\"\" /etc/seaweedfs/s3.json | wc -l"
    printf "s3.bucket.list\n" | kubectl exec -i insys-seaweedfs-0 -c seaweedfs -- weed shell 2>/dev/null | grep -E "size|bucket" | head -n 5' || true
  echo "OpenBao: $(openbao_state || true)"
}

# Each app's Keycloak client gets the Preview's addresses, through the tunnel: sign-in returns to the app, and the browser may call the token endpoint.
clients() {
  local answer token id base
  # The password on curl's stdin and the token in a header from a process substitution, never on a command line. Each call says which it was,
  # with curl's own exit code (52: an empty reply, as in rotate-passwords run 41929744851).
  answer=$(printf '%s' "$1" | curl -sf -d grant_type=password -d client_id=admin-cli -d username=admin --data-urlencode password@- \
    http://127.0.0.1:18081/realms/master/protocol/openid-connect/token) || fail "Keycloak's admin token, through the tunnel to 18081: curl exit $?"
  token=$(jq -er .access_token <<<"$answer") || fail "Keycloak's admin token: its answer holds no access_token"
  mask "$token"
  for client in insys-web:/ broker-portal:/broker/ member-portal:/member/ provider-portal:/provider/; do
    base="https://$PREVIEW_DOMAIN${client#*:}"
    answer=$(curl -sf -H @<(printf 'Authorization: Bearer %s\n' "$token") "http://127.0.0.1:18081/admin/realms/insys/clients?clientId=${client%%:*}") \
      || fail "finding Keycloak's client ${client%%:*}: curl exit $?"
    id=$(jq -er '.[0].id' <<<"$answer") || fail "Keycloak has no client ${client%%:*}"
    answer=$(curl -sf -H @<(printf 'Authorization: Bearer %s\n' "$token") "http://127.0.0.1:18081/admin/realms/insys/clients/$id") \
      || fail "reading Keycloak's client ${client%%:*}: curl exit $?"
    jq --arg base "$base" --arg origin "https://$PREVIEW_DOMAIN" '.redirectUris = [$base + "*"] | .webOrigins = [$origin] | .rootUrl = $base | .attributes["post.logout.redirect.uris"] = ($base + "*")' <<<"$answer" \
      | curl -sf -X PUT -H @<(printf 'Authorization: Bearer %s\n' "$token") -H 'Content-Type: application/json' --data-binary @- "http://127.0.0.1:18081/admin/realms/insys/clients/$id" \
      || fail "updating Keycloak's client ${client%%:*}: exit $?"
  done
}

# Encrypted to Ade's key, the only form that leaves memory. Written once OpenBao is initialised too, so a later failure keeps its keys.
encrypt() {
  : "${PREVIEW_AGE_RECIPIENT:?}"
  jq -n --argjson accounts "${ACCOUNTS:-null}" --argjson openbao "${OPENBAO_INIT:-null}" --arg domain "$PREVIEW_DOMAIN" \
    '{domain: $domain, accounts: $accounts.accounts, openbao: ($openbao | if . then {unsealKey: .keys_base64[0], rootToken: .root_token} else null end)}' \
    | age -r "$PREVIEW_AGE_RECIPIENT" -o "$out"
  echo "Encrypted for Ade: $(basename "$out")."
  if [ -z "${OPENBAO_INIT:-}" ]; then   # only provision and reset initialise OpenBao, so only their files hold its key
    local run
    run=$(on_server "cat $openbao_run_note 2>/dev/null" || true)
    echo "::warning::This run's file has no OpenBao unseal key. It is in $(openbao_file "$run")."
    summary "**This run's file has no OpenBao unseal key.** It is in $(openbao_file "$run"). Keep that file: without it a sealed OpenBao can't be unsealed."
  fi
}
openbao_file() { # the note's "<run id> <date>"
  if [ -n "$1" ]; then echo "the file of run ${1%% *}, which initialised this OpenBao on ${1#* }"; else echo "the file of the run that last initialised OpenBao, which the server has no record of (before 14 November a run didn't note it)"; fi
}

# TLS is proven before anyone relies on it: the certificate must come from the CA asked for. Staging's issuers name Let's Encrypt too
# ("O = Let's Encrypt, CN = (STAGING) ..."), so production is Let's Encrypt without "(STAGING)", and staging is Let's Encrypt with it.
# The certificate check (Ade, 24 November 2026, from the release branch's aabd423): the runner's OpenSSL prints "O=Let's Encrypt",
# not "O = Let's Encrypt", so the issuer is read in RFC 2253 form, and production must also verify against the system trust store for
# the host name, with Let's Encrypt as the issuer's organisation (any intermediate). Staging: a "(STAGING) Let's Encrypt" issuer.
tls_probe() { # host: prints the verify return code, a space, then the issuer
  local out code issuer
  out=$(timeout 20 openssl s_client -connect "$(address):${PREVIEW_TLS_PORT:-443}" -servername "$1" -verify_hostname "$1" \
    -CAfile "${PREVIEW_TLS_TRUST:-/etc/ssl/certs/ca-certificates.crt}" </dev/null 2>&1 || true)
  code=$(printf '%s\n' "$out" | sed -n 's/^ *Verify return code: \([0-9][0-9]*\).*/\1/p' | tail -n 1)
  issuer=$(printf '%s\n' "$out" | openssl x509 -noout -issuer -nameopt RFC2253 2>/dev/null | sed 's/^issuer=//' || true)
  printf '%s %s\n' "${code:-none}" "${issuer:-none}"
}
issued_by() { # tls_probe's line, then staging or production
  local code=${1%% *} issuer=",${1#* },"
  case "$2" in
    production) [ "$code" = 0 ] && [[ $issuer == *",O=Let's Encrypt,"* ]] ;;
    staging) [[ $issuer == *",O=(STAGING) Let's Encrypt,"* ]] ;;
    *) return 1 ;;
  esac
}
check_tls() {
  local want=$PREVIEW_ACME
  for host in "$PREVIEW_DOMAIN" "id.$PREVIEW_DOMAIN"; do
    for _ in $(seq 1 60); do
      issuer=$(tls_probe "$host")
      issued_by "$issuer" "$want" && break
      sleep 10
    done
    echo "$host: verify return code ${issuer%% *} (0 is trusted), issuer ${issuer#* }"
    issued_by "$issuer" "$want" || {
      on_server "kubectl -n kube-system logs deploy/traefik --tail=300 | grep -iE 'acme|certificate|resolver' | tail -n 20" || true   # why, from Traefik: no secret in it
      fail "$host has no Let's Encrypt $want certificate yet"
    }
  done
}

# Backups and the restore rehearsal (docs/preview/restore.md). The nightly job (deploy/preview/backup.yaml) writes the databases' dumps and
# OpenBao's volume to /var/backups/insys on the server. Nothing here prints a secret: counts, names, sizes and pass or fail only.
counts() { # rows in a few tables, to compare before and after a restore
  printf '%s' "SELECT 'parties ' || (SELECT count(*) FROM party.party) || ', users ' || (SELECT count(*) FROM iam.user_account)
    || ', documents ' || (SELECT count(*) FROM document.document) || ', General policies ' || (SELECT count(*) FROM general.policy)
    || ', Life policies ' || (SELECT count(*) FROM life.policy) || ', Health memberships ' || (SELECT count(*) FROM health.membership)
    || ', approvals ' || (SELECT count(*) FROM workflow.approval) || ', data keys ' || (SELECT count(*) FROM integration.field_data_key)" \
    | on_server "kubectl exec -i insys-postgres-0 -- psql -U insys_owner -d insys -At"
}

# read-authority (Ade approved one read-only run, 26 November 2026): OFTZA's approval authority for STATIC_DATA_T1, read only. It prints, for the
# tenant OFTZA only: (a) each workflow.cfg_delegation_and_approval_authority row for STATIC_DATA_T1 (role, limit, currency, status, dates);
# (b) whether DEMO_CHECKER holds authority in force today for each of the five approval types new since ca1bf2b and for STATIC_DATA_T1;
# (c) the roles assigned to demouser01 and demouser02 (assignment status and dates), and whether each role holds, in force today, the
# delegation table's functions: SD_WORKFLOW_AND_CASE_MANAGEMENT_VIEW, _MAINTAIN (enter, submit, activate: static_data.create and .update) and
# _APPROVE (static_data.approve; the table's catalogue module is Workflow and Case Management, StaticDataFunctions); (d) the roles with
# STATIC_DATA_T1 and STATIC_DATA_T2 authority in force today (Ade, 29 November 2026: who can approve static data on OFTZA); (e) for each, the
# users holding that role today by an ACTIVE assignment, with their account status (enabled or not), naming only the seed's oftza- accounts
# and the Preview's generic ones (PreviewAccounts.cs); every other account, a person's own demo account, only as a count by status (run
# 46282348898 named them; 29 November 2026); (f) whether each such role holds, in
# force today, WORKFLOW_APPROVE and the approve functions of the three tables reports-access and the authority rows change. Codes, counts,
# dates, the generic accounts' usernames and yes/no only: no name, email or other personal data. The session can't write: default_transaction_read_only at connection (PGOPTIONS), again
# by SET, and BEGIN READ ONLY ... ROLLBACK. In force: record_status PUBLISHED or EFFECTIVE (the configuration lifecycle), effective today
# (the database's current_date, UTC on the Preview, not the tenant's business date).
read_authority_sql() {
  cat <<'SQL'
SET default_transaction_read_only = on;
BEGIN READ ONLY;
SELECT 'tenant OFTZA: ' || CASE WHEN set_config('app.tenant_id', coalesce((SELECT id::text FROM tenant.tenant WHERE tenant_code = 'OFTZA'), '00000000-0000-0000-0000-000000000000'), true) <> '00000000-0000-0000-0000-000000000000' THEN 'found' ELSE 'not found' END;
SELECT 'transaction read only: ' || current_setting('transaction_read_only');
SELECT '(a) STATIC_DATA_T1 authority rows: ' || count(*) FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type = 'STATIC_DATA_T1';
SELECT '(a) ' || a.role_code || ' limit ' || a.limit_value || ' ' || coalesce(a.currency, 'base') || ' ' || a.record_status || ' v' || a.version || ' from ' || a.effective_from || ' to ' || coalesce(a.effective_to::text, 'open') FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type = 'STATIC_DATA_T1' ORDER BY a.role_code, a.effective_from, a.version;
SELECT '(b) DEMO_CHECKER holds authority in force today for ' || x.ty || ': ' || CASE WHEN EXISTS (SELECT 1 FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.role_code = 'DEMO_CHECKER' AND a.transaction_type = x.ty AND a.record_status IN ('PUBLISHED', 'EFFECTIVE') AND a.effective_from <= current_date AND (a.effective_to IS NULL OR a.effective_to > current_date)) THEN 'yes' ELSE 'no' END FROM unnest(ARRAY['COMMISSION_CLAWBACK_INVOICE', 'CREDIT_NOTE', 'DEAD_LETTER_DISCARD', 'DISCLOSURE_SETTING_CHANGE', 'PAYOUT_RETRY', 'STATIC_DATA_T1']) WITH ORDINALITY AS x(ty, n) ORDER BY x.n;
SELECT '(c) users found: ' || count(*) || ' of 2' FROM iam.user_account u WHERE u.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND lower(u.username) IN ('demouser01', 'demouser02', 'oftza.demouser01', 'oftza.demouser02');
SELECT '(c) ' || lower(u.username) || ' ' || u.status || ': ' || coalesce(r.role_code || ' ' || r.status || ' from ' || r.valid_from || ' to ' || coalesce(r.valid_to::text, 'open'), 'no role assignment') FROM iam.user_account u LEFT JOIN iam.user_role_assignment r ON r.tenant_id = u.tenant_id AND r.user_id = u.id WHERE u.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND lower(u.username) IN ('demouser01', 'demouser02', 'oftza.demouser01', 'oftza.demouser02') ORDER BY 1;
SELECT '(c) role ' || ro.role_code || ' holds ' || f.fn || ' in force today: ' || CASE WHEN EXISTS (SELECT 1 FROM iam.cfg_role_function_assignments g WHERE g.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND g.role_code = ro.role_code AND g.function_code = f.fn AND g.record_status IN ('PUBLISHED', 'EFFECTIVE') AND g.effective_from <= current_date AND (g.effective_to IS NULL OR g.effective_to > current_date)) THEN 'yes' ELSE 'no' END FROM (SELECT DISTINCT r.role_code FROM iam.user_role_assignment r JOIN iam.user_account u ON u.tenant_id = r.tenant_id AND u.id = r.user_id WHERE u.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND lower(u.username) IN ('demouser01', 'demouser02', 'oftza.demouser01', 'oftza.demouser02')) ro CROSS JOIN (VALUES (1, 'SD_WORKFLOW_AND_CASE_MANAGEMENT_VIEW'), (2, 'SD_WORKFLOW_AND_CASE_MANAGEMENT_MAINTAIN'), (3, 'SD_WORKFLOW_AND_CASE_MANAGEMENT_APPROVE')) AS f(n, fn) ORDER BY ro.role_code, f.n;
SELECT '(d) ' || x.ty || ' authority in force today: ' || coalesce((SELECT string_agg(a.role_code || ' (limit ' || a.limit_value || ', v' || a.version || ', ' || a.record_status || ')', ', ' ORDER BY a.role_code) FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type = x.ty AND a.record_status IN ('PUBLISHED', 'EFFECTIVE') AND a.effective_from <= current_date AND (a.effective_to IS NULL OR a.effective_to > current_date)), 'none') FROM unnest(ARRAY['STATIC_DATA_T1', 'STATIC_DATA_T2']) WITH ORDINALITY AS x(ty, n) ORDER BY x.n;
SELECT '(e) ' || a.transaction_type || ' ' || a.role_code || ' users: ' || coalesce((SELECT string_agg(lower(u.username) || ' ' || u.status, ', ' ORDER BY lower(u.username)) FROM iam.user_role_assignment r JOIN iam.user_account u ON u.tenant_id = r.tenant_id AND u.id = r.user_id WHERE r.tenant_id = a.tenant_id AND r.role_code = a.role_code AND r.status = 'ACTIVE' AND r.valid_from <= now() AND (r.valid_to IS NULL OR r.valid_to > now()) AND (lower(u.username) LIKE 'oftza-%' OR lower(u.username) = ANY (ARRAY['admin01', 'admin02', 'product01', 'product02', 'undwrit01', 'undwrit02', 'lifeuw01', 'lifeuw02', 'claims01', 'claims02', 'claimsmgr01', 'claimsmgr02', 'healthclm01', 'healthclm02', 'healthmem01', 'healthmem02', 'fin01', 'fin02', 'finmgr01', 'finmgr02', 'pay01', 'pay02', 'dist01', 'dist02', 'reins01', 'reins02', 'compl01', 'compl02', 'dpo01', 'dpo02', 'cs01', 'cs02', 'ops01', 'ops02', 'integ01', 'integ02', 'audit01', 'audit02', 'healthaud01', 'healthaud02', 'approver01', 'approver02', 'linecfg01', 'linecfg02', 'broker01', 'member01', 'provider01', 'demouser01', 'demouser02']))), 'no generic account') || coalesce((SELECT '; other accounts, not named: ' || string_agg(o.n || ' ' || o.st, ', ' ORDER BY o.st) FROM (SELECT u.status AS st, count(*) AS n FROM iam.user_role_assignment r JOIN iam.user_account u ON u.tenant_id = r.tenant_id AND u.id = r.user_id WHERE r.tenant_id = a.tenant_id AND r.role_code = a.role_code AND r.status = 'ACTIVE' AND r.valid_from <= now() AND (r.valid_to IS NULL OR r.valid_to > now()) AND NOT (lower(u.username) LIKE 'oftza-%' OR lower(u.username) = ANY (ARRAY['admin01', 'admin02', 'product01', 'product02', 'undwrit01', 'undwrit02', 'lifeuw01', 'lifeuw02', 'claims01', 'claims02', 'claimsmgr01', 'claimsmgr02', 'healthclm01', 'healthclm02', 'healthmem01', 'healthmem02', 'fin01', 'fin02', 'finmgr01', 'finmgr02', 'pay01', 'pay02', 'dist01', 'dist02', 'reins01', 'reins02', 'compl01', 'compl02', 'dpo01', 'dpo02', 'cs01', 'cs02', 'ops01', 'ops02', 'integ01', 'integ02', 'audit01', 'audit02', 'healthaud01', 'healthaud02', 'approver01', 'approver02', 'linecfg01', 'linecfg02', 'broker01', 'member01', 'provider01', 'demouser01', 'demouser02'])) GROUP BY u.status) o), '') FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type IN ('STATIC_DATA_T1', 'STATIC_DATA_T2') AND a.record_status IN ('PUBLISHED', 'EFFECTIVE') AND a.effective_from <= current_date AND (a.effective_to IS NULL OR a.effective_to > current_date) ORDER BY a.transaction_type, a.role_code;
SELECT '(f) ' || a.transaction_type || ' ' || a.role_code || ' holds ' || f.fn || ' in force today: ' || CASE WHEN EXISTS (SELECT 1 FROM iam.cfg_role_function_assignments g WHERE g.tenant_id = a.tenant_id AND g.role_code = a.role_code AND g.function_code = f.fn AND g.record_status IN ('PUBLISHED', 'EFFECTIVE') AND g.effective_from <= current_date AND (g.effective_to IS NULL OR g.effective_to > current_date)) THEN 'yes' ELSE 'no' END FROM workflow.cfg_delegation_and_approval_authority a CROSS JOIN (VALUES (1, 'WORKFLOW_APPROVE'), (2, 'SD_WORKFLOW_AND_CASE_MANAGEMENT_APPROVE'), (3, 'SD_IDENTITY_AND_ACCESS_MANAGEMENT_APPROVE'), (4, 'SD_COMPLIANCE_AND_REPORTING_APPROVE')) AS f(n, fn) WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type IN ('STATIC_DATA_T1', 'STATIC_DATA_T2') AND a.record_status IN ('PUBLISHED', 'EFFECTIVE') AND a.effective_from <= current_date AND (a.effective_to IS NULL OR a.effective_to > current_date) ORDER BY a.transaction_type, a.role_code, f.n;
ROLLBACK;
SQL
}

read_authority() {
  echo "OFTZA's approval authority, read only (codes, counts, dates and yes/no):"
  read_authority_sql | on_server "kubectl exec -i insys-postgres-0 -- env PGOPTIONS='-c default_transaction_read_only=on' psql -U insys_owner -d insys -At -v ON_ERROR_STOP=1" \
    || fail "reading OFTZA's approval authority (read only; nothing was changed)"
}

# OpenBao unsealed, and a data key the database holds unwrapped by Transit with the API's own token: so what was encrypted before reads
# after. The key's plaintext is never printed; its ciphertext is useless without OpenBao.
kms_check() {
  local state wrapped
  state=$(openbao_state)
  echo "OpenBao: $state"
  [[ $state == "sealed false;"* ]] || fail "OpenBao is sealed: unseal it (the handover's Unsealing OpenBao), then run this again"
  wrapped=$(printf '%s' "SELECT convert_from(ciphertext, 'UTF8') FROM integration.field_data_key WHERE master_key_ref LIKE 'openbao:%' ORDER BY created_at LIMIT 1" \
    | on_server "kubectl exec -i insys-postgres-0 -- psql -U insys_owner -d insys -At")
  [ -n "$wrapped" ] || { echo "OpenBao: unsealed; no data key stored yet to decrypt."; return 0; }
  on_server "kubectl delete pod insys-kms-check --ignore-not-found --wait=true >/dev/null"
  jq -n --arg c "$wrapped" '{apiVersion: "v1", kind: "Pod", metadata: {name: "insys-kms-check"}, spec: {restartPolicy: "Never", containers: [{name: "check",
      image: "curlimages/curl:8.23.0@sha256:3fb7e13e5d179a845c97d78204f3f1064d1907037f26a3ebf91710571151fd93",
      env: [{name: "KMS_TOKEN", valueFrom: {secretKeyRef: {name: "insys-secrets", key: "kmsToken"}}}, {name: "WRAPPED", value: $c}],
      command: ["sh", "-c", "set -eu; printf \"header = \\\"X-Vault-Token: %s\\\"\\n\" \"$KMS_TOKEN\" | curl -sS --fail-with-body -K - -o /dev/null -X POST --data \"{\\\"ciphertext\\\":\\\"$WRAPPED\\\"}\" http://insys-openbao:8200/v1/transit/decrypt/insys && echo \"OpenBao: unsealed, and a stored data key decrypts with the API token.\""]}]}}' \
    | on_server "kubectl apply -f - >/dev/null"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'for _ in $(seq 1 40); do phase=$(kubectl get pod insys-kms-check -o jsonpath="{.status.phase}"); case "$phase" in Succeeded|Failed) break ;; esac; sleep 3; done
    kubectl logs insys-kms-check 2>&1 | tail -n 3; kubectl delete pod insys-kms-check --wait=false >/dev/null; [ "$phase" = Succeeded ]' \
    || fail "OpenBao didn't decrypt a stored data key with the API's token: see above"
}

# A backup now, by the nightly job, then each file checked: the dumps list their contents (pg_restore --list), the archive opens (tar -t).
# The pod takes the whole dump before listing it: pg_restore --list reads only the table of contents and exits, and kubectl exec -i, still
# forwarding the rest of the file, hung until SSH dropped (backup run 42299623098: about 17 minutes per dump, and no count, unnoticed).
backup_now() {
  local day items
  day=$(date -u +%F)
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  # The job's last step checks OpenBao's seal: a seal fails the job after the backups were taken, which kms_check below reports in turn.
  on_server 'job=insys-backup-$(date -u +%H%M%S); kubectl create job "$job" --from=cronjob/insys-backup >/dev/null || exit 1
    for _ in $(seq 1 300); do   # until the Job ends: Complete, or Failed once its retries are spent (a seal has none)
      ended=$(kubectl get job "$job" -o jsonpath="{range .status.conditions[?(@.status==\"True\")]}{.type} {end}")
      case "$ended" in *Complete*) exit 0 ;; *Failed*) break ;; esac; sleep 3
    done
    log=$(kubectl logs "job/$job" -c seal 2>/dev/null); echo "$log"
    case "$log" in *"OpenBao is sealed"*) exit 0 ;; esac; exit 1' \
    || fail "the backup job didn't complete"
  echo "Backup of $day, on the server in /var/backups/insys:"
  on_server "ls -l /var/backups/insys | awk '/$day/ {print \"  \" \$NF \", \" \$5 \" bytes\"}'"
  for db in insys keycloak; do
    items=$(on_server "timeout 600 kubectl exec -i insys-postgres-0 -- sh -c 'cat > /tmp/list.dump && pg_restore --list /tmp/list.dump | grep -vc \"^;\"; rm -f /tmp/list.dump' \
      < /var/backups/insys/$day-$db.dump") || true
    [[ $items =~ ^[1-9][0-9]*$ ]] || fail "$day-$db.dump didn't list as a pg_dump archive (got: ${items:-nothing})"
    echo "  $day-$db.dump lists $items items"
  done
  echo "  $day-openbao.tar.gz holds $(on_server "tar -tzf /var/backups/insys/$day-openbao.tar.gz | wc -l") entries"
  echo "Counts now: $(counts)"
  storage_check
  kms_check
}

# Restores the nightly backup of PREVIEW_BACKUP_DAY (yyyy-mm-dd): both databases, then OpenBao's volume. OpenBao comes back sealed, so SSH
# is left open from Ade's address for him to unseal it with the key of the OpenBao the backup came from; then backup_now checks it all.
restore() {
  local day=${PREVIEW_BACKUP_DAY:-}
  [[ $day =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}$ ]] || fail "set backup_day to the backup's date, yyyy-mm-dd"
  echo "Before the restore: $(counts)"
  on_server "DAY='$day' bash -s" <<'EOF'
set -euo pipefail
b=/var/backups/insys
for f in "$b/$DAY-insys.dump" "$b/$DAY-keycloak.dump" "$b/$DAY-openbao.tar.gz"; do [ -s "$f" ] || { echo "There's no $f."; exit 1; }; done
kubectl scale deploy/insys-api deploy/insys-keycloak --replicas=0 >/dev/null
kubectl wait --for=delete pod -l 'app.kubernetes.io/name in (api, keycloak)' --timeout=300s >/dev/null 2>&1 || true
for db in insys keycloak; do
  # Dropped and made again from the dump (--create brings its settings and grants), not --clean: --clean can't drop a partition's
  # inherited constraints, and left 240 errors on a seeded INSYS database in rehearsal; drop-and-create left none, with the same grants
  # and row-level security policies.
  kubectl exec insys-postgres-0 -- psql -U insys_owner -d postgres -qc "DROP DATABASE IF EXISTS $db WITH (FORCE)"
  if ! kubectl exec -i insys-postgres-0 -- pg_restore -U insys_owner -d postgres --create < "$b/$DAY-$db.dump" 2> "/tmp/restore-$db.err"; then
    echo "$db: pg_restore reported $(grep -c 'error:' "/tmp/restore-$db.err") error(s); the first: $(grep -m1 'error:' "/tmp/restore-$db.err" | cut -c1-200)"
    exit 1
  fi
  echo "$db: restored from $DAY."
done
kubectl scale statefulset/insys-openbao --replicas=0 >/dev/null
kubectl wait --for=delete pod/insys-openbao-0 --timeout=300s >/dev/null 2>&1 || true
kubectl delete pod insys-openbao-restore --ignore-not-found --wait=true >/dev/null
kubectl apply -f - >/dev/null <<POD
apiVersion: v1
kind: Pod
metadata: {name: insys-openbao-restore}
spec:
  restartPolicy: Never
  containers:
    - name: restore
      image: busybox:1.37
      command: [sh, -c, 'set -e; find /openbao -mindepth 1 -delete; tar -C /openbao -xzf /backup/$DAY-openbao.tar.gz; echo "OpenBao: its volume restored from $DAY."']
      volumeMounts: [{name: openbao, mountPath: /openbao}, {name: backup, mountPath: /backup, readOnly: true}]
  volumes:
    - {name: openbao, persistentVolumeClaim: {claimName: data-insys-openbao-0}}
    - {name: backup, hostPath: {path: /var/backups/insys, type: Directory}}
POD
for _ in $(seq 1 60); do phase=$(kubectl get pod insys-openbao-restore -o jsonpath='{.status.phase}'); case "$phase" in Succeeded|Failed) break ;; esac; sleep 3; done
kubectl logs insys-openbao-restore | tail -n 2; kubectl delete pod insys-openbao-restore --wait=false >/dev/null
[ "$phase" = Succeeded ] || { echo "OpenBao's volume wasn't restored."; exit 1; }
kubectl scale statefulset/insys-openbao --replicas=1 >/dev/null && kubectl rollout status statefulset/insys-openbao --timeout=600s >/dev/null
kubectl scale deploy/insys-keycloak deploy/insys-api --replicas=1 >/dev/null
kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null
EOF
  echo "After the restore: $(counts)"
}

# Where the nightly backup's seal alert goes: PREVIEW_ALERT_TO (a secret Ade sets), with the realm's relay and sender. On the server only, from
# stdin; the address is never on a command line or in the log. Unset, the job still fails on a seal, and the run summary says no email goes.
alert_secret() {
  jq -nc --arg to "${PREVIEW_ALERT_TO:-}" --argjson smtp "$smtp" --arg helo "$PREVIEW_DOMAIN" \
    '{apiVersion: "v1", kind: "Secret", metadata: {name: "insys-alert"}, type: "Opaque",
      stringData: {to: $to, from: $smtp.from, relay: "\($smtp.host):\($smtp.port)", helo: $helo}}' \
    | on_server "kubectl apply -f - >/dev/null"
  alert_note
}
# The run summary's word on the seal alert. The address reaches the server only through alert_secret, in provision, upgrade and reset.
alert_note() {
  if [ -n "${PREVIEW_ALERT_TO:-}" ]; then
    summary "**Seal alert:** PREVIEW_ALERT_TO is set. A change to it takes effect on the server at the next provision, upgrade or reset."
  else
    summary "**No seal alert address:** PREVIEW_ALERT_TO isn't set, so a seal fails the nightly backup on the server only, and check shows it. Once set, it takes effect at the next provision, upgrade or reset."
  fi
}

# Security updates stay automatic; restarts and reboots don't (Ade, 14 November). unattended-upgrades and apt's daily timers stay on, with
# Ubuntu's own settings (security updates only); automatic reboot is false, and needrestart lists and restarts nothing, k3s included. check
# reports a pending reboot and what needrestart lists, so Ade can plan one. os-update applies everything else. k3s's own unit still restarts
# it if it crashes (Restart=always), which keeps its containers, OpenBao's included, running.
os_policy() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'set -e
    rm -f /etc/apt/apt.conf.d/99insys-no-automatic
    cat > /etc/apt/apt.conf.d/99insys-no-automatic-reboot <<EOF
// INSYS Preview (Ade, 14 November 2026): security updates apply themselves; the server never reboots itself for them.
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
Unattended-Upgrade::Automatic-Reboot "false";
EOF
    mkdir -p /etc/needrestart/conf.d
    cat > /etc/needrestart/conf.d/99insys.conf <<EOF
# INSYS Preview (Ade, 14 November 2026): list what needs a restart, restart nothing, k3s included.
\$nrconf{restart} = "l";
\$nrconf{override_rc}{qr(^k3s)} = 0;
EOF
    systemctl enable --now apt-daily.timer apt-daily-upgrade.timer >/dev/null 2>&1 || true
    echo "Server policy: unattended security updates $(apt-config dump | sed -n "s/^APT::Periodic::Unattended-Upgrade \"\(.*\)\";/\1/p"), automatic reboot $(apt-config dump | sed -n "s/^Unattended-Upgrade::Automatic-Reboot \"\(.*\)\";/\1/p"), apt timers $(systemctl is-enabled apt-daily.timer apt-daily-upgrade.timer 2>/dev/null | sort -u | paste -sd/ -), needrestart lists only."'
}

# What would need a restart or a reboot, for Ade to plan one: /var/run/reboot-required (and the packages that set it), a newer kernel waiting,
# and the services needrestart lists. Nothing is restarted.
pending_restarts() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'if [ -f /var/run/reboot-required ]; then printf "reboot pending (%s)" "$(paste -sd, /var/run/reboot-required.pkgs 2>/dev/null)"; else printf "no reboot pending"; fi
    nr=$(NEEDRESTART_MODE=l needrestart -b -r l 2>/dev/null)
    case "$nr" in *"NEEDRESTART-KSTA: "[23]*) printf "; a newer kernel is installed" ;; esac
    svc=$(printf "%s\n" "$nr" | sed -n "s/^NEEDRESTART-SVC: //p" | paste -sd, -)
    printf "; needrestart lists: %s\n" "${svc:-nothing}"'
}

# The server's packages, all of them (security updates already apply themselves), with nothing restarted or rebooted. A reboot restarts
# OpenBao, which comes back sealed: that is Ade's call, with the unseal key at hand. k3s isn't an apt package, so this doesn't change it.
os_update() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'set -e; export DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=l NEEDRESTART_SUSPEND=1
    apt-get update -qq
    before=$(dpkg-query -W -f "\${Package} \${Version}\n" | sort)
    apt-get -y -qq -o Dpkg::Options::=--force-confold upgrade >/dev/null
    after=$(dpkg-query -W -f "\${Package} \${Version}\n" | sort)
    changed=$(comm -13 <(echo "$before") <(echo "$after"))
    echo "Packages updated: $(printf "%s" "$changed" | grep -c . || true)"; printf "%s\n" "$changed" | sed -n "1,80s/^/  /p"
    needrestart -b -r l 2>/dev/null | sed -n "s/^NEEDRESTART-SVC: /Needs a restart (not done): /p; s/^NEEDRESTART-KSTA: 1$/Kernel: current/p; s/^NEEDRESTART-KSTA: [23]$/Kernel: a newer one is installed, used after a reboot/p"
    if [ -f /var/run/reboot-required ]; then echo "A reboot is needed ($(paste -sd, /var/run/reboot-required.pkgs 2>/dev/null)). Not done: a reboot seals OpenBao."; else echo "No reboot is needed."; fi'
}

# The rebuild plan's 0A.2 (Ade, 20 November 2026): the pending reboot, only through this workflow's approved preview environment. It refuses unless
# today's backup is on the server (0A.1 first), reboots with systemctl (a clean shutdown, recorded in the journal with this run's id), waits for a new
# boot, then checks it: the boot time and kernel, what still waits for a reboot, the node, and every pod's state. OpenBao comes back sealed, as after
# any reboot; that is reported, not a failure, as the reset replaces it. Nothing else is changed.
reboot_server() {
  local day before kernel after
  day=$(date -u +%F)
  on_server "for f in $day-insys.dump $day-keycloak.dump $day-openbao.tar.gz; do [ -s /var/backups/insys/\$f ] || exit 1; done" \
    || fail "no backup of $day on the server: run backup first (the rebuild plan's 0A.1), then reboot"
  before=$(on_server 'uptime -s'); kernel=$(on_server 'uname -r')
  echo "Before: booted $before, kernel $kernel; $(pending_restarts)"
  on_server "logger -t insys-preview 'reboot by preview.sh, run ${GITHUB_RUN_ID:-unknown}'; systemd-run --on-active=5 --unit=insys-preview-reboot systemctl reboot >/dev/null" \
    || fail "the reboot couldn't be scheduled"
  echo "Reboot scheduled; waiting for the server to come back."
  for _ in $(seq 1 120); do   # up to 10 minutes for a new boot
    sleep 5
    after=$(on_server 'uptime -s' 2>/dev/null) || continue
    [ "$after" != "$before" ] && break
  done
  [ -n "${after:-}" ] && [ "$after" != "$before" ] || fail "the server didn't come back with a new boot within 10 minutes (last boot seen: ${after:-none})"
  echo "After: booted $after, kernel $(on_server 'uname -r') (was $kernel); $(pending_restarts)"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'kubectl wait --for=condition=Ready node --all --timeout=600s >/dev/null' || fail "the k3s node wasn't Ready within 10 minutes of the boot"
  # Every pod Running and ready, or Succeeded; OpenBao is left out of the wait, as it comes back sealed and so not ready.
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'for _ in $(seq 1 120); do
      waiting=$(kubectl get pods -A --no-headers -o custom-columns="NS:.metadata.namespace,POD:.metadata.name,PHASE:.status.phase,READY:.status.containerStatuses[*].ready" \
        | awk "\$2 !~ /openbao/ && \$3 != \"Succeeded\" && (\$3 != \"Running\" || \$4 ~ /false/)")
      [ -z "$waiting" ] && exit 0; sleep 5
    done
    printf "Not back within 10 minutes:\n%s\n" "$waiting"; exit 1' || fail "pods didn't come back after the reboot"
  echo "k3s: the node is Ready and every pod is back."
  on_server 'kubectl get pods -A --no-headers -o custom-columns="POD:.metadata.name,PHASE:.status.phase,RESTARTS:.status.containerStatuses[*].restartCount"' | sed 's/^/  /'
  echo "OpenBao: $(openbao_state || echo "didn't answer") (sealed is expected after a reboot; the reset replaces it)."
  summary "Reboot: booted $before, now $after; kernel $kernel, now $(on_server 'uname -r'). Node Ready, every pod back. OpenBao: $(openbao_state || echo "didn't answer")."
}

# Read only: what rebooted the server or restarted k3s. The boots, the reboot records, unattended-upgrades' and apt's logs for the last 14
# days, needrestart's lines in apt's log, and the journal's system lines around each boot and k3s's last start; then Hetzner's own record
# of actions on the server (a reboot or reset from its API or console is there). The repository is public, so only system lines are read:
# systemd, logind, the kernel, the package tools and k3s's start and stop, never an application's log, a session's address or a command line.
diagnose() {
  local id
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'since=$(date -u -d "-14 days" +%F)
    echo "== Now: $(date -u "+%F %T") UTC; booted $(uptime -s); k3s started $(systemctl show k3s -p ActiveEnterTimestamp --value)"
    echo "== Journal storage: $( [ -d /var/log/journal ] && echo persistent || echo "volatile, so earlier boots are not kept")"
    echo "== Boots"; journalctl --list-boots --no-pager 2>/dev/null | tail -n 12
    echo "== Reboots and shutdowns (wtmp)"; last -x -F reboot shutdown 2>/dev/null | grep -v "^$" | head -n 12
    echo "== Automatic updates as set now"
    apt-config dump | grep -E "^(APT::Periodic::(Update-Package-Lists|Unattended-Upgrade)|Unattended-Upgrade::Automatic-Reboot(-Time)?) "
    systemctl list-timers apt-daily.timer apt-daily-upgrade.timer --all --no-pager 2>/dev/null | sed -n "1,4p"
    grep -hE "^[[:space:]]*\\\$nrconf\{(restart|kernelhints)\}" /etc/needrestart/needrestart.conf /etc/needrestart/conf.d/*.conf 2>/dev/null | sed "s/^/needrestart: /"
    echo "== unattended-upgrades since $since"
    zcat -f /var/log/unattended-upgrades/unattended-upgrades.log* 2>/dev/null | awk -v s="$since" "substr(\$0,1,10) >= s" | grep -vE " DEBUG " | sort | tail -n 60 | cut -c1-300
    echo "== apt runs since $since"
    zcat -f /var/log/apt/history.log* 2>/dev/null | awk -v s="$since" "/^Start-Date: /{p = (\$2 >= s)} p && /^(Start-Date|Commandline|Requested-By|End-Date):/" | cut -c1-200 | tail -n 60
    echo "== needrestart and reboot lines in the apt term log since $since"
    zcat -f /var/log/apt/term.log* 2>/dev/null | awk -v s="$since" "/^Log started: /{p = (\$3 >= s)} p && (/^Log started/ || tolower(\$0) ~ /restart|reboot|k3s|kernel/)" | cut -c1-200 | tail -n 60
    window() { # from, to, title: the system lines of the journal, no sessions or addresses
      echo "== Journal, $3 ($1 to $2 UTC)"
      journalctl --no-pager --utc -o short-iso --since "$1" --until "$2" -t systemd -t systemd-logind -t systemd-shutdown -t kernel -t unattended-upgrade \
        -t unattended-upgrades-shutdown -t needrestart -t apt.systemd.daily -t cloud-init 2>/dev/null \
        | grep -vE "session|Session|user@|from [0-9a-f:.]+|ssh" | tail -n 50 | cut -c1-220
      journalctl --no-pager --utc -o short-iso --since "$1" --until "$2" -u k3s 2>/dev/null \
        | grep -E "k3s.service|Stopping|Stopped|Starting|Started|signal|shutting down" | grep -vE "msg=|level=" | tail -n 15 | cut -c1-220
    }
    for boot in $(journalctl --list-boots --no-pager -o json 2>/dev/null | jq -r ".[-5:][] | .first_entry" 2>/dev/null); do
      t=$(date -u -d "@$((boot / 1000000))" "+%F %T")
      window "$(date -u -d "$t 25 minutes ago" "+%F %T")" "$(date -u -d "$t 2 minutes" "+%F %T")" "before and at the boot of $t"
    done
    k=$(date -u -d "$(systemctl show k3s -p ActiveEnterTimestamp --value)" "+%F %T")
    window "$(date -u -d "$k 25 minutes ago" "+%F %T")" "$(date -u -d "$k 2 minutes" "+%F %T")" "before and at the last start of k3s, $k"'
  echo "== Hetzner's actions on the server (newest first)"
  id=$(hcloud server describe "$name" -o format='{{.ID}}')
  printf 'header = "Authorization: Bearer %s"\n' "$HCLOUD_TOKEN" \
    | curl -sS --fail-with-body -K - "https://api.hetzner.cloud/v1/servers/$id/actions?sort=started:desc&per_page=25" \
    | jq -r '.actions[] | "\(.started)  \(.command)  \(.status)"'
}

# A connection with one given key only, nothing else offered: for rotate-ssh-key, to prove which key the server accepts.
ssh_with() { # key file, then the command
  local with=$1; shift
  ssh -i "$with" -o IdentitiesOnly=yes -o BatchMode=yes -o PreferredAuthentications=publickey -o StrictHostKeyChecking=accept-new \
    -o UserKnownHostsFile="$RUNNER_TEMP/known_hosts" -o ConnectTimeout=20 "root@$(address)" "$@"
}
fingerprint_of() { ssh-keygen -l -f "$1" | awk '{print $2, $NF}'; }

# The SSH key, replaced (Ade, 14 November: PREVIEW_SSH_KEY was exposed on 13 November). The old key connects and adds the new key's public
# half; a second connection with the new key alone must work, or the run stops with the old key still in place; then, over the new key,
# every other key goes from every authorized_keys on the server, root's and any user's, and the old key is shown refused; then Hetzner's
# ssh-key object is made again with the new public key, under the same name, for a rebuild or rescue. Fingerprints only are printed, never
# a key. Afterwards Ade puts the new key in PREVIEW_SSH_KEY, deletes PREVIEW_SSH_KEY_NEW, and runs check.
rotate_ssh_key() {
  local new="$RUNNER_TEMP/preview-ssh-new" pub old_fp new_fp files
  : "${PREVIEW_SSH_KEY_NEW:?set the secret PREVIEW_SSH_KEY_NEW in the Environment preview to the new private key}"
  install -m 600 /dev/null "$new"
  printf '%s\n' "$PREVIEW_SSH_KEY_NEW" > "$new"
  pub=$(ssh-keygen -y -P '' -f "$new" 2>/dev/null) || fail "PREVIEW_SSH_KEY_NEW doesn't parse as an unencrypted private key"
  printf '%s\n' "$pub" > "$new.pub"
  ssh-keygen -y -P '' -f "$key" > "$key.pub" 2>/dev/null || fail "PREVIEW_SSH_KEY doesn't parse as an unencrypted private key"
  old_fp=$(fingerprint_of "$key.pub"); new_fp=$(fingerprint_of "$new.pub")
  echo "Old key (PREVIEW_SSH_KEY): $old_fp"
  echo "New key (PREVIEW_SSH_KEY_NEW): $new_fp"
  [ "$old_fp" != "$new_fp" ] || fail "PREVIEW_SSH_KEY_NEW is the same key as PREVIEW_SSH_KEY"

  # Where sshd reads keys from, and the fingerprints there now.
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  files='for f in /root/.ssh/authorized_keys /root/.ssh/authorized_keys2 /home/*/.ssh/authorized_keys /home/*/.ssh/authorized_keys2; do [ -f "$f" ] && echo "$f"; done
    sshd -T 2>/dev/null | sed -n "s/^authorizedkeysfile //p" | tr " " "\n" | sed "s#%u#root#g; s#%h#/root#g" | grep "^/" | while read -r f; do [ -f "$f" ] && echo "$f"; done; true'
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  ssh_with "$key" 'c=$(sshd -T 2>/dev/null | sed -n "s/^authorizedkeyscommand //p"); [ -z "$c" ] || [ "$c" = none ] || echo "Note: sshd also asks an AuthorizedKeysCommand, which this run does not change."'
  echo "Keys on the server before:"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  ssh_with "$key" "for f in \$($files); do echo \"  \$f\"; ssh-keygen -l -f \"\$f\" 2>/dev/null | awk '{print \"    \" \$2, \$NF}'; done"

  # 1. The new key added with the old one, from stdin (a public key, but never on a command line either).
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  ssh_with "$key" 'mkdir -p /root/.ssh && chmod 700 /root/.ssh && touch /root/.ssh/authorized_keys && chmod 600 /root/.ssh/authorized_keys
    read -r line; grep -qxF "$line" /root/.ssh/authorized_keys || printf "%s\n" "$line" >> /root/.ssh/authorized_keys' < "$new.pub"
  # 2. The new key alone, on a second connection.
  ssh_with "$new" true || fail "The new key wasn't accepted on a connection of its own. Nothing was removed: the old key still works, and Hetzner's key is unchanged."
  echo "The new key connects on its own."
  # 3. Every other key removed, over the new key: root's file holds only the new key, every other file none.
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  ssh_with "$new" "read -r line; for f in \$($files); do if [ \"\$f\" = /root/.ssh/authorized_keys ]; then printf '%s\n' \"\$line\" > \"\$f\"; else : > \"\$f\"; fi; done" < "$new.pub"
  echo "Keys on the server after:"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  ssh_with "$new" "for f in \$($files); do echo \"  \$f\"; ssh-keygen -l -f \"\$f\" 2>/dev/null | awk '{print \"    \" \$2, \$NF}'; done"
  if ssh_with "$key" true 2>/dev/null; then fail "The old key is still accepted after the removal: check sshd's AuthorizedKeysFile and AuthorizedKeysCommand"; fi
  echo "The old key is refused."
  ssh_with "$new" true || fail "The new key stopped connecting after the removal"
  # 4. Hetzner's ssh-key object, made again with the new public key under the same name.
  hcloud ssh-key delete "$name" >/dev/null 2>&1 || true
  hcloud ssh-key create --name "$name" --public-key "$pub" >/dev/null
  echo "Hetzner's ssh-key $name: $(hcloud ssh-key describe "$name" -o format='{{.Fingerprint}}') (MD5, as Hetzner shows it)"
  key=$new   # the rest of this run (closing SSH) uses the new key
  summary "**The SSH key is replaced:** the server and Hetzner accept only $new_fp. Now put the new private key in PREVIEW_SSH_KEY, delete PREVIEW_SSH_KEY_NEW, and run check."
}

# What a first provision needs, checked without creating or changing anything: pass or fail per item, and no secret in the output. Each item
# returns its own status, as set -e doesn't apply inside the if that runs it.
check() {
  local failed=0 out
  item() { # label, then the check; its output says what was found
    local label=$1; shift
    if out=$("$@" 2>&1); then echo "PASS  $label: $out"; else echo "FAIL  $label: ${out:-no detail}"; failed=1; fi
  }
  item "Hetzner token" check_token
  item "$server_type in $location" check_server
  item "PREVIEW_SSH_KEY" check_ssh_key
  item "PREVIEW_AGE_RECIPIENT" check_age
  item "PREVIEW_CONSOLE_PULL_TOKEN" check_pull
  local changed="Nothing was created or changed."
  if hcloud server describe "$name" >/dev/null 2>&1; then   # once provisioned: OpenBao, over SSH for this runner, closed again at the end
    ssh_key
    trap close_ssh EXIT
    open_ssh "${RUNNER_IP:?}"
    item "OpenBao" check_openbao
    item "Restarts and reboots" pending_restarts
    item "Memory" memory_use
    changed="Nothing was created. SSH was opened for this runner only, and is closed at the end with any other SSH rule (open-ssh's too)."
  fi
  alert_note
  [ "$failed" = 0 ] || fail "At least one check failed: see FAIL above. $changed"
  echo "Every check passed. $changed"
}
# Memory on the server, read only (the rebuild plan's step 0.5, Ade, 19 November 2026): the server's own figures, then the cluster's per node and pod.
# kubectl top needs k3s's bundled metrics-server; if it doesn't answer, that is said, and the item still passes, as it only reports.
memory_use() {
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'printf "\n"; free -m
    printf "== nodes\n"; k3s kubectl top nodes 2>&1 || printf "kubectl top nodes did not answer (metrics-server)\n"
    printf "== pods, by memory\n"; k3s kubectl top pods -A --sort-by=memory 2>&1 || printf "kubectl top pods did not answer (metrics-server)\n"
    printf "== requests and limits of the insys release\n"
    k3s kubectl get pods -n default -o custom-columns="POD:.metadata.name,REQ:.spec.containers[*].resources.requests.memory,LIM:.spec.containers[*].resources.limits.memory" 2>&1'
}
check_openbao() {
  local state
  wait_for_ssh
  state=$(openbao_state) || { echo "the server didn't answer: ${state:-no detail}"; return 1; }
  echo "$state"
  [[ $state == "sealed false;"* ]]
}
check_token() {
  hcloud location list -o noheader -o columns=name >/dev/null || return 1
  echo "the API answers to it"
}
check_server() {
  local found
  [ -n "$location" ] && [ -n "$server_type" ] || { echo "PREVIEW_LOCATION and PREVIEW_SERVER_TYPE must both be set"; return 1; }
  # The server type's own locations, each with available: Hetzner's indicator of what can be created now, not a guarantee (changelog,
  # 1 April 2026; the datacenters' server_types it replaced are gone). Straight from the API, the token on curl's stdin.
  found=$(printf 'header = "Authorization: Bearer %s"\n' "$HCLOUD_TOKEN" \
    | curl -sS --fail-with-body -K - "https://api.hetzner.cloud/v1/server_types?name=$server_type" \
    | jq -r --arg l "$location" '.server_types[0] | if . == null then "no-type"
        else ([.locations[]? | select(.name == $l)][0]) as $at
          | if $at == null then "not-offered" elif $at.available then "yes" else "no" end end') || return 1
  case "$found" in
    yes) echo "available now (Hetzner's indicator, not a guarantee)" ;;
    no) echo "offered in $location but not available now"; return 1 ;;
    not-offered) echo "not offered in $location"; return 1 ;;
    *) echo "no server type $server_type"; return 1 ;;
  esac
}
check_ssh_key() {
  local file fingerprint
  [ -n "${PREVIEW_SSH_KEY:-}" ] || { echo "not set"; return 1; }
  file=$(mktemp "$RUNNER_TEMP/check-key.XXXXXX")
  printf '%s\n' "$PREVIEW_SSH_KEY" > "$file"
  # The public half's fingerprint and type only: public, and what Ade can match against the key on his machine.
  fingerprint=$(ssh-keygen -y -P '' -f "$file" 2>/dev/null | ssh-keygen -l -f - 2>/dev/null)
  rm -f "$file"
  [ -n "$fingerprint" ] || { echo "doesn't parse as an unencrypted private key"; return 1; }
  echo "a private key; its public half is $(awk '{print $NF, $2}' <<<"$fingerprint")"
}
check_age() {
  [ -n "${PREVIEW_AGE_RECIPIENT:-}" ] || { echo "not set"; return 1; }
  age -r "$PREVIEW_AGE_RECIPIENT" -o /dev/null </dev/null 2>/dev/null || { echo "age refuses it as a recipient"; return 1; }
  echo "age encrypts to it"
}
check_pull() {
  local image repo bearer code
  [ -n "${PREVIEW_CONSOLE_PULL_TOKEN:-}" ] || { echo "not set"; return 1; }
  image=$(sed -n 's/^  image: \(ghcr.io\/[^ ]*@sha256:[0-9a-f]*\).*/\1/p' "$here/../helm/insys/values.yaml")
  repo=${image#ghcr.io/}; repo=${repo%@*}
  # The token goes to curl as a config on stdin, not on its command line.
  bearer=$(printf 'user = "%s:%s"\n' "${PREVIEW_CONSOLE_PULL_USER:-babs76}" "$PREVIEW_CONSOLE_PULL_TOKEN" \
    | curl -s -K - "https://ghcr.io/token?scope=repository:$repo:pull" | jq -r '.token // empty')
  [ -n "$bearer" ] || { echo "ghcr.io gave no token for it (user ${PREVIEW_CONSOLE_PULL_USER:-babs76})"; return 1; }
  mask "$bearer"
  code=$(printf 'header = "Authorization: Bearer %s"\n' "$bearer" | curl -s -K - -o /dev/null -w '%{http_code}' \
    -H 'Accept: application/vnd.oci.image.index.v1+json, application/vnd.oci.image.manifest.v1+json, application/vnd.docker.distribution.manifest.v2+json' \
    "https://ghcr.io/v2/$repo/manifests/${image#*@}")
  [ "$code" = 200 ] || { echo "the pinned manifest answers HTTP $code"; return 1; }
  echo "reads the pinned manifest, $repo@${image#*@}"
}

# Keycloak's login theme (BR-168, Ade, 22 November 2026): the console's theme insys, put on the running Preview without a Helm upgrade, the
# images, the migrations, the seed or OpenBao (which stays sealed). Only Keycloak changes: a ConfigMap of the theme, a volume and mount on its
# Deployment (so it restarts once), the realm's loginTheme, a ConfigMap noting the theme before, and a temporary user for the check. Each
# matches what the chart renders, and both are marked as the release's, so a later upgrade or reset adopts them (docs/handover-backend.md).
theme_dir=/root/insys-keycloak-theme                     # on the server: this run's scripts and the rendered ConfigMap, replaced each run
theme_files=deploy/helm/insys/files/keycloak-theme       # in the checkout, from tools/sync-keycloak-theme.sh
theme_note=insys-keycloak-theme-previous                 # on the server: the login theme before keycloak-theme set insys
theme_user=""                                            # the temporary user while it exists
theme_pending=""                                         # yes while the realm has insys and the check hasn't passed: the exit sets it back
theme_previous=""                                        # the login theme to go back to; empty is Keycloak's default
theme_version=""                                         # Keycloak's version as preflight found it, for the summary

# A script of deploy/keycloak shipped to $theme_dir, run on the server with Keycloak's admin password first on its stdin, from insys-secrets
# (it never leaves the server), then whatever this side sends: kc_input for a second line (the temporary user's password), kc_run for none.
kc_input() { # script, then its arguments
  local script=$1; shift
  on_server "{ kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d; echo; cat; } | $theme_dir/keycloak/$script $(printf '%q ' "$@")"
}
kc_run() { kc_input "$@" </dev/null; }
shown_theme() { if [ -n "$1" ]; then printf '%s' "$1"; else printf '(default)'; fi; }

# The theme in the checkout must be exactly the approved files (files/keycloak-theme/insys.sha256, Ade, 22 November 2026), before SSH opens.
theme_in_checkout() {
  [ -f "$theme_files/insys/login/theme.properties" ] && [ -s "$theme_files/insys.commit" ] \
    || fail "the checkout has no Keycloak theme: run tools/sync-keycloak-theme.sh with the console's commit, merge it, then run this on that commit"
  tools/sync-keycloak-theme.sh --check || fail "the checkout's theme isn't exactly the approved files: nothing was changed"
  echo "Preflight: the theme is in the checkout, from the console's commit $(cat "$theme_files/insys.commit"):"
  (cd "$theme_files/insys" && find . -type f | sed 's#^\./#  #' | LC_ALL=C sort)
}

# The scripts, and for keycloak-theme the theme's ConfigMap as the chart renders it (templates/keycloak-theme.yaml, with the Preview's values),
# the checksum the chart puts on Keycloak's Deployment and the approved list. Rendered here with the same helm as the server's and CI's, so it
# is the chart's own encoding; only these files go to the server, to $theme_dir, not the chart in /root/insys. The server's theme-mount.sh
# checks every shipped file's sha256 against the approved list before it applies anything.
theme_sum=""
theme_ship() { # with-theme, for keycloak-theme
  local dir="$RUNNER_TEMP/keycloak-theme"
  rm -rf "$dir" && mkdir -p "$dir/keycloak"
  cp deploy/keycloak/realm-login-theme.sh deploy/keycloak/theme-check-user.sh deploy/keycloak/theme-mount.sh "$dir/keycloak/"
  if [ "${1:-}" = with-theme ]; then
    # shellcheck disable=SC2086 # chart_set is chart()'s --set arguments, split into words as there
    render_chart() { docker run --rm -v "$PWD/deploy:/deploy:ro" -w /deploy "alpine/helm:${helm_version#v}" template insys helm/insys -f preview/values.yaml \
      $chart_set --show-only "$1"; }
    render_chart templates/keycloak-theme.yaml > "$dir/keycloak-theme.yaml" || fail "the chart didn't render the theme's ConfigMap"
    theme_sum=$(render_chart templates/keycloak.yaml | sed -n 's/^ *checksum\/keycloak-theme: \([0-9a-f]\{64\}\)$/\1/p')
    [ -n "$theme_sum" ] || fail "the chart rendered no checksum/keycloak-theme on Keycloak's Deployment"
    cp "$theme_files/insys.commit" "$theme_files/insys.sha256" "$dir/"
  fi
  tar -C "$dir" -cz . | on_server "rm -rf $theme_dir && mkdir -p $theme_dir && tar -C $theme_dir -xz"
}

# Read only: Keycloak rolled out and ready, its realm answering 200 inside the cluster, and its version 26.7.5, which the theme was made and
# checked for: the image tag on the Deployment, and the version the running server reports itself, both from its version.txt and its admin
# API. Anything else stops the run before it changes anything; any Keycloak upgrade must test the theme again first.
theme_preflight() {
  local image file api
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'kubectl rollout status deploy/insys-keycloak --timeout=120s >/dev/null && [ "$(kubectl get deploy insys-keycloak -o jsonpath="{.status.readyReplicas}")" -ge 1 ]' \
    || fail "deploy/insys-keycloak isn't rolled out and ready: nothing was changed"
  echo "Preflight: deploy/insys-keycloak is rolled out and ready."
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server "$close_port_sh"'
    close_port 18082 || exit 1
    (nohup kubectl port-forward svc/insys-keycloak 18082:8080 >/tmp/forward-theme.log 2>&1 &)
    for _ in $(seq 1 30); do code=$(curl -s -o /dev/null -w "%{http_code}" http://127.0.0.1:18082/realms/insys); [ "$code" = 200 ] && break; sleep 1; done
    close_port 18082 || true
    echo "Preflight: /realms/insys inside the cluster answers HTTP $code."; [ "$code" = 200 ]' || fail "Keycloak's realm insys didn't answer 200 inside the cluster: nothing was changed"
  image=$(on_server "kubectl get deploy insys-keycloak -o jsonpath='{.spec.template.spec.containers[0].name} {.spec.template.spec.containers[0].image}'")
  file=$(on_server "kubectl exec deploy/insys-keycloak -c keycloak -- cat /opt/keycloak/version.txt" || true)
  api=$(kc_run realm-login-theme.sh insys --version || true)
  theme_version="image ${image#keycloak }; the server reports \"${file:-nothing}\" (version.txt) and ${api:-nothing} (admin API)"
  echo "Preflight: Keycloak's version: $theme_version."
  [[ $image == "keycloak quay.io/keycloak/keycloak:26.7.5" ]] && [ "$file" = "Keycloak - Version 26.7.5" ] && [ "$api" = 26.7.5 ] \
    || fail "Keycloak isn't 26.7.5, the version the theme was made and checked for ($theme_version): nothing was changed. Test the theme on the new version first."
}

# The login theme now, noted on the server before it changes, so a revert later knows it. A rerun, with insys already set, keeps the first note.
theme_record() {
  local current note
  current=$(kc_run realm-login-theme.sh insys --show) || fail "couldn't read the realm's login theme: nothing was changed"
  [[ $current =~ ^[A-Za-z0-9._-]+$|^\(default\)$ ]] || fail "the realm's login theme reads \"$current\""
  [ "$current" = "(default)" ] && current=""
  note=$(on_server "kubectl get configmap $theme_note -o json 2>/dev/null" || true)
  if [ "$current" != insys ]; then
    on_server "kubectl create configmap $theme_note --from-literal=loginTheme=$current --from-literal=recordedAt=$(date -u +%FT%TZ) \
      --from-literal=run=${GITHUB_RUN_ID:-local} --dry-run=client -o yaml | kubectl apply -f - >/dev/null"
    theme_previous=$current
    echo "Previous login theme: $(shown_theme "$current"), recorded on the server in ConfigMap $theme_note."
  elif [ -n "$note" ]; then
    theme_previous=$(jq -r '.data.loginTheme // ""' <<<"$note")
    echo "The login theme is already insys; the one before, recorded by run $(jq -r '.data.run // "?"' <<<"$note") at $(jq -r '.data.recordedAt // "?"' <<<"$note"): $(shown_theme "$theme_previous")."
  else
    theme_previous=""
    echo "::warning::The login theme is already insys and nothing recorded the one before: a revert would set Keycloak's default."
  fi
}
theme_recorded() { # the recorded previous theme, or empty for none (Keycloak's default)
  local note
  note=$(on_server "kubectl get configmap $theme_note -o json 2>/dev/null" || true)
  if [ -n "$note" ]; then jq -r '.data.loginTheme // ""' <<<"$note"; fi
}

theme_set() { # the theme; empty for Keycloak's default
  kc_run realm-login-theme.sh insys "${1:---default}"
}

# Keycloak restarted, and waited for: production start caches themes, so it must start after the theme is mounted and before the login theme
# is set; and again after any revert (Ade, 22 November 2026), so no page comes from the cache of the theme just left.
theme_restart() { # why
  echo "Restarting Keycloak: $1."
  on_server "kubectl rollout restart deploy/insys-keycloak >/dev/null && kubectl rollout status deploy/insys-keycloak --timeout=900s >/dev/null"
}
# Back to the recorded theme, then a restart: on a failed check, and by keycloak-theme-revert.
theme_back() {
  theme_set "$theme_previous" && theme_restart "after setting the login theme back to $(shown_theme "$theme_previous")" && theme_pending=""
}

theme_cleanup() { # the temporary user: its one-time code credential, then the user, whatever happened
  [ -n "$theme_user" ] || return 0
  if kc_run theme-check-user.sh insys delete "$theme_user"; then
    theme_user=""
  else
    echo "::warning::The temporary user $theme_user couldn't be removed; the next keycloak-theme run removes it first, or remove it in Keycloak's admin console."
  fi
}

# The check (Ade's step 3): sign-in, two-factor setup and a one-time code, in a browser on this runner through Keycloak's public address, as
# a dedicated temporary Keycloak-only user, never an account the team uses (the sample accounts' passwords aren't on the server anyway). Its
# password is random, masked, and only on stdin; the browser reads the two-factor secret from the page, masks it and each code, and never
# prints them. Pass or fail per step, then per check: sign-in, two-factor setup, one-time code.
# PREVIEW_THEME_CHECK_URL points the browser at another Keycloak, for a rehearsal away from the Preview; the workflow never sets it.
theme_check() { # the login theme the pages must be served with
  local expect=$1 password status=0 tls=() issuer
  password=$(openssl rand -hex 24)
  mask "$password"
  : > "$RUNNER_TEMP/theme-check.txt"
  issuer=$(tls_probe "id.$PREVIEW_DOMAIN")
  if ! issued_by "$issuer" production; then
    tls=(--ignore-https-errors)
    echo "id.$PREVIEW_DOMAIN has no Let's Encrypt production certificate ($issuer): the browser accepts it for this check."
  fi
  theme_user="theme-check-${GITHUB_RUN_ID:-local}"
  printf '%s\n' "$password" | kc_input theme-check-user.sh insys create "$theme_user" || { echo "FAIL  the temporary user wasn't made"; theme_cleanup; return 1; }
  printf '%s\n' "$password" | node deploy/keycloak/theme-check.cjs --url "${PREVIEW_THEME_CHECK_URL:-https://id.$PREVIEW_DOMAIN}" --realm insys --username "$theme_user" \
    --theme "$expect" "${tls[@]}" | tee "$RUNNER_TEMP/theme-check.txt" || status=1
  theme_cleanup
  return "$status"
}
theme_check_summary() { # the three checks' results, then every step
  local results
  results=$(sed -n 's/^RESULT  \(.*\)$/- \1/p' "$RUNNER_TEMP/theme-check.txt" 2>/dev/null)
  summary "Keycloak's version: $theme_version."
  summary "${results:-- sign-in, two-factor setup, one-time code: not reached (FAIL)}"
  summary "$(grep -E '^(PASS|FAIL)  ' "$RUNNER_TEMP/theme-check.txt" 2>/dev/null | sed 's/^/    /' || echo "    no steps ran")"
}

# On any exit: the temporary user goes, and if insys is set but its check hasn't passed, the previous theme comes back with a restart; then
# SSH closes.
theme_unwind() { # the theme's temporary files gone, and the login theme set back if its check didn't pass; SSH stays open
  theme_cleanup || true
  if [ "$theme_pending" = yes ]; then
    echo "Setting the login theme back to $(shown_theme "$theme_previous"), as the check didn't pass."
    theme_back || echo "::error::The login theme couldn't be set back to $(shown_theme "$theme_previous") with a restart: run keycloak-theme-revert now."
  fi
}
theme_exit() { theme_unwind; close_ssh; }

keycloak_theme() {
  local at mounted
  theme_ship with-theme
  theme_preflight
  theme_record
  echo "Mounting the theme from the console's commit $(cat "$theme_files/insys.commit")."
  mounted=$(on_server "$theme_dir/keycloak/theme-mount.sh insys $theme_dir/keycloak-theme.yaml $theme_sum $theme_dir/insys.sha256") \
    || { printf '%s\n' "$mounted"; fail "the theme wasn't mounted; the login theme is unchanged"; }
  printf '%s\n' "$mounted"
  # The mount restarted Keycloak when it changed the Deployment; when it was already in place, Keycloak restarts here, so it surely starts
  # with the mounted files before the login theme names them.
  case "$mounted" in *"unchanged, no restart"*) theme_restart "so it starts with the mounted theme, before the login theme is set" ;; esac
  theme_pending=yes
  theme_set insys
  at=$(date -u '+%F %T UTC')
  if theme_check insys; then
    theme_pending=""
    summary "**Keycloak's login theme is insys**, set at $at, from the console's commit \`$(cat "$theme_files/insys.commit")\`. The check passed, as a temporary user (its one-time code and the user removed). Before it: $(shown_theme "$theme_previous") (recorded in ConfigMap $theme_note)."
    theme_check_summary
  else
    echo "The check failed: setting the login theme back to $(shown_theme "$theme_previous") and restarting Keycloak now."
    theme_back || true
    summary "**The login theme check failed**, so the login theme is back to $(shown_theme "$theme_previous") and Keycloak restarted (insys was set at $at, from the console's commit \`$(cat "$theme_files/insys.commit")\`). The theme stays mounted, harmless without the login theme."
    theme_check_summary
    fail "the login theme check failed (see FAIL above); the login theme is back to $(shown_theme "$theme_previous")"
  fi
}

keycloak_theme_revert() {
  local at
  theme_ship
  theme_preflight
  theme_previous=$(theme_recorded)
  theme_set "$theme_previous"
  at=$(date -u '+%F %T UTC')
  theme_restart "after setting the login theme back to $(shown_theme "$theme_previous")"
  if theme_check "${theme_previous:-keycloak.v2}"; then
    summary "**Keycloak's login theme is back to $(shown_theme "$theme_previous")**, set at $at, and Keycloak restarted. The check passed, as a temporary user (its one-time code and the user removed)."
    theme_check_summary
  else
    summary "**Keycloak's login theme is $(shown_theme "$theme_previous")**, set at $at, and Keycloak restarted, but **its check failed**."
    theme_check_summary
    fail "the check on the login theme $(shown_theme "$theme_previous") failed (see FAIL above)"
  fi
}

# What the upgrade replaces, read from the server (Ade, 3 December 2026). Twice a hand-set release_commit went stale after an upgrade (upgrade
# run 46602781233 on 1 December expected 9fd4bb1; french-upgrade run 46989723879 on 3 December expected 9bbf34d), so nothing here names a
# release any more. read_release takes it from the Helm release's own record: its last revision must be deployed, and the API image tag it
# set (image.api.tag, which the chart sets to the commit it deployed) must be a commit of this repository that this checkout descends from,
# so an upgrade never goes back. Before anything changes, this prints what is running and stops unless the server shows that release's:
#   - the database's applied migrations are exactly that commit's db/migrations, each with this checkout's checksum (DBA-017);
#   - every ready API pod reports that commit at GET /health/version on its management port (8081, inside the cluster only). Every
#     image since 0bc420e serves it; this replaced the assembly fingerprint the older images needed (api-fingerprint.py, removed).
release_commit=
release_name=
read_release() {
  local root got status tag
  root="$here/../.."
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  got=$(on_server 'export KUBECONFIG=/etc/rancher/k3s/k3s.yaml
    helm status insys -o json | jq -r ".info.status // empty"
    helm get values insys -o json | jq -r ".image.api.tag // empty"') || fail "couldn't read the Helm release: stopped before anything changed"
  status=$(sed -n 1p <<<"$got")
  tag=$(sed -n 2p <<<"$got")
  [ "$status" = deployed ] || fail "the Helm release's last revision is ${status:-unknown}, not deployed: stopped before anything changed"
  [[ "$tag" =~ ^[0-9a-f]{40}$ ]] || fail "the Helm release names no API commit (image.api.tag is '${tag}'): stopped before anything changed"
  git -C "$root" cat-file -e "$tag^{commit}" 2>/dev/null || git -C "$root" fetch -q --no-tags origin "$tag" 2>/dev/null \
    || fail "the Helm release's API commit $tag isn't in this repository: stopped before anything changed"
  git -C "$root" merge-base --is-ancestor "$tag" "$revision" \
    || fail "this checkout ($revision) doesn't descend from the release running ($tag): stopped before anything changed"
  release_commit=$tag
  release_name=${tag:0:7}
  echo "  The Helm release's API commit is $release_name, and $revision descends from it."
}
upgrade_counts() { echo "Counts after the upgrade: $(counts)"; }

# After the chart (Ade, 28 November 2026): the upgrade of 27 November (run 45986530877) migrated the database but never replaced the API, as
# its image tag and pod spec didn't change, so the upgrade check asked the old API. Now the run waits for the API's rollout, then every
# ready API pod must report this run's commit at GET /health/version on its management port (8081, inside the cluster only), or it stops
# before the upgrade check and anything after it.
api_commits() { # the ready API pods, one line each: "<pod IP> <commit>", or "<pod IP> HTTP <code>" when /health/version doesn't answer one
  local ips ip got commit
  ips=$(on_server "kubectl get pods -l app.kubernetes.io/name=api -o jsonpath='{range .items[?(@.status.containerStatuses[0].ready==true)]}{.status.podIP} {end}'")
  for ip in $ips; do
    got=$(on_server "curl -s --max-time 5 -w ' HTTP %{http_code}' http://$ip:8081/health/version" || true)
    commit=$(jq -r '.commit // empty' <<<"${got% HTTP *}" 2>/dev/null || true)
    if [ -n "$commit" ]; then echo "$ip $commit"; else echo "$ip HTTP ${got##* HTTP }"; fi
  done
}
api_reports() { # commit; true when there is a ready pod and every one reports it
  local lines
  lines=$(api_commits)
  [ -n "$lines" ] && ! cut -d' ' -f2- <<<"$lines" | grep -qvx -- "$1"
}
api_serves_revision() {
  local tries
  on_server "kubectl rollout status deploy/insys-api --timeout=900s >/dev/null" || fail "the API didn't roll out"
  for tries in $(seq 1 30); do
    if api_reports "$revision"; then
      echo "The API serving is $revision: every ready pod reports it at /health/version ($(api_commits | wc -l) pod(s))."
      return 0
    fi
    [ "$tries" -lt 30 ] && sleep 10
  done
  fail "the API serving isn't $revision: /health/version reports $(api_commits | tr '\n' ';' | sed 's/;$//' || true); stopped before the upgrade check"
}

# api-rollout (Ade, 28 November 2026): the Preview onto the API built from this commit. It stops before anything changes unless the database
# holds the Helm release's migrations with this checkout's checksums and the API running is the image upgrade run 45986530877 left (ca1bf2b's, image
# rollout_from_image). Then a backup, the images built with this commit's tag (so the API's pod spec changes and it rolls), the chart (the
# migrate job finds nothing new), the API's rollout and commit checked, the counts, the upgrade check and the certificates.
rollout_from_image=sha256:26b0e94e06cdb6d60c8ccad0b3e3c14fe1d963598e7aca00b247ba4cef48be71
api_rollout_from() {
  local running
  show_running
  read_release
  migrations_match
  running=$(on_server "kubectl get pods -l app.kubernetes.io/name=api -o jsonpath='{range .items[*]}{.status.containerStatuses[0].imageID} {end}'") || fail "couldn't read the running API's image"
  if ! grep -q -- "$rollout_from_image" <<<"$running" || grep -qv -- "$rollout_from_image" <<<"$(tr ' ' '\n' <<<"$running" | sed '/^$/d')"; then
    fail "the API running (${running:-none}) isn't the image the rollout expects ($rollout_from_image): stopped before anything changed"
  fi
  echo "  The API running is ${rollout_from_image#sha256:}, as expected; the database holds $release_name's migrations."
  echo "Counts before the rollout: $(counts)"
}
# What is running, printed (release, API, migrator, console).
show_running() {
  echo "Running now, before anything changes:"
  # shellcheck disable=SC2016 # it runs on the server, which expands it
  on_server 'export KUBECONFIG=/etc/rancher/k3s/k3s.yaml
    echo "  release: $(helm status insys -o json | jq -r "\"revision \(.version), \(.info.status), deployed \(.info.last_deployed)\"")"
    echo "  API: $(kubectl get deploy insys-api -o jsonpath="{.spec.template.spec.containers[0].image}"), running $(kubectl get pods -l app.kubernetes.io/name=api -o jsonpath="{range .items[*]}{.status.containerStatuses[0].imageID} {end}")"
    echo "  migrator: $(kubectl get jobs -l app.kubernetes.io/name=migrate -o jsonpath="{range .items[*]}{.metadata.name} {.spec.template.spec.containers[0].image} {.status.succeeded}; {end}")"
    echo "  console: $(kubectl get deploy insys-console -o jsonpath="{.spec.template.spec.containers[0].image}" 2>/dev/null || echo none)"' \
    || fail "couldn't read what is running"
}
# The database's applied migrations are exactly the release's db/migrations, each with this checkout's checksum, or the run stops.
migrations_match() {
  local applied expected root v file
  root="$here/../.."
  applied=$(printf '%s' "SELECT version || ' ' || checksum FROM public.schema_migration ORDER BY version" \
    | on_server "kubectl exec -i insys-postgres-0 -- psql -U insys_owner -d insys -At") || fail "couldn't read the applied migrations"
  expected=$(git -C "$root" ls-tree --name-only "$release_commit" db/migrations/ \
    | sed -n 's#^db/migrations/\(V0*\([0-9][0-9]*\)__.*\.sql\)$#\2 \1#p' | sort -n | while read -r v file; do
      if [ -f "$root/db/migrations/$file" ]; then echo "$v $(sha256sum "$root/db/migrations/$file" | cut -d' ' -f1)"; else echo "$v (not in this checkout)"; fi
    done)
  echo "  migrations applied: $(wc -l <<<"$applied"), the last V$(tail -n 1 <<<"$applied" | cut -d' ' -f1); $release_name's: $(wc -l <<<"$expected"), the last V$(tail -n 1 <<<"$expected" | cut -d' ' -f1)"
  [ -n "$expected" ] && [ "$applied" = "$expected" ] || {
    diff <(echo "$expected") <(echo "$applied") | head -n 10 | sed 's/^/    /'
    fail "the database's migrations aren't $release_name's, unchanged: stopped before anything changed"
  }
}
running_release() {
  show_running
  read_release
  migrations_match
  api_reports "$release_commit" \
    || fail "the API serving isn't $release_commit: /health/version reports $(api_commits | tr '\n' ';' | sed 's/;$//'); stopped before anything changed"
  echo "  The back end running is $release_name's: its migrations, and every ready API pod reports it at /health/version."
  echo "Counts before the upgrade: $(counts)"
}

# verify (Ade, 28 November 2026): after an upgrade, read only. Each item reports PASS or FAIL; the run fails if any does. Nothing is changed:
# HTTPS reads from the runner, kubectl reads, one read-only database session, and one API read as OFTZA's first administrator, signed in by
# impersonation as the upgrade check does (its Keycloak session ended at the end; no credential or client changed).
verify_authority_sql() {
  cat <<'SQL'
SET default_transaction_read_only = on;
BEGIN READ ONLY;
SELECT 'transaction read only: ' || current_setting('transaction_read_only');
SELECT 'authority in force today for ' || x.ty || ': ' || coalesce((SELECT string_agg(a.role_code || ' (v' || a.version || ', ' || a.created_by || ')', ', ' ORDER BY a.role_code)
    FROM workflow.cfg_delegation_and_approval_authority a WHERE a.tenant_id = (SELECT id FROM tenant.tenant WHERE tenant_code = 'OFTZA') AND a.transaction_type = x.ty
    AND a.record_status IN ('PUBLISHED', 'EFFECTIVE') AND a.effective_from <= current_date AND (a.effective_to IS NULL OR a.effective_to > current_date)), 'none')
  FROM unnest(ARRAY['COMMISSION_CLAWBACK_INVOICE', 'CREDIT_NOTE', 'DEAD_LETTER_DISCARD', 'DISCLOSURE_SETTING_CHANGE', 'PAYOUT_RETRY']) WITH ORDINALITY AS x(ty, n) ORDER BY x.n;
ROLLBACK;
SQL
}
verify_console() {
  local pinned running
  pinned=$(sed -n 's/^  image: \(ghcr.io\/[^ ]*@sha256:[0-9a-f]*\).*/\1/p' "$here/../helm/insys/values.yaml")
  running=$(on_server "kubectl get pods -l app.kubernetes.io/name=console -o jsonpath='{range .items[*]}{.status.containerStatuses[0].imageID} {end}'")
  echo "pinned ${pinned##*@}, running ${running:-none}"
  [ -n "$running" ] && ! grep -qv -- "${pinned##*@}" <<<"$(tr ' ' '\n' <<<"$running" | sed '/^$/d')"
}
verify_app() { # path, the client its config.json names
  local page config
  page=$(curl -sS --max-time 20 -w '\nHTTP %{http_code}' "https://$PREVIEW_DOMAIN$1") || return 1
  config=$(curl -sS --max-time 20 "https://$PREVIEW_DOMAIN${1%/}/config.json" | jq -r .keycloak.clientId 2>/dev/null || true)
  echo "https://$PREVIEW_DOMAIN$1: $(tail -n 1 <<<"$page"), config.json client ${config:-none}"
  [ "$(tail -n 1 <<<"$page")" = "HTTP 200" ] && grep -qi '<html' <<<"$page" && [ "$config" = "$2" ]
}
# The realm's clients require PKCE (S256, the realm file): a sign-in request without a challenge is answered by a redirect, not the sign-in
# page (verify run 46285902669: HTTP 302). This challenge (RFC 7636's example) is only for asking for the page; no code is ever exchanged with it.
verify_theme() {
  local page code pkce_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM
  page=$(curl -sS --max-time 20 -w '\nHTTP %{http_code}' \
    "https://id.$PREVIEW_DOMAIN/realms/insys/protocol/openid-connect/auth?client_id=insys-web&response_type=code&scope=openid&redirect_uri=https%3A%2F%2F$PREVIEW_DOMAIN%2F&code_challenge=$pkce_challenge&code_challenge_method=S256") || return 1
  code=$(tail -n 1 <<<"$page")
  if grep -q '/login/insys/' <<<"$page"; then echo "$code, the sign-in page's resources are the insys theme's"; return 0; fi
  echo "$code, the sign-in page names no insys theme resources (it shows: $(grep -o '/login/[a-z0-9.-]*/' <<<"$page" | sort -u | tr '\n' ' '))"
  return 1
}
verify_counts() { counts; }
verify_authority() {
  verify_authority_sql | on_server "kubectl exec -i insys-postgres-0 -- env PGOPTIONS='-c default_transaction_read_only=on' psql -U insys_owner -d insys -At -v ON_ERROR_STOP=1" \
    | sed -n 's/^authority in force today for //p' | tr '\n' ';'
}
verify_segregation() {
  local admin report code=0
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || { echo "building tools/Insys.Seed failed"; return 1; }
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --segregation-conflicts true --api http://127.0.0.1:18080 \
    --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  [ "$code" = 0 ] && grep -q ': none$' <<<"$report"
}
# The four report roles' Preview accounts (ops01, finmgr01, compl01, audit01), read only through the API by impersonation as the segregation read does:
# Reports in each menu, and GET /reports listing exactly the catalogue's reports for that role (tools/Insys.Seed --reports-menu; Ade, 29 November 2026).
verify_reports_menu() {
  local admin report code=0
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || { echo "building tools/Insys.Seed failed"; return 1; }
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --reports-menu true --api http://127.0.0.1:18080 \
    --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report" | tr '\n' ' '
  [ "$code" = 0 ]
}
verify() {
  local failed=0 out
  item() { # label, then the check; its output says what was found
    local label=$1; shift
    if out=$("$@" 2>&1); then echo "PASS  $label: $out"; else echo "FAIL  $label: ${out:-no detail}"; failed=1; fi
  }
  item "Certificates" check_tls
  item "Sign-in theme" verify_theme
  item "Console image" verify_console
  item "Back office" verify_app / insys-web
  item "Member portal" verify_app /member/ member-portal
  item "Row counts" verify_counts
  item "Segregation conflicts" verify_segregation
  item "Reports menu" verify_reports_menu
  echo "OFTZA's authority for the five approval types new since ca1bf2b (read only): $(verify_authority)"
  [ "$failed" = 0 ] || fail "At least one check failed: see FAIL above. Nothing was changed."
  echo "Every check passed. Nothing was changed."
}

# keycloak-admin-signins (confirm keycloak-admin-signins; Ade, 28 November 2026): read only. Who signed in as the master realm's admin since
# verify run 46111295910 started (it printed that admin's password), and what changed on the account: deploy/keycloak/admin-signins.sh on
# the server, GET requests only, the password on its stdin from insys-secrets (it never comes here). Then, for the upgrade check's question,
# which API is serving: its pod's start time, image and restarts, and the migrations applied. Nothing is changed.
signins_since=2026-11-28T10:19:00Z
admin_signins() {
  on_server "mkdir -p /root/insys-check && cat > /root/insys-check/admin-signins.sh && chmod 700 /root/insys-check/admin-signins.sh" < "$here/../keycloak/admin-signins.sh"
  echo "== The master realm's admin, since $signins_since"
  local status=0
  on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | /root/insys-check/admin-signins.sh insys $signins_since" || status=$?
  [ "$status" -ne 3 ] || fail "the sign-in check found use of admin that isn't INSYS's own runs (see its VERDICT above); nothing was changed"
  [ "$status" -eq 0 ] || fail "the read of Keycloak's master realm failed (exit $status); nothing was changed"
  echo "== The API serving now"
  on_server "kubectl get pods -l app.kubernetes.io/name=api -o json" \
    | jq -r '.items[] | "pod \(.metadata.name): started \(.status.startTime), image \(.status.containerStatuses[0].imageID), restarts \(.status.containerStatuses[0].restartCount)"'
  echo "release: $(on_server "KUBECONFIG=/etc/rancher/k3s/k3s.yaml helm history insys --max 3 -o json" | jq -r 'map("revision \(.revision) \(.status) \(.updated)") | join("; ")')"
  echo "migrations applied: $(echo "SELECT count(*) || ', the last V' || max(version) FROM public.schema_migration;" \
    | on_server "kubectl exec -i insys-postgres-0 -- env PGOPTIONS='-c default_transaction_read_only=on' psql -U insys_owner -d insys -At -v ON_ERROR_STOP=1")"
  summary "**keycloak-admin-signins** (read only): see the job log for the master realm admin's sign-ins and changes since $signins_since, and the API serving now. Nothing was changed."
}

# keycloak-events (confirm keycloak-events; Ade, 28 November 2026; IAM-006, register row 43): the master realm and the tenant realm insys
# store sign-in events and admin events with their details, their event types as Keycloak has them, for 90 days until the audit retention period (row 20) is decided,
# so a later check can see past sign-ins, not only live sessions. deploy/keycloak/realm-events.sh on the server, the admin password on its
# stdin from insys-secrets; it changes only those settings, keeps each realm's listeners, and reads them back. A new realm gets them from
# the realm file. Nothing else changes.
keycloak_events() {
  on_server "mkdir -p /root/insys-check && cat > /root/insys-check/realm-events.sh && chmod 700 /root/insys-check/realm-events.sh" < "$here/../keycloak/realm-events.sh"
  if on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | /root/insys-check/realm-events.sh insys master insys"; then
    summary "**Keycloak stores sign-in and admin events** (with details, 90 days) in the master realm and the tenant realm insys. Nothing else changed."
    return 0
  fi
  summary "**Setting Keycloak's events failed:** see the job log for which realm."
  fail "setting Keycloak's events failed"
}

# keycloak-locale (confirm keycloak-locale; French plan step 1, Ade, 2 December 2026): the realm insys as its realm file has it for languages,
# on the existing realm, which the chart's import never touches: internationalisation with en, fr and pt (NFR-022), en by default, and the console-locale
# scope (the locale claim in the ID token only) on the four console clients. deploy/keycloak/realm-locale.sh changes only those, reads them
# back, and fails on a console-locale scope that differs from the file's rather than changing it. No user, theme, other client or the access
# token's claims change. The master admin's password stays on the server, on the script's stdin.
keycloak_locale() {
  on_server "mkdir -p /root/insys-check && cat > /root/insys-check/realm-locale.sh && chmod 700 /root/insys-check/realm-locale.sh" < "$here/../keycloak/realm-locale.sh"
  on_server "cat > /root/insys-check/insys-realm.json" < "$here/../helm/insys/files/insys-realm.json"
  if on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | /root/insys-check/realm-locale.sh insys insys /root/insys-check/insys-realm.json"; then
    summary "**The sign-in page offers English and French** (English by default), and the console clients' ID tokens carry the language chosen there (console-locale). Nothing else changed."
    return 0
  fi
  summary "**Setting the realm's languages failed:** see the job log for which setting."
  fail "setting the realm's languages failed"
}

# rotate-keycloak-admin (confirm rotate-keycloak-admin; Ade, 28 November 2026): only the master realm admin's password changes, on the server
# (deploy/keycloak/admin-rotate.sh): a new one made there, set on Keycloak, proved, admin's other sessions ended, then put in insys-secrets'
# keycloakAdminPassword and proved again, so later runs sign in. The old one comes from insys-secrets on the script's stdin; neither value
# reaches this runner, a command line, a file or the log. A failed step sets the old password back on both. Nothing else changes.
rotate_keycloak_admin() {
  on_server "mkdir -p /root/insys-check && cat > /root/insys-check/admin-rotate.sh && chmod 700 /root/insys-check/admin-rotate.sh" < "$here/../keycloak/admin-rotate.sh"
  if on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d | /root/insys-check/admin-rotate.sh insys"; then
    summary "**The master realm admin's password is rotated.** Set on Keycloak, proved, admin's other sessions ended, and insys-secrets' keycloakAdminPassword holds it (proved by a sign-in). No value left the server."
    return 0
  fi
  summary "**The master realm admin's password rotation failed:** see the job log for which step, and what was set back."
  fail "the rotation failed: see above for what was set back"
}

# secure-and-rollout (Ade, 28 November 2026): the three Preview steps under one approval. Each runs only if the one before passed, and each
# result goes to the run's summary:
#   1. keycloak-admin-signins: stops if admin has a session or sign-in that isn't INSYS's own runs, or the read fails;
#   2. rotate-keycloak-admin, ending admin's sessions: a failure after it starts sets the old password back, as admin-rotate.sh does;
#   3. the API restart onto this run's commit (api-rollout's steps up to the counts): stops unless the rollout finishes and every ready pod
#      reports this commit at /health/version.
# A stop changes nothing more. The upgrade check isn't part of it (upgrade-check runs it, read only).
chain_step() { # number, what, then the command; prints and records PASS or FAIL in step_ok (yes or no)
  # The step runs in a subshell as a plain command, never inside an if, || or &&, where bash ignores set -e for everything it calls (the
  # test caught a failed chart carrying on): so set -e stops it at its first failure, and only then is its status read.
  local n=$1 what=$2 status; shift 2
  echo "== Step $n of ${chain_total:-3}: $what"
  set +e
  ( set -e; "$@" )
  status=$?
  set -e
  if [ "$status" -eq 0 ]; then
    step_ok=yes; echo "PASS  step $n: $what"; summary "**Step $n, $what: passed.**"
  else
    step_ok=no; echo "FAIL  step $n: $what"; summary "**Step $n, $what: failed** (see the job log). The run stopped here; nothing more was changed."
  fi
}
api_restart() { api_rollout_from; backup_now; images; pull_secret; chart; api_serves_revision; upgrade_counts; }
secure_and_rollout() {
  local n step_ok=no
  chain_step 1 "the master realm admin's sign-ins since $signins_since" admin_signins
  [ "$step_ok" = yes ] || { for n in 2 3; do summary "Step $n: not run."; done; fail "step 1 stopped the run"; }
  chain_step 2 "the master realm admin's password rotated, its sessions ended" rotate_keycloak_admin
  [ "$step_ok" = yes ] || { summary "Step 3: not run."; fail "step 2 stopped the run"; }
  chain_step 3 "the API restarted onto $revision, its rollout and /health/version confirmed" api_restart
  [ "$step_ok" = yes ] || fail "step 3 stopped the run"
  summary "All three steps passed: admin's sign-ins were INSYS's own, its password is rotated, and the API serving is $revision."
}

# french-upgrade (Ade, 2 December 2026): the French plan onto the Preview under one approval, four steps, each only after the one before passed,
# as secure-and-rollout. The French labels and error titles (R__function_catalogue.sql, R__error_message_translations.sql) and the API's
# changes reach the Preview only through an upgrade; french-oftza and api-rollout alone don't bring them.
#   1. upgrade to this commit: upgrade's own steps (the release check and backup first), so the API, the migrations and the pinned console;
#   2. keycloak-theme from the theme vendored in this commit (the console's main, with messages_fr.properties; BR-168), with its check;
#   3. french-oftza: OFTZA in English and French only, English the default, and its report names in French, maker and checker (Preview only);
#   4. verify, read only.
# The theme in the checkout is checked before anything changes. A stop changes nothing more; an upgrade that stopped at its upgrade check has
# already deployed (as upgrade itself), and the summary says which step stopped.
upgrade_after_release() { backup_now; os_policy; cluster; images; pull_secret; chart; api_serves_revision; upgrade_counts; upgrade_check; check_tls; }
upgrade_steps() { running_release; upgrade_after_release; }
# french-upgrade's step 1, safe to run again (Ade, 3 December 2026): after the release check, the upgrade is skipped when the Preview already
# runs what it would deploy: the Helm record's commit is this one, or the two differ only in files nothing deployed comes from: docs, the
# chart's tests, and GitHub workflows other than the Preview's. Nothing under deploy/preview/ is on that list: values.yaml goes to helm
# upgrade with -f, backup.yaml to kubectl apply, traefik.yaml to the cluster's manifests (ACME), and this script holds chart_set; nor is
# .github/workflows/preview.yml, which sets this script's environment. Then only the read-only checks run: counts, the upgrade check and
# the certificates. Anything else differs, and step 1 is the upgrade action's steps.
undeployed_paths='^(docs/|deploy/helm/tests/|\.github/)'
deployed_anyway='^\.github/workflows/preview\.yml$'
deploys_the_same() { # running commit, target commit: true when only files nothing deployed comes from differ
  local changed
  changed=$(git -C "$here/../.." diff --name-only "$1" "$2") || fail "couldn't compare $1 with $2"
  ! grep -qvE "$undeployed_paths" <<<"$changed" && ! grep -qE "$deployed_anyway" <<<"$changed"
}
upgrade_or_checks() {
  running_release
  if [ "$release_commit" = "$revision" ] || deploys_the_same "$release_commit" "$revision"; then
    echo "The upgrade is skipped: the Preview runs $release_name, which deploys the same as $revision$( [ "$release_commit" = "$revision" ] || echo " (they differ only in docs, the chart's tests and workflows other than the Preview's)"). The read-only checks follow."
    upgrade_counts; upgrade_check; check_tls
  else
    upgrade_after_release
  fi
}
theme_step() { trap theme_unwind EXIT; keycloak_theme; }   # its own subshell: a failed check sets the login theme back, SSH stays open
french_upgrade() {
  local n step_ok=no chain_total=4
  chain_step 1 "upgrade to $revision (API, migrations and the pinned console), with its checks, unless the Preview already runs it" upgrade_or_checks
  [ "$step_ok" = yes ] || { for n in 2 3 4; do summary "Step $n: not run."; done; fail "step 1 stopped the run"; }
  chain_step 2 "Keycloak's login theme from the console's commit $(cat "$theme_files/insys.commit"), with its check" theme_step
  [ "$step_ok" = yes ] || { for n in 3 4; do summary "Step $n: not run."; done; fail "step 2 stopped the run"; }
  chain_step 3 "french-oftza: OFTZA in English and French, its report names in French" french_oftza
  [ "$step_ok" = yes ] || { summary "Step 4: not run."; fail "step 3 stopped the run"; }
  chain_step 4 "verify (read only)" verify
  [ "$step_ok" = yes ] || fail "step 4 stopped the run"
  summary "All four steps passed: the Preview runs $revision with the pinned console, the login theme from the console's $(cat "$theme_files/insys.commit"), and OFTZA in English and French."
}

# console-image (Ade, 25 November 2026; on main 29 November 2026): only the console's image changes, to the digest pinned in
# deploy/helm/insys/values.yaml. Nothing else on the server is touched: no Helm upgrade, no back-end image, chart, migration, seed, data,
# Keycloak, OpenBao or secret. A later upgrade from this ref renders the same image, so it changes nothing there. It stops before any change if
# the pinned image doesn't resolve with the Preview's pull credentials, or if deploy/insys-console can't be read. Then the console check, verify's
# own: every console pod on the pinned digest, the back office (/) and the member portal (/member/) answering with their config.json's client.
# If that fails, the previous image is set back.
console_image() {
  local want previous pull
  want=$(sed -n 's/^  image: \(ghcr.io\/[^ ]*@sha256:[0-9a-f]*\).*/\1/p' "$here/../helm/insys/values.yaml")
  [ -n "$want" ] || fail "Stopped before any change: the chart has no console image pinned by digest."
  exec 3>&1   # the step's output, for check_pull's mask
  pull=$(check_pull 2>&1) || fail "Stopped before any change: the console's pinned image doesn't resolve with the Preview's pull credentials (${pull:-no detail})."
  echo "Console image to set: $pull"
  ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh
  previous=$(on_server "kubectl get deploy insys-console -o jsonpath='{.spec.template.spec.containers[0].image}'") \
    || fail "Stopped before any change: deploy/insys-console couldn't be read."
  [ -n "$previous" ] || fail "Stopped before any change: deploy/insys-console has no image."
  echo "Console image before: $previous"
  if [ "$previous" = "$want" ]; then
    echo "The console already runs the pinned image: nothing to change; the check runs all the same."
  else
    on_server "kubectl set image deploy/insys-console console='$want' >/dev/null" || fail "kubectl set image failed; the console's image is as before: $previous."
    echo "Console image set to $want."
  fi
  echo "== The console on its pinned digest; the back office and the member portal answer"
  if on_server "kubectl rollout status deploy/insys-console --timeout=180s >/dev/null" && verify_console && verify_app / insys-web && verify_app /member/ member-portal; then
    echo "PASS  the console"
    summary "**The console's image is ${want#*@}** (before: \`${previous#*@}\`). Every console pod runs that digest; / and /member/ answer 200 with their config.json. Nothing else on the Preview changed."
    return 0
  fi
  echo "FAIL  the console"
  [ "$previous" != "$want" ] || fail "The console check failed, on the image the console already ran; nothing was changed."
  on_server "kubectl set image deploy/insys-console console='$previous' >/dev/null && kubectl rollout status deploy/insys-console --timeout=180s >/dev/null" \
    || fail "The console check failed, and setting the previous image $previous back failed too: see deploy/insys-console now."
  summary "**The console check failed**, so the previous image \`${previous#*@}\` is set back and rolled out. Nothing else on the Preview changed."
  fail "The console check failed; the previous image $previous is set back and rolled out."
}

# roles-diff (confirm roles-diff; Ade, 29 November 2026): read only. OFTZA's roles are copies of the role templates made at its seeding (24 November
# 2026) and templates changed since: for each OFTZA role with a template, the functions its template holds now that the role lacks, and those the
# role holds that its template no longer has (listed only, never removed). Through the API by impersonation, as the segregation read: no write,
# no credential or client changed (tools/Insys.Seed --roles-diff, RolesDiff.cs). Codes only.
roles_diff() {
  local admin report code=0
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building tools/Insys.Seed failed; nothing was read"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --roles-diff true --api http://127.0.0.1:18080 \
    --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  [ "$code" = 0 ] || fail "roles-diff couldn't read OFTZA's roles (exit $code); nothing was changed"
  summary "**roles-diff** (read only): $(grep '^roles-diff: OFTZA: ' <<<"$report" | sed 's/^roles-diff: //'). See the job log for each role. Nothing was changed."
}

# roles-sync (confirm roles-sync; Ade, 29 November 2026): every function OFTZA's roles lack against their templates now, the list roles-diff run
# 46310569261 showed and Ade approved (191), in one import through the API, drafted by oftza-admin-1 and approved by oftza-admin-2
# (tools/Insys.Seed --roles-sync, RolesDiff.cs). It adds only: what a role holds beyond its template stays. It refuses unless the API's deployment
# says Preview and the count to add is the approved one, and none is privileged; it stops before any change without TENANT_ADMIN's STATIC_DATA_T1
# authority. By impersonation: no credential or client changed. No database write of its own.
roles_sync_approved=191
roles_sync() {
  local environment admin report code=0
  environment=$(on_server "kubectl get deploy insys-api -o json" | jq -r '[.spec.template.spec.containers[].env[]? | select(.name == "ASPNETCORE_ENVIRONMENT") | .value][0] // ""') \
    || fail "Stopped before any change: deploy/insys-api couldn't be read."
  [ "$environment" = Preview ] || fail "Stopped before any change: the API's environment is '$environment', not Preview."
  echo "The API's environment: $environment"
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building tools/Insys.Seed failed; nothing was changed"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --roles-sync true --environment "$environment" \
    --expected "$roles_sync_approved" --api http://127.0.0.1:18080 --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" \
    --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  if [ "$code" = 0 ]; then
    summary "**roles-sync:** $(grep '^roles-sync: ' <<<"$report" | sed 's/^roles-sync: //' | paste -sd ';' - | sed 's/;/; /g')"
    return 0
  fi
  summary "**roles-sync stopped** (exit $code): see the job log for what was refused."
  fail "roles-sync stopped (exit $code)"
}

# roles-prune (confirm roles-prune; Ade, 29 November 2026, DE-058): the eight data-subject request functions ended on the seven OFTZA roles that hold
# them beyond their templates (roles-diff run 46310569261: 56 rows), and nothing else, by new versions of their role function assignments that end on
# the next business day, each its own change drafted by oftza-admin-1 and approved by oftza-admin-2, as an import makes only new codes
# (tools/Insys.Seed --roles-prune). It lists the rows
# first, and refuses unless the API says Preview, the count is the approved one, each row is one its template no longer has and the data
# protection officer holds all eight (roles-sync first). By impersonation; no database write of its own.
roles_prune_approved=56
roles_prune() {
  local environment admin report code=0
  environment=$(on_server "kubectl get deploy insys-api -o json" | jq -r '[.spec.template.spec.containers[].env[]? | select(.name == "ASPNETCORE_ENVIRONMENT") | .value][0] // ""') \
    || fail "Stopped before any change: deploy/insys-api couldn't be read."
  [ "$environment" = Preview ] || fail "Stopped before any change: the API's environment is '$environment', not Preview."
  echo "The API's environment: $environment"
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building tools/Insys.Seed failed; nothing was changed"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --roles-prune true --environment "$environment" \
    --expected "$roles_prune_approved" --api http://127.0.0.1:18080 --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" \
    --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  if [ "$code" = 0 ]; then
    summary "**roles-prune:** $(grep '^roles-prune: ' <<<"$report" | sed 's/^roles-prune: //' | paste -sd ';' - | sed 's/;/; /g')"
    return 0
  fi
  summary "**roles-prune stopped** (exit $code): see the job log for what was refused."
  fail "roles-prune stopped (exit $code)"
}

# reports-access (confirm reports-access; Ade, 29 November 2026): OFTZA's report functions and report catalogue, only what it lacks, through the API with a
# maker and a different checker for each change (tools/Insys.Seed --reports-access, ReportsAccess.cs): the role functions imported by oftza-admin-1 and
# approved by oftza-admin-2, the catalogue rows drafted by compl01 and approved by compl02 (Ade's option (i), 29 November 2026), and the six
# approval authority rows OFTZA lacks for the types new since its seeding, at the seed's limits with delegation not allowed, drafted by
# oftza-admin-1 and approved by oftza-admin-2. It signs in by impersonation: no password or credential is
# changed and no client enabled. It stops before any change unless the API's deployment says its environment is Preview, the tenant is OFTZA, and
# each approver's static data authority (TENANT_ADMIN STATIC_DATA_T1, COMPLIANCE_OFFICER STATIC_DATA_T2) is in force. No database write of its own.
# The demo roles (Ade, 30 November 2026): DEMO_MAKER and DEMO_CHECKER, where OFTZA has them, get the report functions in the same import, and every
# catalogue row in force that doesn't list them yet (every report, the fraud cases too, OQ-211) gets a new version from today with them added, drafted by compl01
# and approved by compl02. It then prints the accounts holding each demo role (the generic ones by name, any other counted) and, as demouser01 and
# demouser02 where they are active, their Reports menu.
reports_access() {
  local environment admin report code=0
  environment=$(on_server "kubectl get deploy insys-api -o json" | jq -r '[.spec.template.spec.containers[].env[]? | select(.name == "ASPNETCORE_ENVIRONMENT") | .value][0] // ""') \
    || fail "Stopped before any change: deploy/insys-api couldn't be read."
  [ "$environment" = Preview ] || fail "Stopped before any change: the API's environment is '$environment', not Preview."
  echo "The API's environment: $environment"
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building tools/Insys.Seed failed; nothing was changed"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --reports-access true --environment "$environment" \
    --api http://127.0.0.1:18080 --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  if [ "$code" = 0 ]; then
    summary "**reports-access:** $(grep '^reports-access: ' <<<"$report" | sed 's/^reports-access: //' | paste -sd ';' - | sed 's/;/; /g')"
    return 0
  fi
  summary "**reports-access stopped** (exit $code): see the job log for what was missing or refused."
  fail "reports-access stopped (exit $code)"
}

# french-oftza (confirm french-oftza; French plan step 5, Ade, 2 December 2026): first the console's pinned image, as console-image does (Ade: the
# console update and the language change land together; a console check that fails stops the run before any language change); then OFTZA in English and French only, English still the default
# (Afrikaans, isiZulu and isiXhosa removed: no translations exist), and its report names in French, through the API as people would
# (tools/Insys.Seed FrenchOftza.cs): French in the platform's language register; a new version of the locale defaults from today, drafted by
# the first administrator and approved by the second; a new version of each report catalogue row lacking its French name, drafted by compl01
# and approved by compl02. It stops before any change unless the API's deployment says its environment is Preview, the tenant is OFTZA, and
# each approver's static data authority is in force. No database write of its own; a second run changes nothing.
french_oftza() {
  local environment admin report code=0
  environment=$(on_server "kubectl get deploy insys-api -o json" | jq -r '[.spec.template.spec.containers[].env[]? | select(.name == "ASPNETCORE_ENVIRONMENT") | .value][0] // ""') \
    || fail "Stopped before any change: deploy/insys-api couldn't be read."
  [ "$environment" = Preview ] || fail "Stopped before any change: the API's environment is '$environment', not Preview."
  echo "The API's environment: $environment"
  admin=$(on_server "kubectl get secret insys-secrets -o jsonpath='{.data.keycloakAdminPassword}' | base64 -d")
  mask "$admin"
  tunnel >/dev/null
  dotnet build tools/Insys.Seed -c Release -v q >/dev/null || fail "building tools/Insys.Seed failed; nothing was changed"
  report=$(INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --french-oftza true --environment "$environment" \
    --api http://127.0.0.1:18080 --keycloak-url http://127.0.0.1:18081 --keycloak-admin admin --operator-tenant "$operator_tenant" --platform-1 insys-admin 2>&1) || code=$?
  close_forwards
  echo "$report"
  if [ "$code" = 0 ]; then
    summary "**french-oftza:** $(grep '^french-oftza: ' <<<"$report" | sed 's/^french-oftza: //' | paste -sd ';' - | sed 's/;/; /g')"
    return 0
  fi
  summary "**french-oftza stopped** (exit $code): see the job log for what was missing or refused."
  fail "french-oftza stopped (exit $code)"
}

if [ "$action" = check ]; then
  check
  exit 0
fi

trap close_ssh EXIT
case "$action" in
  provision)
    ssh_key; infrastructure; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; os_policy; cluster; images; server_secrets; pull_secret; chart; openbao; encrypt; seed; encrypt; check_tls
    ;;
  upgrade)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; running_release; backup_now; os_policy; cluster; images; pull_secret; chart; api_serves_revision; upgrade_counts; upgrade_check; check_tls
    ;;
  api-rollout)      # the API built from this commit, onto the database already at the release's migrations; then the same checks as upgrade
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; api_rollout_from; backup_now; images; pull_secret; chart; api_serves_revision; upgrade_counts; upgrade_check; check_tls
    ;;
  upgrade-check)    # read only: the upgrade check against the version serving now, nothing deployed
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; upgrade_check
    ;;
  read-authority)   # read only: OFTZA's STATIC_DATA_T1 authority and the demo users' roles, in a read-only database session
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; read_authority
    ;;
  verify)           # read only, after an upgrade: certificates, theme, console image, apps, counts, segregation conflicts, OFTZA's new authority
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; verify
    ;;
  keycloak-events)  # Keycloak only: sign-in and admin events stored for 90 days in master and insys; nothing else
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; keycloak_events
    ;;
  keycloak-locale)  # Keycloak only: the realm insys offers en, fr and pt, en by default, and the console-locale scope; nothing else
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; keycloak_locale
    ;;
  keycloak-admin-signins)   # read only: the master realm admin's sign-ins and changes since verify run 46111295910, and the API serving
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; admin_signins
    ;;
  rotate-keycloak-admin)    # only the master realm admin's password, on Keycloak and in insys-secrets; no value leaves the server
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; rotate_keycloak_admin
    ;;
  secure-and-rollout)       # keycloak-admin-signins, rotate-keycloak-admin, then the API restart, each only after the one before passed
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; secure_and_rollout
    ;;
  console-image)    # the console's image only: no Helm upgrade, back-end image, chart, migration, seed, data, Keycloak or OpenBao
    console_image
    ;;
  roles-sync)       # OFTZA's roles' missing template functions, the approved count, maker and checker; refuses unless the API is the Preview's
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; roles_sync
    ;;
  roles-prune)      # DE-058: the data-subject request functions ended on the seven roles holding them beyond their templates, maker and checker
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; roles_prune
    ;;
  roles-diff)       # read only: each OFTZA role against its template now, through the API
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; roles_diff
    ;;
  reports-access)   # OFTZA's missing report functions and catalogue rows, through the API, maker and checker; refuses unless the API is the Preview's
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; reports_access
    ;;
  french-upgrade)   # upgrade, keycloak-theme, french-oftza, then verify, each only after the one before passed
    theme_in_checkout
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; french_upgrade
    ;;
  french-oftza)     # the console's pinned image (as console-image), then OFTZA in English and French only and its report names in French; Preview only
    console_image; french_oftza
    ;;
  open-ssh)
    trap - EXIT
    open_ssh "${2:?the address to allow}"
    echo "SSH is open from $2 until the next run closes it."
    ;;
  reset)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; os_policy
    on_server "KUBECONFIG=/etc/rancher/k3s/k3s.yaml helm uninstall insys --wait || true; kubectl delete pvc --all --wait=true; kubectl delete secret insys-secrets --ignore-not-found"
    cluster; images; server_secrets; pull_secret; chart; openbao; encrypt; seed; encrypt; check_tls
    ;;
  diagnose)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; diagnose
    ;;
  rotate-ssh-key)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; rotate_ssh_key
    ;;
  os-update)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; os_policy; os_update
    ;;
  reboot)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; os_policy; reboot_server
    ;;
  backup)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; backup_now
    ;;
  restore)
    [ -n "${2:-}" ] || fail "set ssh_from to your own address: you unseal OpenBao over SSH after the restore"
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; restore
    close_ssh; open_ssh "$2"   # the runner's rule goes; only yours stays, for the unseal
    trap - EXIT                # the next run closes it
    echo "OpenBao is sealed, as after any restore. SSH is open from $2: unseal it as the handover's Unsealing OpenBao says, with the key of the OpenBao"
    echo "this backup came from: $(openbao_file "$(on_server "cat $openbao_run_note 2>/dev/null" || true)"), if the backup is from that day or later."
    echo "Then run backup, to check the counts and that a stored data key decrypts."
    ;;
  rotate-passwords)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh; seed; encrypt
    ;;
  keycloak-theme)   # Keycloak only: no images, chart, migrations, seed, OpenBao or encrypt
    theme_in_checkout
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh
    trap theme_exit EXIT
    keycloak_theme
    ;;
  keycloak-theme-revert)
    ssh_key; open_ssh "${RUNNER_IP:?}"; wait_for_ssh
    trap theme_exit EXIT
    keycloak_theme_revert
    ;;
  destroy)
    hcloud server delete "$name" >/dev/null 2>&1 || true
    hcloud firewall delete "$name" >/dev/null 2>&1 || true
    echo "Removed the server and its firewall. The address $(address) is kept for the DNS records; delete it in Hetzner's console if it's no longer wanted."
    ;;
  *)
    fail "unknown action: $action"
    ;;
esac
