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
# Keycloak's Ingress routes only sign-in for the tenant realm (Ade, 28 November 2026): /realms/<keycloak.realm>/ and /resources/, never the
# whole of /realms/, so the master realm (its token endpoint and its account console) and the admin console aren't reachable from the
# internet. Rendered with helm template: the default, the Preview's values, and a missing realm, which must refuse to render.
set -euo pipefail
repo=$(cd "$(dirname "$0")/../../.." && pwd)
chart=$repo/deploy/helm/insys
failures=0
bad() { echo "FAIL: $*"; failures=$((failures + 1)); }
paths() { # helm's --set values; prints the Keycloak Ingress's paths, one per line
  helm template t "$chart" --set "kms.address=http://bao:8200,objectStore.serviceUrl=http://s3:9000,keycloak.enabled=true,keycloak.ingressHost=id.example.test${1:+,$1}" \
    --show-only templates/keycloak.yaml | awk '/^kind: Ingress/{on=1} on && /- path:/{print $3}'
}
got=$(paths "")
[ "$got" = $'/realms/insys/\n/resources/' ] || bad "the default routes $(tr '\n' ' ' <<<"$got"), not exactly /realms/insys/ and /resources/"
if grep -qx '/realms/' <<<"$got"; then bad "the whole of /realms/ is routed"; fi
if grep -q 'master' <<<"$got"; then bad "the master realm is routed"; fi
got=$(helm template t "$chart" -f "$repo/deploy/preview/values.yaml" --set "ingress.host=preview.example.test,ingress.apiPath=/api/,keycloak.ingressHost=id.preview.example.test,keycloak.hostname=https://id.preview.example.test,authentication.authority=http://insys-keycloak:8080/realms/insys,authentication.issuer=https://id.preview.example.test/realms/insys,console.issuer=https://id.preview.example.test/realms/insys" \
  --show-only templates/keycloak.yaml 2>/dev/null | awk '/^kind: Ingress/{on=1} on && /- path:/{print $3}')
[ "$got" = $'/realms/insys/\n/resources/' ] || bad "the Preview's values route $(tr '\n' ' ' <<<"$got")"
if helm template t "$chart" --set kms.address=http://bao:8200,objectStore.serviceUrl=http://s3:9000,keycloak.enabled=true,keycloak.ingressHost=id.example.test,keycloak.realm= \
    --show-only templates/keycloak.yaml >/dev/null 2>&1; then bad "an empty keycloak.realm rendered (it would route /realms//)"; fi
if helm template t "$chart" --set kms.address=http://bao:8200,objectStore.serviceUrl=http://s3:9000,keycloak.enabled=true,keycloak.ingressHost=id.example.test,keycloak.realm=master \
    --show-only templates/keycloak.yaml >/dev/null 2>&1; then bad "keycloak.realm master rendered: the master realm must never be routed"; fi
[ "$failures" -eq 0 ] || { echo "$failures failure(s)"; exit 1; }
echo "keycloak ingress: only /realms/insys/ and /resources/ are routed"
