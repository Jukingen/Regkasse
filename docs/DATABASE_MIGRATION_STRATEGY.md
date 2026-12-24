# Database migration strategy

**Status:** Binding for all schema changes in Regkasse (EF Core 10 + PostgreSQL).  
**Related:** [`ai/02_DATABASE_CONTRACT.md`](../ai/02_DATABASE_CONTRACT.md) · [`backend/docs/MIGRATION_SQUASH.md`](../backend/docs/MIGRATION_SQUASH.md) · [`DEPLOYMENT.md`](../DEPLOYMENT.md) · AGENTS.md § Database Baseline Rules

**Last updated:** 2026-08-26

---

## Principle

**All migrations must be additive and backward-compatible** with the previously deployed API binary.

| Do | Do not |
|----|--------|
| Add nullable columns, new tables, new indexes | Drop columns/tables in the same release that removes code usage |
| Add FKs with care (nullable first, backfill, then tighten) | Rename columns in place without a dual-write period |
| Keep old API code reading/writing both old and new shapes during transition | Edit committed migration files after they shipped |
| Prefer expand → migrate data → contract | Use `IgnoreQueryFilters()` casually in data scripts |

Cross-tenant and fiscal rules still apply (`ai/02_DATABASE_CONTRACT.md`, `ai/07_DO_NOT_TOUCH.md`).

### Gateway payment intents (do not create `online_payments`)

POS card/PayPal checkout state lives **only** on `gateway_payment_intents` (EF entity `CardPaymentTransaction`). Webhook idempotency lives on `gateway_webhook_events`.

| Do | Do not |
|----|--------|
| Add columns / rename `card_payment_transactions` → `gateway_payment_intents` | Create a parallel `online_payments` table |
| Map DTO flow statuses (`AWAITING_PAYMENT_GATEWAY`, `GATEWAY_SUCCEEDED`) in code | Persist those long flow strings as the DB `status` (use `Pending` / `Succeeded` / …) |
| `DROP TABLE IF EXISTS online_payments` as a safety-net migration | Reintroduce `online_payments` in a later `dotnet ef migrations add` |

`online_payments` is **deprecated and must not exist**. A leftover local table is dropped by `20260826180000_DropOnlinePaymentsIfExists`. Do not add an `OnlinePayment` entity or `DbSet<OnlinePayment>`.

Chain (unapplied as of 2026-08-26 local `kasse_db`):

1. `20260826140000_AddCardPaymentGatewayIntentColumns`
2. `20260826160000_RenameToGatewayPaymentIntents`
3. `20260826180000_DropOnlinePaymentsIfExists`
4. `20260826190000_CreateGatewayWebhookEvents`

---

## Migration types

### 1. Schema migration (expand)

- Add tables / columns / indexes only.
- New columns: **nullable** or with a safe **server default** so old app versions keep working.
- No irreversible deletes.
- Ship with (or before) code that *optionally* uses the new shape.

```bash
cd backend
dotnet ef migrations add AddSomethingDescriptive \
  --project KasseAPI_Final.csproj \
  --startup-project KasseAPI_Final.csproj
```

Review the generated `Up`/`Down`. Prefer hand-written additive SQL when EF would drop/recreate.

### 2. Data migration (backfill)

- Separate step from schema introduce when possible (second migration or hosted/one-shot job).
- Idempotent: safe to re-run.
- Batch large tables; avoid long locks on hot fiscal tables.
- Can run **after** the new binary is live if the app tolerates null/empty until backfill finishes.

### 3. Schema removal (contract) — delayed

- Only after a **deprecation period of at least two releases** (code no longer reads/writes the old shape).
- Announce in release notes; confirm Staging + Canary for a full cycle.
- Prefer soft-delete / `is_deleted` / ignore unused columns over hard drops when unsure.
- Never combine “stop writing column X” and “DROP COLUMN X” in the same release.

---

## Creating safe migrations

1. Read AGENTS.md § Do NOT / Database Baseline Rules and `ai/02_DATABASE_CONTRACT.md`.
2. Sketch expand → backfill → contract; implement **expand** only in the first PR.
3. `dotnet ef migrations add …` then inspect SQL (especially fiscal / Identity / `tenant_id`).
4. Add or extend unit/integration tests that assume the new schema.
5. Document rollback posture in the PR (usually: **roll back the app, leave additive schema**).

### Naming

Use clear, English names: `AddDepExportAuditEntries`, `AddTenantSettingsFeatureFlags` — not `FixStuff2`.

### Multi-tenant

- New tenant-scoped tables: non-null `tenant_id`, index, EF global filter via `ITenantEntity`.
- Cross-tenant access remains HTTP **404**.

---

## Testing on Staging first

| Step | Action |
|------|--------|
| 1 | Merge to `main` → Backend CI deploys **Staging** and runs migrations automatically |
| 2 | Confirm `GET /health/migrations` → `pendingCount: 0`, status Healthy |
| 3 | Smoke + FA `/admin/database/migrations` shows new migration as applied |
| 4 | Promote `release/*` → **Canary** (migrations auto; limited tenants) |
| 5 | Tag `v*` / manual production → **migrate job with Environment approval**, then deploy |

Never apply an untested migration SQL directly on Production outside this pipeline.

Local dry-run against a **copy** of Staging (not Production):

```bash
dotnet ef database update \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj \
  --connection "<staging-copy-connection>"
```

Empty-DB / baseline notes: [`backend/docs/MIGRATION_SQUASH.md`](../backend/docs/MIGRATION_SQUASH.md).

---

## CI/CD pipeline (migrations)

| Stage | When | Migrations | Approval |
|-------|------|------------|----------|
| **Staging** | Push `main` / auto promote | Automatic before app deploy webhook | Optional Environment `backend-staging` |
| **Canary** | `release/*` or manual canary | Automatic before deploy; smoke includes `/health/migrations` | Environment `backend-canary` |
| **Production** | Tag `v*` / manual production | Dedicated migrate job | **Required** Environment `backend-production-migrations` reviewers, then app deploy |

Reusable workflow: [`.github/workflows/deploy-backend-stage.yml`](../.github/workflows/deploy-backend-stage.yml)  
Script: [`scripts/ci/backend-run-migrations.sh`](../scripts/ci/backend-run-migrations.sh)

### Secrets / vars

| Name | Purpose |
|------|---------|
| `BACKEND_*_MIGRATE_WEBHOOK_URL` | Preferred: host runs the migrate job. The host must honor `targetMigration` and `lockTimeout` in the JSON body. This repo cannot see that script. |
| `BACKEND_*_DATABASE_CONNECTION` | Fallback: CI runner runs EF update (use carefully; prefer webhook). `scripts/ci/backend-run-migrations.sh` appends `Options=-c lock_timeout=…` on a copy of this string. The API process does not use that copy. |
| `EF_MIGRATION_LOCK_TIMEOUT` | Optional. Default `5s`. Applied only to the EF session (`lock_timeout`), not to `docker-compose.prod.yml` or the systemd API connection. |
| GitHub Environments | `backend-staging`, `backend-canary`, `backend-production-migrations`, `backend-production` |

Production (`STAGE=production`, and `scripts/ops/deploy-production.sh`) updates only to `20261207043306_AddManualSaleReentry`. `20261211014554_AddPosTables` and later migrations stay pending. Relative to a HEAD checkout, these migrations show as pending; relative to the pin-target binary that actually runs in Production during this window, they are absent from the assembly and pendingCount is 0. The pin-target binary is the one StartupMigrationGuard evaluates in Production. Staging, canary, `scripts/run-staging-local.ps1`, and `fiscal-validation.yml` still apply every pending migration.

The current Production pin is `20261207043306_AddManualSaleReentry`. The HEAD binary is intentionally not deployable to Production during this window because `StartupMigrationGuard` will reject pending migrations. Advancing the pin requires a separate approved checklist and a matching binary release.

Payload for migrate webhook:

```json
{
  "action": "migrate",
  "stage": "production",
  "sha": "…",
  "image": "…",
  "targetMigration": "20261207043306_AddManualSaleReentry",
  "lockTimeout": "5s"
}
```

`targetMigration` is empty when `STAGE` is not production (host applies all pending). The script prints a warning on every webhook call: the host guarantee is not checked here.

### Canary rollback plan (migrations)

Additive schema is **not** rolled back on smoke failure:

1. App rollback webhook restores previous image.
2. New columns/tables remain (harmless to old binary if expand rules were followed).
3. Do **not** run `dotnet ef migrations remove` / manual `Down()` on Production.
4. Fix forward with a follow-up additive migration if needed.

---

## Rollback (schema) — last resort only

EF `Down()` / `database update <PreviousMigration>` on Production is **high risk** and usually forbidden when data was written into new columns.

Preferred order:

1. **Roll back application** to previous image (CI rollback webhook / [`scripts/rollback-production.sh`](../scripts/rollback-production.sh)).
2. Keep additive schema; ship a fix-forward migration.
3. Only if a migration destroyed data or violated RKSV integrity: restore from **backup** ([`docs/BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md)), never invent a partial schema rewind without DBA review.

If an absolute schema rollback is required ( Staging/dev only):

```bash
# Identify previous migration id from /health/migrations or:
dotnet ef migrations list --project backend/KasseAPI_Final.csproj

# Target that migration (destructive — Staging only unless approved incident)
dotnet ef database update <PreviousMigrationId> \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj \
  --connection "<connection>"
```

Document the incident, correlation IDs, and backup stamp used.

---

## Observability

| Surface | Auth | Purpose |
|---------|------|---------|
| `GET /health/migrations` | Anonymous | Pending/applied counts for orchestrators |
| `GET /api/health/migrations` | Anonymous | Same JSON via HealthController |
| `GET /api/admin/database/migrations` | Super Admin (`system.critical`) | Full list for FA |
| FA `/admin/database/migrations` | Super Admin | UI dashboard |

Healthy = zero pending migrations relative to the **running** binary’s EF model.  
Degraded = pending migrations (deploy/migrate lag).  
Unhealthy = cannot query `__EFMigrationsHistory` / DB.

Startup still applies pending migrations in Development-style bootstrap where configured; Production should prefer **CI migrate-before-traffic** so cold start does not surprise-apply schema. See `StartupBootstrapRunner`.

---

## Checklist (PR)

- [ ] Additive only (or documented two-release removal)
- [ ] Old API binary remains compatible
- [ ] Tenant / fiscal / Identity impact reviewed
- [ ] Staging plan clear; Canary tenants identified if needed
- [ ] Rollback = app rollback + keep schema (stated in PR)
- [ ] After merge: verify `/health/migrations` on Staging
