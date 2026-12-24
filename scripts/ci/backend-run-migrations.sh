#!/usr/bin/env bash
# Apply EF Core migrations for a deploy stage (CI).
#
# Prefer a host webhook (MIGRATE_WEBHOOK_URL). Fallback: DATABASE_CONNECTION + dotnet ef.
#
# Env:
#   STAGE                      staging|canary|production
#   MIGRATE_WEBHOOK_URL        optional POST target
#   DATABASE_CONNECTION        optional Npgsql connection string for runner-side update
#   GIT_SHA, IMAGE             optional metadata for webhook
#   SKIP_IF_UNCONFIGURED       if 1 (default), exit 0 when neither webhook nor connection set
#   EF_MIGRATION_LOCK_TIMEOUT  session lock_timeout for the EF connection only (default 5s)
#
# Production (STAGE=production) stops at 20261207043306_AddManualSaleReentry.
# 20261211014554_AddPosTables and later migrations stay pending in this window.
# The API connection string is not modified. lock_timeout is appended only to the
# string passed to `dotnet ef`.
#
# Webhook: this repo cannot see the host migrator. The JSON body carries
# targetMigration and lockTimeout. The host MUST honor both. A webhook call
# prints a warning because that guarantee is outside this repository.
#
# Docs: docs/DATABASE_MIGRATION_STRATEGY.md

set -euo pipefail

# This cutover window. Do not widen without a new approved checklist.
# HEAD binary is NOT compatible with this pin; do not deploy HEAD to Production until a separate approved window advances both.
PRODUCTION_MIGRATION_TARGET="20261207043306_AddManualSaleReentry"

STAGE="${STAGE:-staging}"
WEBHOOK="${MIGRATE_WEBHOOK_URL:-}"
CONN="${DATABASE_CONNECTION:-}"
GIT_SHA="${GIT_SHA:-}"
IMAGE="${IMAGE:-}"
SKIP_IF_UNCONFIGURED="${SKIP_IF_UNCONFIGURED:-1}"
LOCK_TIMEOUT="${EF_MIGRATION_LOCK_TIMEOUT:-5s}"
TARGET=""
if [[ "${STAGE}" == "production" ]]; then
  TARGET="${PRODUCTION_MIGRATION_TARGET}"
fi

# Npgsql passes Options to the server at connect. A second Options key would
# replace an existing one, so append -c to the existing value when present.
apply_migration_lock_timeout() {
  local cs="$1"
  local timeout="$2"
  if [[ "${cs}" == *lock_timeout* ]]; then
    printf '%s' "${cs}"
    return 0
  fi
  cs="${cs%;}"
  if [[ "${cs}" == "Options="* || "${cs}" == *";Options="* ]]; then
    printf '%s -c lock_timeout=%s' "${cs}" "${timeout}"
    return 0
  fi
  printf '%s;Options=-c lock_timeout=%s' "${cs}" "${timeout}"
}

echo "Backend migrations"
echo "=================="
echo "STAGE=${STAGE}"
if [[ -n "${TARGET}" ]]; then
  echo "TARGET=${TARGET}"
else
  echo "TARGET=<all pending> (non-production)"
fi
echo "LOCK_TIMEOUT=${LOCK_TIMEOUT} (EF session only)"

if [[ -n "${WEBHOOK}" ]]; then
  echo "WARNING: MIGRATE_WEBHOOK_URL is set. This repository does not run dotnet ef." >&2
  echo "WARNING: The host migrator MUST apply targetMigration='${TARGET}' and lock_timeout=${LOCK_TIMEOUT}." >&2
  if [[ "${STAGE}" == "production" ]]; then
    echo "WARNING: An unbounded host update also applies 20261211014554_AddPosTables and later migrations. That is outside this window." >&2
  fi
  echo "Calling migrate webhook…"
  curl -sS -X POST \
    -H 'Content-Type: application/json' \
    --data "{\"action\":\"migrate\",\"stage\":\"${STAGE}\",\"sha\":\"${GIT_SHA}\",\"image\":\"${IMAGE}\",\"targetMigration\":\"${TARGET}\",\"lockTimeout\":\"${LOCK_TIMEOUT}\"}" \
    "${WEBHOOK}"
  echo
  echo "Migrate webhook invoked."
  exit 0
fi

if [[ -n "${CONN}" ]]; then
  MIGRATE_CONN="$(apply_migration_lock_timeout "${CONN}" "${LOCK_TIMEOUT}")"
  echo "Running dotnet ef database update on runner…"
  if ! command -v dotnet >/dev/null 2>&1; then
    echo "ERROR: dotnet not on PATH" >&2
    exit 2
  fi
  if [[ -n "${TARGET}" ]]; then
    dotnet ef database update "${TARGET}" \
      --project backend/KasseAPI_Final.csproj \
      --startup-project backend/KasseAPI_Final.csproj \
      --configuration Release \
      --connection "${MIGRATE_CONN}"
  else
    dotnet ef database update \
      --project backend/KasseAPI_Final.csproj \
      --startup-project backend/KasseAPI_Final.csproj \
      --configuration Release \
      --connection "${MIGRATE_CONN}"
  fi
  echo "database update finished."
  exit 0
fi

if [[ "${SKIP_IF_UNCONFIGURED}" == "1" ]]; then
  echo "No MIGRATE_WEBHOOK_URL or DATABASE_CONNECTION — skipping (ops must migrate on host)."
  echo "See docs/DATABASE_MIGRATION_STRATEGY.md"
  exit 0
fi

echo "ERROR: migrations required but no webhook/connection configured" >&2
exit 2
