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
# The port-forwards on the server (deploy/preview/preview.sh: close_port_sh, close_forwards and forwards; Ade, 3 December 2026, after
# french-upgrade runs 47055003540 and 47075049262), run for real against stubbed kubectl, ss, ps, kill and curl that keep state. A forward
# is closed by the port it holds, whatever its command line (run 47075049262's old forward on 18080 was one pgrep's pattern missed): the
# kubectl or k3s listening on it is stopped (TERM, then KILL) and the port waited for; anything else on it is left running and stops the
# run. Each new forward is to the Service, opened once the rollouts are complete and no API or Keycloak pod is terminating or not ready,
# and one whose pod is replaced mid-check is opened again (up to twice). No network, no server.
# shellcheck disable=SC2329,SC2016,SC2034 # the stubs are called by the extracted functions; the checks are eval'd strings
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
p=$repo/deploy/preview/preview.sh
{ sed -n "/^close_port_sh='/,/^}'\$/p" "$p"; sed -n '/^close_forwards()/,/; }$/p;/^forwards()/,/^}/p' "$p"; } > "$tmp/forwards.sh"
for f in "close_port_sh=" "close_forwards()" "forwards()"; do grep -q "^$f" "$tmp/forwards.sh" || { echo "$f not found in preview.sh"; exit 1; }; done
! grep -nE '^[^#]*(pkill|pgrep)' "$p" || { echo "FAIL preview.sh still finds forwards by their command lines"; exit 1; }
echo "PASS no-forward-is-found-by-its-command-line"

# State in $T: proc-<pid> for each process: "<port> <comm> <state>", state live, dying:<n> (ss polls before it exits) or deaf (ignores
# TERM); bound-<port>: ss polls the port stays bound after its process exits; dies-<port>: curl polls before the forward's pod is
# replaced and it exits; terminating: pod reads still showing a terminating pod. Every action goes to $T/log.
mkdir -p "$tmp/bin"
cat > "$tmp/bin/kubectl" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  "rollout status deploy/"*) echo "rollout ${3#deploy/}" >> "$T/log" ;;
  "port-forward svc/"*)
    port=${3%%:*}; n=$(cat "$T/next" 2>/dev/null || echo 500); echo $((n + 1)) > "$T/next"
    echo "$port kubectl live" > "$T/proc-$n"; echo "open $2 $3" >> "$T/log"; echo "$n" > "$T/started-$port"
    o=$(cat "$T/opened-$port" 2>/dev/null || echo 0); echo $((o + 1)) > "$T/opened-$port" ;;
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
cat > "$tmp/bin/ss" <<'STUB'
#!/usr/bin/env bash
port=$(sed -n 's/.*sport = :\([0-9]*\).*/\1/p' <<<"$*"); found=no
for f in "$T"/proc-*; do
  [ -e "$f" ] || continue; read -r pp comm state < "$f"; pid=${f##*proc-}; [ "$pp" = "$port" ] || continue
  case "$state" in dying:0) rm -f "$f"; echo "${HOLD:-0}" > "$T/bound-$port"; continue ;; dying:*) echo "$pp $comm dying:$((${state#dying:} - 1))" > "$f" ;; esac
  found=yes; echo "LISTEN 0 4096 127.0.0.1:$port 0.0.0.0:* users:((\"$comm\",pid=$pid,fd=8))"
done
if [ $found = no ] && [ -f "$T/bound-$port" ]; then
  n=$(cat "$T/bound-$port"); if [ "$n" = always ] || [ "$n" -gt 0 ]; then [ "$n" = always ] || echo $((n - 1)) > "$T/bound-$port"; echo "LISTEN 0 4096 127.0.0.1:$port 0.0.0.0:*"; found=yes; else rm -f "$T/bound-$port"; fi
fi
[ $found = yes ] || echo "port $port free" >> "$T/log"
STUB
cat > "$tmp/bin/ps" <<'STUB'
#!/usr/bin/env bash
f=$T/proc-${*: -1}; [ -f "$f" ] && read -r _ comm _ < "$f" && echo "$comm"
STUB
cat > "$tmp/bin/curl" <<'STUB'
#!/usr/bin/env bash
port=$(sed -n 's#.*http://127.0.0.1:\([0-9]*\)/.*#\1#p' <<<"$*"); live=
for f in "$T"/proc-*; do [ -e "$f" ] || continue; read -r pp _ state < "$f"; [ "$pp" = "$port" ] && [ "$state" = live ] && live=$f; done
[ -n "$live" ] || { printf 000; exit 0; }
d=$T/dies-$port
if [ -f "$d" ]; then n=$(cat "$d"); if [ "$n" = always ] || [ "$n" -gt 0 ]; then
  [ "$n" = always ] || echo $((n - 1)) > "$d"; [ "$n" = 1 ] && rm -f "$d"
  rm -f "$live"; echo "pod replaced behind $port" >> "$T/log"; printf 000; exit 0; fi; fi
printf 200
STUB
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/sleep"
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/tail"
printf '#!/usr/bin/env bash\nexec "$@"\n' > "$tmp/bin/nohup"
chmod +x "$tmp/bin/"*
# kill, as the server's: -0 asks whether a process lives; -s TERM stops a live forward (after LINGER ss polls) unless it is deaf; -s KILL ends any.
kill() {
  local pid f
  case "$1" in
    -0) f=$T/proc-$2; [ -f "$f" ] && ! grep -q ' dying:' "$f" ;;
    -s) pid=$3 f=$T/proc-$3; echo "kill $2 $pid" >> "$T/log"; [ -f "$f" ] || return 1; read -r pp comm state < "$f"
        if [ "${LINGER:-0}" = always ]; then :; elif [ "$2" = KILL ]; then echo "$pp $comm dying:0" > "$f"; elif [ "$state" != deaf ]; then echo "$pp $comm dying:${LINGER:-0}" > "$f"; fi ;;
  esac
}

run() { # settings: OLD (a process already on both ports: kubectl, k3s, deaf or nginx), LINGER, HOLD, TERMINATING, DIES_KEYCLOAK
  rm -f "$tmp"/proc-* "$tmp"/bound-* "$tmp"/dies-* "$tmp"/opened-* "$tmp"/started-* "$tmp/terminating" "$tmp/next" "$tmp/log"; touch "$tmp/log"
  local OLD="" LINGER=0 HOLD=0 TERMINATING=0 DIES_KEYCLOAK=""; [ $# -eq 0 ] || local "$@"
  case "$OLD" in
    "") ;;
    deaf) echo "18080 kubectl deaf" > "$tmp/proc-901"; echo "18081 kubectl deaf" > "$tmp/proc-902" ;;
    *) echo "18080 $OLD live" > "$tmp/proc-901"; echo "18081 $OLD live" > "$tmp/proc-902" ;;
  esac
  echo "$TERMINATING" > "$tmp/terminating"
  [ -z "$DIES_KEYCLOAK" ] || echo "$DIES_KEYCLOAK" > "$tmp/dies-18081"
  (
    export T=$tmp LINGER HOLD PATH="$tmp/bin:$PATH"
    export -f kill
    fail() { echo "FAILED: $*"; exit 1; }
    # The server's shell; a background job's $! is the stub's own pid, so the forward the stub started on that port is recorded instead.
    on_server() { bash -c "$(printf '%s' "$1" | sed 's/echo \$! >"\/tmp\/forward-\$3.pid"/wait $!; cat "$T\/started-$2" >"\/tmp\/forward-$3.pid"/; s#/tmp/forward-#$T/forward-#g')"; }
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/forwards.sh"
    "${ACTION:-forwards}"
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
# Run 47075049262: an old forward still on 18080, under k3s's kubectl, which no command-line pattern found. It is closed by its port.
status=0; run OLD=k3s LINGER=3 || status=$?
check an-old-forward-is-closed-by-its-port 'ok && grep -q "^kill TERM 901$" "$tmp/log" && grep -q "^kill TERM 902$" "$tmp/log" && ! grep -q "kill KILL" "$tmp/log" && before "kill TERM 901" "open svc/insys-api" && [ "$(opens 18080)" = 1 ]'
status=0; run OLD=kubectl HOLD=5 || status=$?
check the-port-is-free-before-a-forward-opens 'ok && before "port 18080 free" "open svc/insys-api" && before "port 18081 free" "open svc/insys-keycloak"'
status=0; run OLD=deaf || status=$?
check a-forward-that-ignores-term-is-killed 'ok && grep -q "^kill KILL 901$" "$tmp/log" && [ "$(opens 18080)" = 1 ]'
status=0; run OLD=kubectl HOLD=always || status=$?
check a-port-still-bound-with-no-process-stops-the-run 'stopped && grep -q "Port 18080 is in use, and ss names no process holding it" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
status=0; run OLD=k3s LINGER=always || status=$?
check a-forward-that-survives-term-and-kill-stops-the-run 'stopped && grep -q "Port 18080 is still in use after a TERM and a KILL" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
status=0; run OLD=nginx || status=$?
check another-program-on-the-port-is-left-running-and-stops-the-run 'stopped && grep -q "held by nginx (pid 901), not a port-forward: left running" "$tmp/out" && ! grep -q "^kill" "$tmp/log" && [ "$(opens 18080)" = 0 ]'
status=0; run TERMINATING=6 || status=$?
check terminating-pods-are-waited-for 'ok && [ "$(grep -c "^read pods" "$tmp/log")" -ge 7 ] && before "read pods" "open svc/insys-api"'
status=0; run TERMINATING=always || status=$?
check a-pod-that-stays-terminating-stops-the-run 'stopped && grep -q "still terminating or not ready" "$tmp/out" && [ "$(opens 18080)" = 0 ]'
# The pod is replaced mid-check: Keycloak's forward loses its pod and exits; it is opened again, once the pods have settled, and answers.
status=0; run DIES_KEYCLOAK=1 || status=$?
check a-pod-replaced-mid-check-is-reopened 'ok && [ "$(opens 18081)" = 2 ] && grep -q "keycloak forward exited" "$tmp/out" && [ "$(grep -n "^open svc/insys-keycloak" "$tmp/log" | tail -n 1 | cut -d: -f1)" -gt "$(line "pod replaced behind 18081")" ]'
status=0; run DIES_KEYCLOAK=always || status=$?
check a-forward-that-keeps-losing-its-pod-stops-after-two-reopens 'stopped && [ "$(opens 18081)" = 3 ] && grep -q "answered HTTP 000, not 200, for 90 s" "$tmp/out"'
# close_forwards, as every step that used the forwards ends: both ports closed, whatever is running on them.
status=0; run OLD=k3s ACTION=close_forwards || status=$?
check close-forwards-closes-both-ports 'ok && grep -q "^kill TERM 901$" "$tmp/log" && grep -q "^kill TERM 902$" "$tmp/log" && [ ! -e "$tmp/proc-901" ] && [ ! -e "$tmp/proc-902" ]'
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "14 scenarios passed"
