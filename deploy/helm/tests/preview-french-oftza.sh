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
# The Preview's french-oftza action (French plan step 5, Ade, 2 December 2026): the console's pinned image first (console_image, tested by
# preview-console-image.sh), then the languages; it needs its confirm word, refuses before any change unless the
# API's deployment says Preview, and runs only the seed's --french-oftza on the runner, through the tunnel, the Keycloak admin password masked and
# passed in the environment, never on a command line. What it changes, maker and checker, is proved by OftzaSeedTests.FrenchOftza_…; no value of
# insys-secrets in its output by preview-every-action-secrets.sh.
# shellcheck disable=SC2016 # patterns over the script's text, as written
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
p=$repo/deploy/preview/preview.sh
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }

grep -A1 '^  french-oftza)' "$p" | grep -q '^    console_image; french_oftza$' || bad "the action isn't the console's image, then french_oftza"
grep -q "fromJSON('\[.*\"french-oftza\"" "$repo/.github/workflows/preview.yml" || bad "french-oftza needs its confirm word"
grep -q 'options: \[.*french-oftza' "$repo/.github/workflows/preview.yml" || bad "french-oftza isn't offered"
body=$(sed -n '/^french_oftza()/,/^}/p' "$p")
grep -q '\[ "$environment" = Preview \] || fail "Stopped before any change' <<<"$body" || bad "french_oftza doesn't stop unless the API's environment is Preview"
grep -q 'mask "$admin"' <<<"$body" || bad "the Keycloak admin password isn't masked"
grep -q 'INSYS_SEED_KEYCLOAK_ADMIN_PASSWORD="$admin" dotnet tools/Insys.Seed/bin/Release/net10.0/Insys.Seed.dll --french-oftza true --environment "$environment"' <<<"$body" \
  || bad "french_oftza doesn't run the seed's --french-oftza with the password in the environment"
if grep -E 'kubectl (apply|patch|delete|exec|set|rollout)|psql' <<<"$body" >/dev/null; then bad "french_oftza changes the cluster or the database itself"; fi

[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "french-oftza: every case as expected"
