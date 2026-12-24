# Production cutover backup and rollback runbook

**Audience:** Operators and Super Admin preparing the first Production cutover and later Production releases.  
**Last updated:** 2026-12-24  
**This file is not a legal RKSV or FinanzOnline compliance certificate.**

Ordered cutover sequence: [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md).  
Host deploy: [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md).  
Backup hub: [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md).  
Restore boundary: [`restore-boundary-notes.md`](restore-boundary-notes.md).  
Schema policy: [`DATABASE_MIGRATION_STRATEGY.md`](DATABASE_MIGRATION_STRATEGY.md).

Do not write secrets into this file. Use placeholders (`YOUR_PASSWORD`, vault refs).

Hosts: `https://api.regkasse.at`, `https://admin.regkasse.at`, `https://pos.regkasse.at`.

---

## 1. What already exists

| Surface | What it does | What it does not do |
|---------|----------------|---------------------|
| System Backup (`Backup:ExecutionAdapterKind=PgDump`) | Worker runs `pg_dump -Fc -Z6` plus a `*.system.zip`. Identity is included. | Does not restore onto Production `DefaultConnection`. |
| Tenant Backup | Mandanten-Admin `*.tenant.zip` export. | Not a `pg_restore` input. |
| FA `/backup`, `POST /api/admin/backup/trigger` | Super Admin System dump, schedule, archive copy. | Production restore. |
| Restore API / drills | Isolated `restore_validation_*` clone, dual Super Admin approval. | Live Production overwrite. |
| `scripts/prepare-rollback-backup.sh` | Archives the current API / FA / POS package trees (secrets excluded). | Database dump. |
| `scripts/rollback-production.sh` | Restores previous **application** files or Docker image, then smoke. | EF `Down`, `pg_restore`, fiscal rewrite. |
| `scripts/ops/deploy-production.sh` | Preflight, package archive, publish, `dotnet ef database update`, restart, smoke. | Automatic Production rollback (unlike Staging). |
| GitHub `backend-production-migrations` | Approved Production migrate job. | Ad-hoc `Down`. |

`rollback.bat` is not in the repository. Use `scripts/rollback-production.sh`.

### `scripts/rollback-production.sh`

Requires `REGKASSE_ROLLBACK_CONFIRM=YES` (or an interactive `YES` prompt).

| Mode | Trigger | Action |
|------|---------|--------|
| `files` (default) | Stamp argument, or `backup/LATEST` under `REGKASSE_ROOT` (default `/var/www/regkasse`) | `rsync` of `backend`, `frontend-admin`, and `frontend` from `backup/<stamp>`. Skips `appsettings.Production.json` and `.env*`. Restarts `regkasse-api` (FA/POS units if present). Health + `scripts/smoke-test.sh`. |
| `docker` | `MODE=docker PREVIOUS_IMAGE=…` | POST rollback webhook, or `docker compose pull/up` of the previous image. Then smoke. |

On success or failure the script can notify `ONCALL_WEBHOOK_URL` or `SLACK_WEBHOOK_URL`. `SKIP_SMOKE=1` skips post-rollback smoke. `REQUIRE_MIGRATIONS` defaults to `0` after rollback because additive schema stays.

Production smoke failure does **not** auto-roll the app. Schema that already migrated stays. Signed receipts and the TSE chain stay.

---

## 2. Backup procedure

Take a verified dump **before** the migrate job. Keep the in-app System Backup as the daily control plane. The pre-cutover dump is an extra, named artifact.

### 2.1 Preconditions

```bash
echo "$ASPNETCORE_ENVIRONMENT"          # Production on the API host
which pg_dump && pg_dump --version
df -h /var/backups
psql "$CONNECTION_STRING" -c 'select current_database(), now();'
```

Confirm Production backup config (see [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) §4.1):

- `Backup:ExecutionAdapterKind=PgDump` (Fake fails Production startup)
- `Backup:PgDumpExecutablePath=/usr/bin/pg_dump`
- `Backup:ArtifactStagingRoot=/var/backups/regkasse/staging`
- `Backup:ExternalArchiveRoot=/var/backups/regkasse/archive` (different volume)
- `Backup:ScheduledBackupEnabled=true`, cron `0 2 * * *`
- `Backup:WorkerEnabled=true`

Create directories if missing:

```bash
sudo mkdir -p /var/backups/regkasse/staging /var/backups/regkasse/archive /var/backups/regkasse/cutover
sudo chown -R regkasse:regkasse /var/backups/regkasse
```

### 2.2 Pre-cutover dump

Stop writes if the window allows (API maintenance). A dump taken while cashiers sell is still valid PostgreSQL, but the cutover stamp should be labeled with the UTC time.

```bash
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
DUMP="/var/backups/regkasse/cutover/pre-cutover-${STAMP}.dump"

# PGPASSWORD from the secret store; never echo it.
export PGHOST=127.0.0.1
export PGPORT=5432
export PGUSER=YOUR_DB_USER
export PGDATABASE=kasse_prod

pg_dump -Fc -Z6 --no-owner --no-acl -f "${DUMP}"
```

`-Fc` is PostgreSQL custom format. `-Z6` matches the System Backup worker (`PgDumpProcessRunner`: `-Fc --no-owner --no-acl -Z6`).

Also trigger a System Backup from FA `/backup` (or `POST /api/admin/backup/trigger`) and record the `backup_runs` id. The worker dump and the manual dump are complementary evidence.

### 2.3 Verify the dump

A dump is usable only after these checks pass. Listing the TOC is not a restore proof. Prefer an isolated restore drill (`restore_validation_*`) as in [`restore-verification-drill-runbook.md`](restore-verification-drill-runbook.md).

```bash
# Non-empty custom-format file (magic PGDMP). Encrypted System dumps start with RKBAK1.
test -s "${DUMP}"
python3 - <<'PY' "${DUMP}"
import sys
p = sys.argv[1]
with open(p, "rb") as f:
    magic = f.read(5)
print(magic)
assert magic == b"PGDMP", magic
PY

pg_restore --list "${DUMP}" | head
sha256sum "${DUMP}" | tee "${DUMP}.sha256"
ls -lh "${DUMP}"
```

Optional isolated restore (never Production `DefaultConnection`):

```bash
# Create an empty clone database on a non-production instance.
createdb -h "$CLONE_HOST" -U "$CLONE_USER" "restore_validation_cutover_${STAMP}"
pg_restore --no-owner --no-acl -d "restore_validation_cutover_${STAMP}" "${DUMP}"
psql -d "restore_validation_cutover_${STAMP}" -c 'select count(*) from "__EFMigrationsHistory";'
```

Record: dump path, SHA-256, byte size, `pg_restore --list` success, operator name, UTC time.

### 2.4 Store safely

| Copy | Location | Rule |
|------|----------|------|
| Staging | `/var/backups/regkasse/staging` | API-writable working copy |
| Archive | `/var/backups/regkasse/archive` | Different disk/volume; SHA-256 after copy |
| Cutover stamp | `/var/backups/regkasse/cutover/` | Named pre-cutover dump + `.sha256` |
| Offsite | Object storage / second host | Copy the cutover dump and the latest succeeded System dump **before** migrate |

Do not leave the only copy on the API VM. Do not commit dumps. Restrict filesystem ACLs to the backup operator group.

If `Backup:EncryptionEnabled=true`, the System artifact starts with `RKBAK1`. Decrypt with the 32-byte `Backup:EncryptionKeyBase64` from the secret store **before** `pg_restore`. Keep the key out of the dump directory.

### 2.5 Frequency and retention

| Kind | Frequency | Retention |
|------|-----------|-----------|
| Pre-cutover dump | Once per Production migrate / cutover window | Keep until D+7 monitoring is clean, then archive with the System legal hold set |
| System Backup | Daily `0 2 * * *` UTC | 90 days operational; **7 years** legal hold (BAO §132) |
| Tenant Backup | On demand | 30 days operational (FA clamp 7–90) |
| Package rollback stamp | Before each app deploy (`prepare-rollback-backup.sh`) | Keep at least the previous two stamps |
| WAL archive (optional PITR) | Continuous when `archive_mode=on` | App rotation default 7 days; logical `pg_dump` cannot WAL-replay |

RPO overdue alert: `Backup:AlertOnNoBackupDays` default 2. Staging disk alert at 80%.

### 2.6 If the backup fails

**Do not start migrate or deploy.**

1. Read `pg_dump` stderr (connection, auth, disk, timeout). Worker codes include `PG_DUMP_FAILED`, `PG_DUMP_TIMEOUT`, `DUMP_FILE_MISSING`, `DUMP_FILE_EMPTY`, `DUMP_FORMAT_INVALID`.
2. Check free space on staging and archive (`df -h /var/backups`).
3. Confirm `pg_dump` version is compatible with the server.
4. Retry once after the cause is fixed.
5. If the retry fails: abort the cutover window, notify on-call (`BackupFailed` / Slack), keep the previous release running.
6. Do not proceed with a zero-byte file, a dump that fails `PGDMP` magic, or a dump whose SHA-256 was not recorded.

---

## 3. Rollback procedure

App binaries can move back. Fiscal history cannot. Do not delete or rewrite payments, receipts, TSE signatures, or FinanzOnline outbox rows.

### 3.1 Decision

| Situation | Action |
|-----------|--------|
| New API/FA/POS build is bad; schema is additive and old binary still runs | Application rollback (§3.2). Leave schema. |
| Migration is additive (`ADD COLUMN`, `CREATE TABLE`, new index) | No database rollback. Fix-forward (§3.4). |
| Migration destroyed data or broke RKSV integrity | Last resort: restore from the pre-cutover dump (§3.3) after DBA + ComplianceOfficer. |
| Need an older git commit on `main` | Open a revert PR. Do not push to `main` directly. Production hosts still roll back by image/stamp, not by `git revert` on the server. |

### 3.2 Application rollback

**Package host (files mode):**

```bash
# Archive current release first if the failed deploy skipped it:
sudo ./scripts/prepare-rollback-backup.sh

# Previous stamp (or backup/LATEST):
sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh
sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh 20261224-120000
```

**Docker / GHCR:**

```bash
REGKASSE_ROLLBACK_CONFIRM=YES \
MODE=docker \
PREVIOUS_IMAGE=ghcr.io/YOUR_ORG/regkasse-api:PREVIOUS_SHA \
ROLLBACK_WEBHOOK_URL="$BACKEND_PRODUCTION_ROLLBACK_WEBHOOK_URL" \
STAGE=production \
./scripts/rollback-production.sh
```

**Admin / POS / marketing:** redeploy the previous FA image (`NEXT_PUBLIC_*` is already baked in), previous POS build, and Vercel/nginx previous marketing build. See [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Rollback.

**Git (source only, via PR):**

```bash
git fetch origin
git switch main
git pull origin main
git switch -c revert/bad-production-release
git revert --no-edit <BAD_COMMIT_SHA>
git push -u origin revert/bad-production-release
gh pr create --base main --title "revert: bad production release" --body "Revert Production release after cutover incident."
```

After application rollback:

```bash
curl -fsS https://api.regkasse.at/api/health/live
curl -fsS https://api.regkasse.at/api/health/ready
curl -fsS https://api.regkasse.at/health/migrations
# Expect pendingCount=0. Extra additive columns may remain; that is expected.
```

### 3.3 Database rollback (destructive migration only)

Use this only when the migrate job destroyed data or violated fiscal integrity. Prefer restore onto a **new** Production instance, then cut DNS, over in-place overwrite.

The API restore endpoints stay validation-only. Live recovery is an operator/DBA procedure.

```bash
# 1. Stop writers
sudo systemctl stop regkasse-api

# 2. Confirm dump integrity
sha256sum -c /var/backups/regkasse/cutover/pre-cutover-STAMP.dump.sha256
pg_restore --list /var/backups/regkasse/cutover/pre-cutover-STAMP.dump >/dev/null

# 3. Restore onto a NEW empty database (example names)
createdb -h "$PROD_HOST" -U "$PROD_USER" kasse_prod_restore
pg_restore --no-owner --no-acl \
  -d "host=${PROD_HOST} dbname=kasse_prod_restore user=${PROD_USER}" \
  /var/backups/regkasse/cutover/pre-cutover-STAMP.dump

# 4. Point the API at the restored database only after fiscal checks
#    (signature_chain_state, receipt sequences, outbox). Then start the API
#    on the previous application stamp if the new binary required the bad schema.

# 5. Do not run:
#    dotnet ef database update <PreviousMigration>
#    on Production unless an approved incident explicitly allows it.
```

After restore, run the post-restore fiscal checks in [`restore-boundary-notes.md`](restore-boundary-notes.md): receipt chain continuity, `signature_chain_state`, receipt sequence allocation, FinanzOnline outbox idempotency, audit continuity. Do not replay the FinanzOnline outbox blindly.

Sales that happened **after** the dump are lost unless WAL PITR is proven on this host. Logical dumps cannot replay WAL. See [`PITR_RESTORE.md`](PITR_RESTORE.md).

### 3.4 Additive migration (fix-forward)

Repo rule: additive schema only. Old binaries ignore new nullable columns and new tables.

```bash
# Confirm nothing is pending after the migrate job:
dotnet ef migrations list \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj
# Expect no "(Pending)" lines.

# If the new app is bad:
sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh

# Then ship a follow-up additive migration or app fix. Do not:
#   dotnet ef migrations remove
#   dotnet ef database update <PreviousMigrationId>
```

`StartupMigrationGuard` blocks Production startup when pending migrations exist. Apply schema with the approved migrate job **before** the new API process starts. During this cutover window the Production migrate pin is intentional; operators should treat `scripts/ci/backend-run-migrations.sh` and `scripts/ops/deploy-production.sh` as the two-script source of truth for that pin.

---

## 4. Cutover checklist

### 4.1 Pre-cutover

- [ ] Production config lock holds (TSE Device/Real, FON not simulation, CSRF, 2FA, rate limit, Redis, Backup `PgDump`).
- [ ] `pg_dump -Fc -Z6` pre-cutover dump exists, `PGDMP` magic ok, SHA-256 recorded, offsite copy done.
- [ ] System Backup succeeded (`PgDump`, not Fake). Archive copy present.
- [ ] Isolated restore drill recorded, or dump verify + `pg_restore --list` plus a scheduled drill on file.
- [ ] `dotnet ef migrations list` on the Production connection: `pendingCount=0` **or** the pending set is the approved migrate-job list. Run this from the same commit/checkout that produced the binary being deployed. A list produced from a HEAD checkout will show the post-pin migrations as Pending; those are not the approved migrate-job list for this window and must not be applied.
- [ ] Package rollback stamp: `sudo ./scripts/prepare-rollback-backup.sh`. Previous image tag recorded.
- [ ] Smoke against current Production (or Staging promote candidate): `REQUIRE_READY=1 ./scripts/smoke-test.sh`. Do not set `SMOKE_POS_PAYMENT=1` on a live RKSV tenant.
- [ ] Monitoring: `/api/health/live`, `/api/health/ready`, Sentry, Slack, FA `/admin/monitoring`.
- [ ] On-call named. Rollback confirmer named.

### 4.2 During cutover

- [ ] Maintenance window announced. POS sales paused if the dump/migrate window requires it.
- [ ] Approved migrate job (`backend-production-migrations`). No ad-hoc `Down`.
- [ ] `GET /health/migrations` → `pendingCount=0`. Pending count is measured against the running binary (the pin-target binary in this window, latest migration `20261207043306_AddManualSaleReentry`). At this point in the sequence the running binary is the process already serving traffic, not the image about to be deployed. The check therefore verifies the currently deployed process against its own pending set. Re-run the same check after Deploy API to verify the new process.
- [ ] Deploy API, then FA (`NEXT_PUBLIC_API_BASE_URL=https://api.regkasse.at`, `NEXT_PUBLIC_RKSV_ENVIRONMENT=PROD`), then POS/Sites as applicable.
- [ ] Smoke: live, ready, migrations, FA login, RKSV environment (not simulation).
- [ ] Demo tenant only for test sales (`seedDemo=true`). No test sale on a real mandant.

### 4.3 Post-cutover

- [ ] Watch 24 hours: uptime, ready, Sentry, Slack, backup success.
- [ ] Rollback decision within the window if a trigger in §4.4 fires.
- [ ] First real tenant: wizard `seedDemo=false`, Fiskaly BYOK LIVE, FON TEST then PROD per [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md).

### 4.4 Rollback triggers

Roll back the **application** (keep additive schema) when any of these stay true after one restart:

| Symptom | Why |
|---------|-----|
| `GET /api/health/live` not 200 | Process down |
| `GET /api/health/ready` not 200 | DB, Redis hard-fail, or fiscal config lock |
| Startup crash: pending migrations / `PendingMigrationsException` | New binary started before migrate job finished. The same exception also fires correctly when a HEAD binary is deployed during the pin window — that is the guard working as intended, not a fault. |
| TSE lock / FON simulation reported on `/api/rksv/environment` | Fiscal fail-closed |
| Super Admin cannot complete TOTP login | Auth regression |
| Smoke `api.health.ready` or FA login fails | Release not operable |
| Error rate / Sentry spike vs pre-cutover baseline | Bad build |
| Fiskaly LIVE signing fails for the demo tenant | Fiscal path broken |

Restore the **database** from the pre-cutover dump only when:

- migrate job corrupted or deleted fiscal rows, or
- `signature_chain_state` / receipt sequence integrity failed and fix-forward cannot repair it.

Do **not** restore the database because a UI bug, a missing translation, or an additive column exists.

---

## 5. Related commands (copy-paste)

```bash
# Pre-cutover dump + verify
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
DUMP="/var/backups/regkasse/cutover/pre-cutover-${STAMP}.dump"
pg_dump -Fc -Z6 --no-owner --no-acl -f "${DUMP}"
pg_restore --list "${DUMP}" >/dev/null && sha256sum "${DUMP}"

# Migration status (Production connection in the environment)
dotnet ef migrations list \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj

# App rollback
sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh

# Health
curl -fsS https://api.regkasse.at/api/health/live
curl -fsS https://api.regkasse.at/api/health/ready
```
