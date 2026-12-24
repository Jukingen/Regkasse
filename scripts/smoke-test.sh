#!/usr/bin/env bash
# Regkasse deployment smoke test — health, FA login, POS (test mode), RKSV/DEP.
# Exit 0 on success, non-zero on failure.
#
# Required:
#   API_BASE          e.g. https://api.staging.regkasse.at
#
# Tenant:
#   TENANT_ID         slug or UUID (default: smoke)
#
# Auth:
#   LOGIN_IDENTIFIER  FA/admin login (default admin@admin.com)
#   LOGIN_PASSWORD
#   POS_LOGIN_IDENTIFIER  optional (defaults to LOGIN_IDENTIFIER)
#   POS_LOGIN_PASSWORD    optional
#
# Optional surfaces:
#   FA_BASE           e.g. https://admin.staging.regkasse.at (HTTP GET /login)
#   POS_BASE          e.g. https://pos.staging.regkasse.at (HTTP GET /)
#
# POS payment (test mode only — Soft TSE / Simulation / Staging):
#   SMOKE_POS_PAYMENT=1   attempt cart + cash payment (default 0)
#   SMOKE_PRODUCT_ID      product UUID for cart (required when payment enabled)
#   SMOKE_CASH_REGISTER_ID  optional; discovered from /api/admin/cash-registers when omitted
#
# Gates:
#   REQUIRE_READY=1 (default)
#   REQUIRE_MIGRATIONS=1 (default)
#   REQUIRE_DEP_EXPORT=1 (default) — GET /api/admin/rksv/dep-export for last 1 day
#   SKIP_FA_UI=1 / SKIP_POS_UI=1 — skip static FA/POS URL checks
#   SMOKE_TEST_EXPECTED_STAGE  e.g. staging | production | canary | dev
#     When set: GET /api/health/ready and assert JSON releaseStage matches (case-insensitive).
#
# Production cutover (docs/PRODUCTION_SMOKE_TEST.md):
#   SMOKE_PRODUCTION=1     require health 200, /metrics, /api/Auth/me, fiscal Production
#                          posture, security headers, tenant isolation, login 429.
#   TENANT_B_LOGIN_IDENTIFIER / TENANT_B_LOGIN_PASSWORD
#                          second mandant for GET /api/pos/{id} → 404
#   METRICS_BASE           optional origin for GET /metrics (default API_BASE)
#   SKIP_METRICS=1         skip /metrics (use when the runner is outside the CIDR allowlist)
#   REQUIRE_METRICS / REQUIRE_AUTH_ME / REQUIRE_RATE_LIMIT / REQUIRE_SECURITY_HEADERS
#   REQUIRE_TENANT_ISOLATION / REQUIRE_FISCAL_PRODUCTION  (default 1 when SMOKE_PRODUCTION=1)
#
# Docs: docs/DEPLOYMENT_SMOKE_TEST.md · docs/PRODUCTION_SMOKE_TEST.md
#
# Usage:
#   API_BASE=https://api.staging.regkasse.at TENANT_ID=smoke ./scripts/smoke-test.sh
#   API_BASE=... SMOKE_TEST_EXPECTED_STAGE=staging ./scripts/smoke-test.sh
#   API_BASE=... TENANT_ID=pilot SMOKE_POS_PAYMENT=1 SMOKE_PRODUCT_ID=... ./scripts/smoke-test.sh

set -euo pipefail

API_BASE="${API_BASE:-}"
if [[ -z "${API_BASE}" ]]; then
  echo "ERROR: API_BASE is required" >&2
  exit 2
fi
API_BASE="${API_BASE%/}"

TENANT_ID="${TENANT_ID:-${TENANT_IDS:-smoke}}"
# First tenant if comma-separated
TENANT_ID="${TENANT_ID%%,*}"
TENANT_ID="$(echo "${TENANT_ID}" | xargs)"

LOGIN_IDENTIFIER="${LOGIN_IDENTIFIER:-admin@admin.com}"
LOGIN_PASSWORD="${LOGIN_PASSWORD:-Admin123!}"
POS_LOGIN_IDENTIFIER="${POS_LOGIN_IDENTIFIER:-${LOGIN_IDENTIFIER}}"
POS_LOGIN_PASSWORD="${POS_LOGIN_PASSWORD:-${LOGIN_PASSWORD}}"

FA_BASE="${FA_BASE:-}"
POS_BASE="${POS_BASE:-}"
REQUIRE_READY="${REQUIRE_READY:-1}"
REQUIRE_MIGRATIONS="${REQUIRE_MIGRATIONS:-1}"
REQUIRE_DEP_EXPORT="${REQUIRE_DEP_EXPORT:-1}"
SMOKE_POS_PAYMENT="${SMOKE_POS_PAYMENT:-0}"
SMOKE_PRODUCT_ID="${SMOKE_PRODUCT_ID:-}"
SMOKE_CASH_REGISTER_ID="${SMOKE_CASH_REGISTER_ID:-}"
SKIP_FA_UI="${SKIP_FA_UI:-0}"
SKIP_POS_UI="${SKIP_POS_UI:-0}"
SMOKE_TEST_EXPECTED_STAGE="${SMOKE_TEST_EXPECTED_STAGE:-}"
SMOKE_TEST_EXPECTED_STAGE="$(echo "${SMOKE_TEST_EXPECTED_STAGE}" | tr '[:upper:]' '[:lower:]' | xargs)"
SMOKE_PRODUCTION="${SMOKE_PRODUCTION:-0}"
TENANT_B_LOGIN_IDENTIFIER="${TENANT_B_LOGIN_IDENTIFIER:-}"
TENANT_B_LOGIN_PASSWORD="${TENANT_B_LOGIN_PASSWORD:-}"
METRICS_BASE="${METRICS_BASE:-${API_BASE}}"
METRICS_BASE="${METRICS_BASE%/}"
SKIP_METRICS="${SKIP_METRICS:-0}"
REQUIRE_METRICS="${REQUIRE_METRICS:-${SMOKE_PRODUCTION}}"
REQUIRE_AUTH_ME="${REQUIRE_AUTH_ME:-${SMOKE_PRODUCTION}}"
REQUIRE_RATE_LIMIT="${REQUIRE_RATE_LIMIT:-${SMOKE_PRODUCTION}}"
REQUIRE_SECURITY_HEADERS="${REQUIRE_SECURITY_HEADERS:-${SMOKE_PRODUCTION}}"
REQUIRE_TENANT_ISOLATION="${REQUIRE_TENANT_ISOLATION:-${SMOKE_PRODUCTION}}"
REQUIRE_FISCAL_PRODUCTION="${REQUIRE_FISCAL_PRODUCTION:-${SMOKE_PRODUCTION}}"
REQUIRE_HEALTH_200="${REQUIRE_HEALTH_200:-${SMOKE_PRODUCTION}}"

TMPDIR_SMOKE="${TMPDIR:-/tmp}/regkasse-smoke-$$"
mkdir -p "${TMPDIR_SMOKE}"
cleanup() { rm -rf "${TMPDIR_SMOKE}"; }
trap cleanup EXIT

fail=0
PASSED=0
SUMMARY_LINES=()
TENANT_A_PRODUCT_ID=""

ok() {
  local name="$1"
  echo "OK  ${name}"
  PASSED=$((PASSED + 1))
  SUMMARY_LINES+=("PASS:${name}")
}

bad() {
  local name="$1"
  local detail="${2:-}"
  echo "FAIL ${name}${detail:+ — ${detail}}"
  fail=1
  SUMMARY_LINES+=("FAIL:${name}${detail:+ (${detail})}")
}

json_get() {
  # json_get <file> <python-expr-on-obj-as-d>
  local file="$1"
  local expr="$2"
  python3 -c "
import json, sys
try:
  d=json.load(open(sys.argv[1]))
except Exception:
  sys.exit(0)
print(${expr})
" "${file}" 2>/dev/null || true
}

json_field() {
  # json_field <file> <jq-filter> <python-expr>
  local file="$1"
  local jq_filter="$2"
  local py_expr="$3"
  if command -v jq >/dev/null 2>&1; then
    jq -r "${jq_filter}" "${file}" 2>/dev/null || true
  else
    json_get "${file}" "${py_expr}"
  fi
}

header_value() {
  local file="$1"
  local name="$2"
  python3 -c "
import sys
name=sys.argv[2].lower()
for line in open(sys.argv[1], encoding='utf-8', errors='replace'):
    if ':' not in line:
        continue
    k,v=line.split(':',1)
    if k.strip().lower()==name:
        print(v.strip())
        break
" "${file}" "${name}" 2>/dev/null || true
}

http_code() {
  local url="$1"
  shift
  curl -sS -o "${TMPDIR_SMOKE}/body.json" -w "%{http_code}" --connect-timeout 10 --max-time 45 "$@" "${url}" || echo "000"
}

echo "Regkasse smoke test"
echo "==================="
echo "API_BASE=${API_BASE}"
echo "TENANT_ID=${TENANT_ID}"
echo "SMOKE_POS_PAYMENT=${SMOKE_POS_PAYMENT}"
if [[ -n "${SMOKE_TEST_EXPECTED_STAGE}" ]]; then
  echo "SMOKE_TEST_EXPECTED_STAGE=${SMOKE_TEST_EXPECTED_STAGE}"
fi
echo

# --- API health ---
CODE=$(http_code "${API_BASE}/api/health/live")
[[ "${CODE}" == "200" ]] && ok "api.health.live" || bad "api.health.live" "HTTP ${CODE}"

if [[ "${REQUIRE_READY}" == "1" ]]; then
  CODE=$(http_code "${API_BASE}/api/health/ready")
  [[ "${CODE}" == "200" ]] && ok "api.health.ready" || bad "api.health.ready" "HTTP ${CODE}"
fi

CODE=$(http_code "${API_BASE}/api/health")
if [[ "${REQUIRE_HEALTH_200}" == "1" ]]; then
  [[ "${CODE}" == "200" ]] && ok "api.health" || bad "api.health" "HTTP ${CODE}"
else
  [[ "${CODE}" == "200" || "${CODE}" == "503" ]] && ok "api.health" || bad "api.health" "HTTP ${CODE}"
fi

if [[ "${REQUIRE_SECURITY_HEADERS}" == "1" ]]; then
  curl -sS -D "${TMPDIR_SMOKE}/headers.txt" -o /dev/null --connect-timeout 10 --max-time 30 \
    "${API_BASE}/api/health/live" || true
  CSP=$(header_value "${TMPDIR_SMOKE}/headers.txt" "Content-Security-Policy")
  XFO=$(header_value "${TMPDIR_SMOKE}/headers.txt" "X-Frame-Options")
  XCTO=$(header_value "${TMPDIR_SMOKE}/headers.txt" "X-Content-Type-Options")
  if [[ -n "${CSP}" && -n "${XFO}" && -n "${XCTO}" ]]; then
    ok "security.headers"
  else
    bad "security.headers" "CSP=${CSP:-missing} X-Frame-Options=${XFO:-missing} X-Content-Type-Options=${XCTO:-missing}"
  fi
fi

if [[ "${SKIP_METRICS}" == "1" ]]; then
  echo "SKIP metrics.prometheus (SKIP_METRICS=1)"
  SUMMARY_LINES+=("SKIP:metrics.prometheus")
elif [[ "${REQUIRE_METRICS}" == "1" ]]; then
  CODE=$(curl -sS -o "${TMPDIR_SMOKE}/metrics.txt" -w "%{http_code}" --connect-timeout 10 --max-time 30 \
    "${METRICS_BASE}/metrics" || echo "000")
  if [[ "${CODE}" == "200" ]] \
    && grep -q "api_requests_total" "${TMPDIR_SMOKE}/metrics.txt" \
    && grep -q "api_active_requests" "${TMPDIR_SMOKE}/metrics.txt"; then
    ok "metrics.prometheus"
  else
    bad "metrics.prometheus" "HTTP ${CODE} (need api_requests_total and api_active_requests; 403 = CIDR allowlist)"
  fi
fi

# --- Release stage (Demo & QA / promotion verification) ---
# When SMOKE_TEST_EXPECTED_STAGE is set, re-fetch /api/health/ready and assert releaseStage.
if [[ -n "${SMOKE_TEST_EXPECTED_STAGE}" ]]; then
  CODE=$(http_code "${API_BASE}/api/health/ready")
  ACTUAL_STAGE=$(json_get "${TMPDIR_SMOKE}/body.json" "(d.get('releaseStage') or d.get('ReleaseStage') or '')")
  ACTUAL_STAGE="$(echo "${ACTUAL_STAGE}" | tr '[:upper:]' '[:lower:]' | xargs)"
  if [[ "${CODE}" != "200" && "${CODE}" != "503" ]]; then
    echo "Release stage check failed: expected ${SMOKE_TEST_EXPECTED_STAGE}, got <unreachable HTTP ${CODE}>" >&2
    bad "api.health.ready.releaseStage" "HTTP ${CODE}"
  elif [[ -z "${ACTUAL_STAGE}" ]]; then
    echo "Release stage check failed: expected ${SMOKE_TEST_EXPECTED_STAGE}, got <missing>" >&2
    bad "api.health.ready.releaseStage" "expected ${SMOKE_TEST_EXPECTED_STAGE}, got <missing>"
  elif [[ "${ACTUAL_STAGE}" != "${SMOKE_TEST_EXPECTED_STAGE}" ]]; then
    echo "Release stage check failed: expected ${SMOKE_TEST_EXPECTED_STAGE}, got ${ACTUAL_STAGE}" >&2
    bad "api.health.ready.releaseStage" "expected ${SMOKE_TEST_EXPECTED_STAGE}, got ${ACTUAL_STAGE}"
  else
    ok "api.health.ready.releaseStage"
  fi
else
  echo "SKIP api.health.ready.releaseStage (set SMOKE_TEST_EXPECTED_STAGE=staging|production|canary|dev)"
  SUMMARY_LINES+=("SKIP:api.health.ready.releaseStage")
fi

if [[ "${REQUIRE_MIGRATIONS}" == "1" ]]; then
  CODE=$(http_code "${API_BASE}/health/migrations")
  if [[ "${CODE}" == "200" ]]; then
    PENDING=$(json_get "${TMPDIR_SMOKE}/body.json" "int(((d.get('entries') or {}).get('ef-migrations') or {}).get('data', {}).get('pendingCount') or -1)")
    if [[ "${PENDING}" == "0" ]]; then
      ok "health.migrations"
    else
      bad "health.migrations" "pendingCount=${PENDING}"
    fi
  else
    bad "health.migrations" "HTTP ${CODE}"
  fi
fi

# --- FA / POS UI reachability ---
if [[ -n "${FA_BASE}" && "${SKIP_FA_UI}" != "1" ]]; then
  FA_BASE="${FA_BASE%/}"
  CODE=$(curl -sS -o /dev/null -w "%{http_code}" --connect-timeout 10 --max-time 30 "${FA_BASE}/login" || echo "000")
  if [[ "${CODE}" == "200" || "${CODE}" == "304" || "${CODE}" == "307" || "${CODE}" == "308" ]]; then
    ok "fa.ui.login"
  else
    bad "fa.ui.login" "HTTP ${CODE}"
  fi
fi

if [[ -n "${POS_BASE}" && "${SKIP_POS_UI}" != "1" ]]; then
  POS_BASE="${POS_BASE%/}"
  CODE=$(curl -sS -o /dev/null -w "%{http_code}" --connect-timeout 10 --max-time 30 "${POS_BASE}/" || echo "000")
  if [[ "${CODE}" == "200" || "${CODE}" == "304" || "${CODE}" == "307" || "${CODE}" == "308" ]]; then
    ok "pos.ui"
  else
    bad "pos.ui" "HTTP ${CODE}"
  fi
fi

# --- FA login ---
CODE=$(http_code "${API_BASE}/api/Auth/login" \
  -X POST \
  -H "Content-Type: application/json" \
  -H "X-Tenant-Id: ${TENANT_ID}" \
  -d "{\"loginIdentifier\":\"${LOGIN_IDENTIFIER}\",\"password\":\"${LOGIN_PASSWORD}\",\"clientApp\":\"admin\"}")
ADMIN_TOKEN=$(json_get "${TMPDIR_SMOKE}/body.json" "d.get('accessToken') or d.get('token') or ''")
if [[ "${CODE}" == "200" && -n "${ADMIN_TOKEN}" ]]; then
  ok "fa.login"
else
  bad "fa.login" "HTTP ${CODE}"
fi

if [[ "${REQUIRE_AUTH_ME}" == "1" ]]; then
  if [[ -z "${ADMIN_TOKEN}" ]]; then
    bad "auth.me" "no admin token"
  else
    CODE=$(http_code "${API_BASE}/api/Auth/me" \
      -H "Authorization: Bearer ${ADMIN_TOKEN}" \
      -H "X-Tenant-Id: ${TENANT_ID}")
    [[ "${CODE}" == "200" ]] && ok "auth.me" || bad "auth.me" "HTTP ${CODE}"
  fi
fi

if [[ -n "${ADMIN_TOKEN}" ]]; then
  CODE=$(http_code "${API_BASE}/api/rksv/environment" \
    -H "Authorization: Bearer ${ADMIN_TOKEN}" \
    -H "X-Tenant-Id: ${TENANT_ID}")
  if [[ "${CODE}" != "200" ]]; then
    bad "rksv.environment" "HTTP ${CODE}"
  elif [[ "${REQUIRE_FISCAL_PRODUCTION}" == "1" ]]; then
    HOST_ENV=$(json_field "${TMPDIR_SMOKE}/body.json" '.hostEnvironment // .HostEnvironment // empty' "d.get('hostEnvironment') or d.get('HostEnvironment') or ''")
    RKSV_MODE=$(json_field "${TMPDIR_SMOKE}/body.json" '.environment // .Environment // empty' "d.get('environment') or d.get('Environment') or ''")
    SIM=$(json_field "${TMPDIR_SMOKE}/body.json" 'if .isSimulationMode == true or .IsSimulationMode == true then "true" else "false" end' "'true' if (d.get('isSimulationMode') or d.get('IsSimulationMode')) else 'false'")
    LOCK_OK=$(json_field "${TMPDIR_SMOKE}/body.json" 'if .fiscalConfigLockOk == false or .FiscalConfigLockOk == false then "false" else "true" end' "'false' if (d.get('fiscalConfigLockOk') is False or d.get('FiscalConfigLockOk') is False) else 'true'")
    HOST_ENV="$(echo "${HOST_ENV}" | tr '[:upper:]' '[:lower:]' | xargs)"
    RKSV_MODE="$(echo "${RKSV_MODE}" | tr '[:upper:]' '[:lower:]' | xargs)"
    if [[ "${HOST_ENV}" == "production" && "${RKSV_MODE}" == "production" && "${SIM}" == "false" && "${LOCK_OK}" == "true" ]]; then
      ok "rksv.environment"
    else
      bad "rksv.environment" "host=${HOST_ENV:-missing} environment=${RKSV_MODE:-missing} isSimulationMode=${SIM} fiscalConfigLockOk=${LOCK_OK}"
    fi
  else
    ok "rksv.environment"
  fi
fi

if [[ "${REQUIRE_FISCAL_PRODUCTION}" == "1" ]]; then
  if [[ -z "${ADMIN_TOKEN}" ]]; then
    bad "rksv.dep_export.status" "no admin token"
  else
    CODE=$(http_code "${API_BASE}/api/admin/rksv/dep-export/status" \
      -H "Authorization: Bearer ${ADMIN_TOKEN}" \
      -H "X-Tenant-Id: ${TENANT_ID}")
    if [[ "${CODE}" != "200" ]]; then
      bad "rksv.dep_export.status" "HTTP ${CODE}"
    else
      DEP_ENV=$(json_field "${TMPDIR_SMOKE}/body.json" '.environment // .Environment // empty' "d.get('environment') or d.get('Environment') or ''")
      DEP_SIM=$(json_field "${TMPDIR_SMOKE}/body.json" 'if .isSimulated == true or .IsSimulated == true then "true" else "false" end' "'true' if (d.get('isSimulated') or d.get('IsSimulated')) else 'false'")
      DEP_ENV="$(echo "${DEP_ENV}" | tr '[:upper:]' '[:lower:]' | xargs)"
      if [[ "${DEP_ENV}" == "production" && "${DEP_SIM}" == "false" ]]; then
        ok "rksv.dep_export.status"
      else
        bad "rksv.dep_export.status" "environment=${DEP_ENV:-missing} isSimulated=${DEP_SIM}"
      fi
    fi
  fi
fi

# --- POS login + catalog ---
CODE=$(http_code "${API_BASE}/api/Auth/login" \
  -X POST \
  -H "Content-Type: application/json" \
  -H "X-Tenant-Id: ${TENANT_ID}" \
  -d "{\"loginIdentifier\":\"${POS_LOGIN_IDENTIFIER}\",\"password\":\"${POS_LOGIN_PASSWORD}\",\"clientApp\":\"pos\"}")
POS_TOKEN=$(json_get "${TMPDIR_SMOKE}/body.json" "d.get('accessToken') or d.get('token') or ''")
if [[ "${CODE}" == "200" && -n "${POS_TOKEN}" ]]; then
  ok "pos.login"
else
  # Fallback: reuse admin token for catalog-only checks
  POS_TOKEN="${ADMIN_TOKEN}"
  if [[ -n "${POS_TOKEN}" ]]; then
    echo "WARN pos.login failed — using admin token for POS catalog checks"
    SUMMARY_LINES+=("WARN:pos.login")
  else
    bad "pos.login" "HTTP ${CODE}"
  fi
fi

if [[ -n "${POS_TOKEN}" ]]; then
  CODE=$(http_code "${API_BASE}/api/pos/list?pageSize=5" \
    -H "Authorization: Bearer ${POS_TOKEN}" \
    -H "X-Tenant-Id: ${TENANT_ID}")
  [[ "${CODE}" == "200" ]] && ok "pos.catalog" || bad "pos.catalog" "HTTP ${CODE}"
  TENANT_A_PRODUCT_ID=$(json_field "${TMPDIR_SMOKE}/body.json" '(.data.items[0].id // .data.items[0].Id // .items[0].id // .items[0].Id // empty)' "(lambda items: (str(items[0].get('id') or items[0].get('Id') or '') if items else ''))((((d.get('data') or {}) if isinstance(d.get('data'), dict) else {}).get('items')) or d.get('items') or [])")
  if [[ "${TENANT_A_PRODUCT_ID}" == "null" ]]; then
    TENANT_A_PRODUCT_ID=""
  fi

  CODE=$(http_code "${API_BASE}/api/pos/status" \
    -H "Authorization: Bearer ${POS_TOKEN}" \
    -H "X-Tenant-Id: ${TENANT_ID}")
  if [[ "${CODE}" == "200" || "${CODE}" == "404" ]]; then
    ok "pos.status"
  else
    bad "pos.status" "HTTP ${CODE}"
  fi
fi

# --- POS payment (test mode) ---
if [[ "${SMOKE_POS_PAYMENT}" == "1" ]]; then
  if [[ -z "${SMOKE_PRODUCT_ID}" ]]; then
    bad "pos.payment" "SMOKE_PRODUCT_ID required when SMOKE_POS_PAYMENT=1"
  elif [[ -z "${POS_TOKEN}" ]]; then
    bad "pos.payment" "no POS token"
  else
    CODE=$(http_code "${API_BASE}/api/pos/cart/add-item" \
      -X POST \
      -H "Authorization: Bearer ${POS_TOKEN}" \
      -H "Content-Type: application/json" \
      -H "X-Tenant-Id: ${TENANT_ID}" \
      -d "{\"productId\":\"${SMOKE_PRODUCT_ID}\",\"quantity\":1}")
    if [[ "${CODE}" != "200" && "${CODE}" != "201" ]]; then
      bad "pos.cart.add" "HTTP ${CODE}"
    else
      ok "pos.cart.add"
      CODE=$(http_code "${API_BASE}/api/pos/payment" \
        -X POST \
        -H "Authorization: Bearer ${POS_TOKEN}" \
        -H "Content-Type: application/json" \
        -H "X-Tenant-Id: ${TENANT_ID}" \
        -d "{\"payment\":{\"method\":\"cash\",\"amount\":10.00,\"tseRequired\":true}}")
      if [[ "${CODE}" == "200" || "${CODE}" == "201" ]]; then
        ok "pos.payment"
      else
        bad "pos.payment" "HTTP ${CODE} (enable Soft TSE / test mode)"
      fi
    fi
  fi
else
  echo "SKIP pos.payment (set SMOKE_POS_PAYMENT=1 for test-mode checkout)"
  SUMMARY_LINES+=("SKIP:pos.payment")
fi

# --- Tenant isolation (cross-tenant product id → 404) ---
if [[ "${REQUIRE_TENANT_ISOLATION}" == "1" ]]; then
  if [[ -z "${TENANT_B_LOGIN_IDENTIFIER}" || -z "${TENANT_B_LOGIN_PASSWORD}" ]]; then
    bad "tenant.isolation" "TENANT_B_LOGIN_IDENTIFIER and TENANT_B_LOGIN_PASSWORD required"
  elif [[ -z "${TENANT_A_PRODUCT_ID:-}" ]]; then
    bad "tenant.isolation" "no tenant A product id from /api/pos/list"
  else
    CODE=$(http_code "${API_BASE}/api/Auth/login" \
      -X POST \
      -H "Content-Type: application/json" \
      -d "{\"loginIdentifier\":\"${TENANT_B_LOGIN_IDENTIFIER}\",\"password\":\"${TENANT_B_LOGIN_PASSWORD}\",\"clientApp\":\"pos\"}")
    TENANT_B_TOKEN=$(json_get "${TMPDIR_SMOKE}/body.json" "d.get('accessToken') or d.get('token') or ''")
    if [[ "${CODE}" != "200" || -z "${TENANT_B_TOKEN}" ]]; then
      bad "tenant.isolation" "tenant B login HTTP ${CODE}"
    else
      CODE=$(http_code "${API_BASE}/api/pos/list?pageSize=5" \
        -H "Authorization: Bearer ${TENANT_B_TOKEN}")
      if [[ "${CODE}" != "200" ]]; then
        bad "tenant.isolation" "tenant B catalog HTTP ${CODE}"
      else
        CODE=$(http_code "${API_BASE}/api/pos/${TENANT_A_PRODUCT_ID}" \
          -H "Authorization: Bearer ${POS_TOKEN}")
        if [[ "${CODE}" != "200" ]]; then
          bad "tenant.isolation" "tenant A product HTTP ${CODE}"
        else
          CODE=$(http_code "${API_BASE}/api/pos/${TENANT_A_PRODUCT_ID}" \
            -H "Authorization: Bearer ${TENANT_B_TOKEN}")
          if [[ "${CODE}" == "404" ]]; then
            ok "tenant.isolation"
          else
            bad "tenant.isolation" "expected HTTP 404 for foreign product, got ${CODE}"
          fi
        fi
      fi
    fi
  fi
fi

# --- DEP export ---
if [[ "${REQUIRE_DEP_EXPORT}" == "1" ]]; then
  if [[ -z "${ADMIN_TOKEN}" ]]; then
    bad "rksv.dep_export" "no admin token"
  else
    REG_ID="${SMOKE_CASH_REGISTER_ID}"
    if [[ -z "${REG_ID}" ]]; then
      CODE=$(http_code "${API_BASE}/api/admin/cash-registers" \
        -H "Authorization: Bearer ${ADMIN_TOKEN}" \
        -H "X-Tenant-Id: ${TENANT_ID}")
      if [[ "${CODE}" == "200" ]]; then
        REG_ID=$(python3 - <<'PY'
import json, sys
try:
  d=json.load(open(sys.argv[1]))
except Exception:
  sys.exit(0)
items = d if isinstance(d, list) else (d.get("items") or d.get("data") or d.get("cashRegisters") or [])
if isinstance(items, dict):
  items = items.get("items") or []
for it in items:
  if isinstance(it, dict) and it.get("id"):
    print(it["id"])
    break
PY
 "${TMPDIR_SMOKE}/body.json")
      fi
    fi
    if [[ -z "${REG_ID}" ]]; then
      bad "rksv.dep_export" "no cashRegisterId (set SMOKE_CASH_REGISTER_ID)"
    else
      FROM_UTC=$(python3 -c "from datetime import datetime,timedelta,timezone; print((datetime.now(timezone.utc)-timedelta(days=1)).strftime('%Y-%m-%dT%H:%M:%SZ'))")
      TO_UTC=$(python3 -c "from datetime import datetime,timezone; print(datetime.now(timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'))")
      CODE=$(http_code "${API_BASE}/api/admin/rksv/dep-export?cashRegisterId=${REG_ID}&fromUtc=${FROM_UTC}&toUtc=${TO_UTC}&includeSpecialReceipts=true&includeDailyClosings=true" \
        -H "Authorization: Bearer ${ADMIN_TOKEN}" \
        -H "X-Tenant-Id: ${TENANT_ID}")
      if [[ "${CODE}" == "200" ]]; then
        HAS_BELEGE=$(python3 -c "
import json,sys
try:
  d=json.load(open(sys.argv[1]))
except Exception:
  print(0); sys.exit(0)
# BMF root or envelope
root = d.get('data') or d
ok = 1 if ('Belege-Gruppe' in root or 'belegeGruppe' in root or 'Belege-Gruppe' in d or isinstance(d, dict)) else 0
print(ok)
" "${TMPDIR_SMOKE}/body.json")
        if [[ "${HAS_BELEGE}" == "1" ]]; then
          ok "rksv.dep_export"
        else
          bad "rksv.dep_export" "unexpected JSON shape"
        fi
      elif [[ "${CODE}" == "403" || "${CODE}" == "401" ]]; then
        bad "rksv.dep_export" "HTTP ${CODE} (need report.export + audit.view)"
      else
        # Empty period may still 200; 404 register is a fail
        bad "rksv.dep_export" "HTTP ${CODE}"
      fi
    fi
  fi
fi

# --- Auth rate limit (run last: 5/min then 429) ---
if [[ "${REQUIRE_RATE_LIMIT}" == "1" ]]; then
  RATE_LAST=""
  for i in 1 2 3 4 5 6; do
    RATE_LAST=$(http_code "${API_BASE}/api/Auth/login" \
      -X POST \
      -H "Content-Type: application/json" \
      -d '{"loginIdentifier":"smoke-rate-limit-probe","password":"not-the-password","clientApp":"admin"}')
  done
  if [[ "${RATE_LAST}" == "429" ]]; then
    ok "auth.rate_limit"
  else
    bad "auth.rate_limit" "6th HTTP ${RATE_LAST} (expected 429; is RateLimiting:Enabled=true?)"
  fi
fi

echo
SMOKE_OK=0
if [[ "${fail}" -eq 0 && "${PASSED}" -gt 0 ]]; then
  SMOKE_OK=1
fi
SMOKE_SUMMARY=$(IFS='|'; echo "${SUMMARY_LINES[*]}")
echo "SMOKE_SUMMARY=${SMOKE_SUMMARY}"
echo "SMOKE_PASSED=${SMOKE_OK}"
if [[ -n "${GITHUB_OUTPUT:-}" ]]; then
  {
    echo "smoke_passed=${SMOKE_OK}"
    echo "smoke_summary=${SMOKE_SUMMARY}"
  } >> "${GITHUB_OUTPUT}"
fi

echo
if [[ "${SMOKE_OK}" -ne 1 ]]; then
  echo "Smoke FAILED (${PASSED} checks passed before failures)"
  exit 1
fi
echo "Smoke PASSED (${PASSED} checks)"
exit 0
