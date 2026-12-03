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
# The port-forwards on the server (deploy/preview/preview.sh: forwards; french-upgrade run 47055003540, 3 December 2026), run for real against
# stubbed kubectl, pkill, pgrep and curl: the new forwards start only once the old ones have exited and no API or Keycloak pod is terminating
# or not ready; a forward that won't exit, or a pod that stays terminating, stops the run with what is left. No network, no server.
# shellcheck disable=SC2329,SC2016,SC2034 # the stubs are called by the extracted function; the checks are eval'd strings
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
sed -n '/^forwards()/,/^}/p' "$repo/deploy/preview/preview.sh" > "$tmp/forwards.sh"
grep -q '^forwards()' "$tmp/forwards.sh" || { echo "forwards not found in preview.sh"; exit 1; }

# The stubs: each writes what it did to $tmp/log. OLD_FORWARD_FOR: how many pgrep calls still find the old forward (or "always");
# TERMINATING_FOR: how many pod reads still show an old pod terminating (or "always"); PENDING_ONCE: one read shows a pod with no status yet.
mkdir -p "$tmp/bin"
cat > "$tmp/bin/kubectl" <<'STUB'
#!/usr/bin/env bash
case "$*" in
  "rollout status"*) exit 0 ;;
  "port-forward"*) echo "start $*" >> "$T/log" ;;
  "get pods -l"*)
    n=$(cat "$T/pods" 2>/dev/null || echo 0); echo $((n + 1)) > "$T/pods"; echo "read pods" >> "$T/log"
    if [ "${PENDING_ONCE:-}" = yes ] && [ "$n" = 0 ]; then echo '{"items":[{"metadata":{},"status":{"phase":"Pending"}}]}'
    elif [ "$TERMINATING_FOR" = always ] || [ "$n" -lt "$TERMINATING_FOR" ]; then
      echo '{"items":[{"metadata":{"deletionTimestamp":"2026-12-03T07:28:00Z"},"status":{"phase":"Running","containerStatuses":[{"ready":true}]}},{"metadata":{},"status":{"phase":"Running","containerStatuses":[{"ready":true}]}}]}'
    else echo '{"items":[{"metadata":{},"status":{"phase":"Running","containerStatuses":[{"ready":true}]}},{"metadata":{},"status":{"phase":"Succeeded"}}]}'; fi ;;
  "get pods -o wide"*) echo "  (the pods)" ;;
esac
STUB
cat > "$tmp/bin/pgrep" <<'STUB'
#!/usr/bin/env bash
n=$(cat "$T/pgrep" 2>/dev/null || echo 0); echo $((n + 1)) > "$T/pgrep"
if [ "$OLD_FORWARD_FOR" = always ] || [ "$n" -lt "$OLD_FORWARD_FOR" ]; then echo "old forward still running" >> "$T/log"; echo "123 kubectl port-forward svc/insys-keycloak 18081:8080"; exit 0; fi
echo "old forward gone" >> "$T/log"; exit 1
STUB
printf '#!/usr/bin/env bash\necho "pkill $*" >> "$T/log"\n' > "$tmp/bin/pkill"
printf '#!/usr/bin/env bash\nprintf 200\n' > "$tmp/bin/curl"
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/sleep"
printf '#!/usr/bin/env bash\n:\n' > "$tmp/bin/tail"
chmod +x "$tmp/bin/"*

run() { # OLD_FORWARD_FOR, TERMINATING_FOR, PENDING_ONCE
  rm -f "$tmp/log" "$tmp/pods" "$tmp/pgrep"
  (
    export T=$tmp OLD_FORWARD_FOR=$1 TERMINATING_FOR=$2 PENDING_ONCE=${3:-} PATH="$tmp/bin:$PATH"
    fail() { echo "FAILED: $*"; exit 1; }
    on_server() { bash -c "$1"; }
    # shellcheck disable=SC1091 # extracted at run time
    . "$tmp/forwards.sh"
    forwards
  ) > "$tmp/out" 2>&1
}
failures=0
check() { # name, condition
  if eval "$2"; then echo "PASS $1"; else echo "FAIL $1:"; sed 's/^/  out: /' "$tmp/out"; sed 's/^/  log: /' "$tmp/log" 2>/dev/null; failures=$((failures + 1)); fi
}
first() { grep -n -m1 -- "$1" "$tmp/log" | cut -d: -f1; }
last() { grep -n -- "$1" "$tmp/log" | tail -n 1 | cut -d: -f1; }
started_after() { [ -n "$(first 'start port-forward')" ] && [ "$(first 'start port-forward')" -gt "$(last "$1")" ]; }

run 0 0; check nothing-old-starts-the-forwards 'grep -q "start port-forward svc/insys-api 18080:8080" "$tmp/log" && grep -q "start port-forward svc/insys-keycloak 18081:8080" "$tmp/log"'
run 3 0; check the-forwards-wait-for-the-old-ones-to-exit 'started_after "old forward gone" && [ "$(grep -c "old forward still running" "$tmp/log")" = 3 ]'
run 0 4; check the-forwards-wait-for-terminating-pods 'started_after "read pods" && [ "$(grep -c "read pods" "$tmp/log")" -ge 5 ]'
run 0 0 yes; check a-pod-with-no-status-yet-is-waited-for 'started_after "read pods" && [ "$(grep -c "read pods" "$tmp/log")" -ge 3 ]'
status=0; run always 0 || status=$?
check an-old-forward-that-wont-exit-stops-the-run '[ $status -ne 0 ] && grep -q "pkill -9" "$tmp/log" && grep -q "still running after 30 s" "$tmp/out" && ! grep -q "start port-forward" "$tmp/log"'
status=0; run 0 always || status=$?
check a-pod-that-stays-terminating-stops-the-run '[ $status -ne 0 ] && grep -q "still terminating or not ready" "$tmp/out" && ! grep -q "start port-forward" "$tmp/log"'
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "6 scenarios passed"
