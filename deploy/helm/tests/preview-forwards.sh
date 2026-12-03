#!/usr/bin/env bash
# ============================================================================
# OPENFACTOR TECHNOLOGY GROUP
# CONFIDENTIAL AND PROPRIETARY SOFTWARE
# ============================================================================
# Copyright (c) 2026 OpenFactor Technology Group.
# All rights reserved.
# PRODUCT       : INSYS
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
# The port-forwards on the server (deploy/preview/preview.sh: forwards; Ade, 3 December 2026, after french-upgrade run 47055003540), run for
# real against stubbed kubectl, pkill, pgrep, ss and curl that keep state: each forward is to the Service and opens only once the rollouts
# are complete, no API or Keycloak pod is terminating or not ready, the old forward on its port has exited and the port is free; a forward
# whose pod is replaced mid-check is opened again (up to twice); what can't settle stops the run with what is left. No network, no server.
# shellcheck disable=SC2329,SC2016,SC2034 # the stubs are called by the extracted function; the checks are eval'd strings
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
sed -n '/^forwards()/,/^}/p' "$repo/deploy/preview/preview.sh" > "$tmp/forwards.sh"
grep -q '^forwards()' "$tmp/forwards.sh" || { echo "forwards not found in preview.sh"; exit 1; }

# State in $T: alive-<port> while a forward runs (its content: 0 until signalled, then the pgrep polls until it exits, or never), bound-<port> while the port is
# held (its content: ss polls left after the forward exits), dies-<port> (curl polls before a live forward's pod is replaced and it exits),
# terminating (pod reads that still show a terminating pod). Every action goes to $T/log.
mkdir -p "$tmp/bin"
cat > "$tmp/bin/kubectl" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  "rollout status deploy/"*) echo "rollout ${3#deploy/}" >> "$T/log" ;;
  "port-forward svc/"*)
    port=${3%%:*}; echo "open $2 $3" >> "$T/log"; echo 0 > "$T/alive-$port"; echo 0 > "$T/bound-$port"
    n=$(cat "$T/opened-$port" 2>/dev/null || echo 0); echo $((n + 1)) > "$T/opened-$port" ;;
  "port-forward pod/"*) echo "open $2 (a pod)" >> "$T/log" ;;
  "get pods -l"*)
    echo "read pods" >> "$T/log"; n=$(cat "$T/terminating" 2>/dev/null || echo 0)
    if [ "$n" = always ] || [ "$n" -gt 0 ]; then
      [ "$n" = always ] || echo $((n - 1)) > "$T/terminating"
      echo '{"items":[{"metadata":{"deletionTimestamp":"2026-12-03T07:28:00Z"},"status":{"phase":"Running","containerStatuses":[{"ready":true}]}}]}'
    else echo '{"items":[{"metadata":{},"status":{"phase":"Running","containerStatuses":[{"ready":true}]}},{"metadata":{},"status":{"phase":"Succeeded"}}]}'; fi ;;
  "get pods -o wide"*) echo "  (the pods)" ;;
esac
STUB
cat > "$tmp/bin/pkill" <<'STUB'
#!/usr/bin/env bash
pat=${*: -1}; port=$(sed -n 's/.* \([0-9]*\):$/\1/p' <<<"$pat"); echo "pkill $*" >> "$T/log"
[ -f "$T/alive-$port" ] || exit 1
if [ "$1" = -9 ]; then [ "$(cat "$T/alive-$port")" = never ] || { rm -f "$T/alive-$port"; [ -f "$T/bound-$port" ] && echo "${HOLD:-0}" > "$T/bound-$port"; }; exit 0; fi
[ "$(cat "$T/alive-$port")" = 0 ] && echo $((${LINGER:-0} + 1)) > "$T/alive-$port"; exit 0
STUB
cat > "$tmp/bin/pgrep" <<'STUB'
#!/usr/bin/env bash
port=$(sed -n 's/.* \([0-9]*\):$/\1/p' <<<"${*: -1}"); f=$T/alive-$port
[ -f "$f" ] || exit 1
n=$(cat "$f"); case "$n" in never|0) ;; 1) rm -f "$f"; [ -f "$T/bound-$port" ] && echo "${HOLD:-0}" > "$T/bound-$port"; exit 1 ;; *) echo $((n - 1)) > "$f" ;; esac
[ "$1" = -af ] && echo "123 kubectl port-forward svc/x $port:8080"; exit 0
STUB
cat > "$tmp/bin/ss" <<'STUB'
#!/usr/bin/env bash
port=$(sed -n 's/.*sport = :\([0-9]*\).*/\1/p' <<<"$*"); f=$T/bound-$port
[ -f "$T/alive-$port" ] && { echo "LISTEN 127.0.0.1:$port"; exit 0; }
[ -f "$f" ] || { echo "port $port free" >> "$T/log"; exit 0; }
n=$(cat "$f"); if [ "$n" = always ]; then echo "LISTEN 127.0.0.1:$port"; elif [ "$n" -gt 0 ]; then echo $((n - 1)) > "$f"; echo "LISTEN 127.0.0.1:$port"; else rm -f "$f"; echo "port $port free" >> "$T/log"; fi
STUB
cat > "$tmp/bin/curl" <<'STUB'
#!/usr/bin/env bash
port=$(sed -n 's#.*http://127.0.0.1:\([0-9]*\)/.*#\1#p' <<<"$*")
[ -f "$T/alive-$port" ] || { printf 000; exit 0; }
d=$T/dies-$port
if [ -f "$d" ]; then n=$(cat "$d"); if [ "$n" = always ] || [ "$n" -gt 0 ]; then
  [ "$n" = always ] || echo $((n - 1)) > "$d"
  [ "$n" = 1 ] && rm -f "$d"
  rm -f "$T/alive-$port"; echo "pod replaced behind $port" >> "$T/log"; printf 000; exit 0; fi; fi
printf 200
STUB
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/sleep"
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/tail"
chmod +x "$tmp/bin/"*

run() { # settings as VAR=value: OLD (a forward already on both ports), LINGER, HOLD, TERMINATING, DIES_KEYCLOAK
  rm -f "$tmp"/alive-* "$tmp"/bound-* "$tmp"/dies-* "$tmp"/opened-* "$tmp/terminating" "$tmp/log"; touch "$tmp/log"
  local OLD=no LINGER=0 HOLD=0 TERMINATING=0 DIES_KEYCLOAK=""; [ $# -eq 0 ] || local "$@"
  if [ "$OLD" = yes ]; then for p in 18080 18081; do echo 0 > "$tmp/alive-$p"; echo 0 > "$tmp/bound-$p"; done; fi
  [ "$LINGER" = never ] && for p in 18080 18081; do echo never > "$tmp/alive-$p"; done
  echo "$TERMINATING" > "$tmp/terminating"
  [ -z "$DIES_KEYCLOAK" ] || echo "$DIES_KEYCLOAK" > "$tmp/dies-18081"
  (
    export T=$tmp LINGER HOLD PATH="$tmp/bin:$PATH"
    fail() { echo "FAILED: $*"; exit 1; }
    on_server() { bash -c "$1"; }
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/forwards.sh"
    forwards
  ) > "$tmp/out" 2>&1
}
failures=0
check() { # name, condition
  if eval "$2"; then echo "PASS $1"; else echo "FAIL $1:"; sed 's/^/  out: /' "$tmp/out"; sed 's/^/  log: /' "$tmp/log"; failures=$((failures + 1)); fi
}
line() { grep -n -m1 -- "$1" "$tmp/log" | cut -d: -f1; }
before() { [ -n "$(line "$1")" ] && [ -n "$(line "$2")" ] && [ "$(line "$1")" -lt "$(line "$2")" ]; }
opens() { cat "$tmp/opened-$1" 2>/dev/null || echo 0; }
ok() { [ "$status" -eq 0 ]; }
stopped() { [ "$status" -ne 0 ] && grep -q "^FAILED: a port-forward" "$tmp/out"; }

status=0; run || status=$?
check a-clean-start-opens-both-to-the-service 'ok && grep -q "^open svc/insys-api 18080:8080$" "$tmp/log" && grep -q "^open svc/insys-keycloak 18081:8080$" "$tmp/log" && ! grep -q "(a pod)" "$tmp/log"'
check the-rollouts-come-before-the-forwards 'before "rollout insys-api" "open svc/insys-api" && before "rollout insys-keycloak" "open svc/insys-keycloak"'
status=0; run OLD=yes LINGER=4 || status=$?
check an-old-forward-is-closed-and-waited-for 'ok && [ "$(opens 18081)" = 1 ] && grep -q "pkill -f ^kubectl port-forward svc/insys-keycloak 18081:" "$tmp/log" && ! grep -q "pkill -9" "$tmp/log"'
status=0; run OLD=yes HOLD=5 || status=$?
check the-port-is-free-before-a-forward-opens 'ok && [ "$(opens 18081)" = 1 ] && before "port 18080 free" "open svc/insys-api" && before "port 18081 free" "open svc/insys-keycloak"'
status=0; run OLD=yes HOLD=always || status=$?
check a-port-that-stays-in-use-stops-the-run 'stopped && grep -q "Port 18080 is still in use" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
status=0; run LINGER=never || status=$?
check an-old-forward-that-wont-exit-stops-the-run 'stopped && grep -q "pkill -9" "$tmp/log" && grep -q "still running after 30 s" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
status=0; run TERMINATING=6 || status=$?
check terminating-pods-are-waited-for 'ok && [ "$(grep -c "^read pods" "$tmp/log")" -ge 7 ] && before "read pods" "open svc/insys-api"'
status=0; run TERMINATING=always || status=$?
check a-pod-that-stays-terminating-stops-the-run 'stopped && grep -q "still terminating or not ready" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
# The pod is replaced mid-check: Keycloak's forward loses its pod and exits; it is opened again, once the pods have settled, and answers.
status=0; run DIES_KEYCLOAK=1 || status=$?
check a-pod-replaced-mid-check-is-reopened 'ok && [ "$(opens 18081)" = 2 ] && grep -q "keycloak forward exited" "$tmp/out" && [ "$(grep -n "^open svc/insys-keycloak" "$tmp/log" | tail -n 1 | cut -d: -f1)" -gt "$(line "pod replaced behind 18081")" ]'
status=0; run DIES_KEYCLOAK=always || status=$?
check a-forward-that-keeps-losing-its-pod-stops-after-two-reopens 'stopped && [ "$(opens 18081)" = 3 ] && grep -q "answered HTTP 000, not 200, for 90 s" "$tmp/out"'
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "10 scenarios passed"
