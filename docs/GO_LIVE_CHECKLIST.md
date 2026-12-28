# Go-Live Checklist — Regkasse Cloud (SaaS, ~10 customers)

**Purpose:** Detailed operational checklist to launch the multi-tenant Cloud product for the first **~10 paying mandants**.  
**Based on:** [`CLOUD_PRODUCTION_READINESS.md`](CLOUD_PRODUCTION_READINESS.md)  
**Also required:** [`DOCKER_PRODUCTION_READINESS.md`](DOCKER_PRODUCTION_READINESS.md) · [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) · [`DEPLOYMENT_COMPLIANCE.md`](DEPLOYMENT_COMPLIANCE.md) · [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) · [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md)

| Field | Value |
|-------|--------|
| **Target go-live date** | [YYYY-MM-DD] |
| **Programme owner** | [Name] |
| **ComplianceOfficer** | [Name] |
| **Last updated** | 2026-12-04 |

**Production hosts**

```text
POS UI:  https://pos.regkasse.at
FA UI:   https://admin.regkasse.at
API:     https://api.regkasse.at
```

> **No-go if any of these are true at cutover:** FON still Simulation in Production; TSE Soft/Demo/Fake or lock bypassed; ephemeral disk for DB / DEP / data-exports; no signed AVV for first paying customers; DEP history without durable stored files; no on-call and no successful System backup in the last 7 days.

**How to use:** The operator sequence below is the current cutover path. Tick a row only with date and evidence. Sections §1–§8 stay as the program checklist so existing sign-off links keep working. **Agents must not tick host-only items or forge §8 signatures.**

Server build steps: [`PRODUCTION_SERVER_SETUP.md`](PRODUCTION_SERVER_SETUP.md). Ordered cutover: [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md).

## Operator sequence

Do not write secrets into this file. Do not run a real sale on a real mandant during D-0. This sequence is operational. It is not a legal RKSV or FinanzOnline certificate.

### Production config

Copy [`backend/appsettings.Production.template.json`](../backend/appsettings.Production.template.json) to the gitignored `backend/appsettings.Production.json` and replace every `__FILL_*__` value. A Compose host can skip that file and copy [`.env.production.example`](../.env.production.example) to `.env.production`. `docker-compose.prod.yml` injects the same settings as environment variables. The API reads `JwtSettings:SecretKey` from `JWT_SECRET_KEY`. There is no `Jwt:Secret` key.

The template already sets `Tse:TseMode` to `Device` and `Fiskaly:Environment` to `LIVE`. Receipts for a real mandant use that tenant's own LIVE key, secret, and SCU, saved on FA `/settings`. The host `Fiskaly:ApiKey` is only the `/health/fiskaly` probe. An empty host key does not prove a tenant is ready.

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Fill the database connection (`ConnectionStrings:DefaultConnection`, or `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`). | Operations | The API starts against the production PostgreSQL instance. Compose uses `Host=postgres;Port=5432`. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Production Config Checklist · [`ENVIRONMENT_CONFIGURATION.md`](ENVIRONMENT_CONFIGURATION.md) |
| Generate `JWT_SECRET_KEY` on the host (`openssl rand -base64 32`, 32+ characters). | Operations | Logins issue tokens. The old key is retired. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) |
| Leave Fiskaly environment on `LIVE` (`https://rksv.fiskaly.com/api/v1`). Save each real tenant's API key, secret, and SCU on FA `/settings` (`cash_register.manage`). | Mandanten-Admin, after Operations confirms the host is Production | `GET /api/admin/fiskaly/credentials` shows `configured: true` and `environment: LIVE` for that tenant. | [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md) |
| Set `SENTRY_DSN_BACKEND` and the admin build-time `NEXT_PUBLIC_SENTRY_DSN`. | Operations | API and FA send errors to Sentry. An empty DSN leaves that SDK off. Health and metrics stay out of Sentry. | [`MONITORING.md`](MONITORING.md) |
| Put FinanzOnline tid, benid, PIN, and the manufacturer UID (`HerstellerId`) in the secret store. TEST user first. `UseSimulation=false` on the production host. | Operations stores them. ComplianceOfficer supplies `HerstellerId` and approves the TEST-then-PROD order. | `GET /health/finanzonline` shows simulation off. The BMF TEST run is still a separate gate. | [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) · [`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md) |

### BMF TEST

Run this on **Staging**, not Production. Production forces real TEST submission off. Startbeleg is once per register. Jahresbeleg is once per register per year. Use a dedicated TEST register.

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Request a Registrierkassen webservice user: tid, benid, and PIN. Ask Compliance for the manufacturer UID. Do not paste the PIN into a ticket. | Operations asks the FinanzOnline account admin. ComplianceOfficer supplies `HerstellerId`. | The three webservice values and the UID are in the Staging secret store. | [`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md) · [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) |
| On Staging set `FinanzOnline:Mode=Test`, `ClientKind=Real`, `EnableRealTestSubmission=true`, and the outbox on. Register the TEST cash register and SCU in FinanzOnline TEST. | Operations | The Staging API boots. `GET /health/finanzonline/mode` matches the TEST posture in the runbook. | [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) · [`STAGING_SETUP.md`](STAGING_SETUP.md) |
| Create one Startbeleg, then one Jahresbeleg, on that TEST register (FA `/rksv/sonderbelege` and `/rksv/jahresbeleg`). | Operations, with Backend support on call | Each outbox row reaches `ProtocolSuccess` with `Mode=TEST`. The receipt card shows `Verified`. | [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §5 |
| Sign the run record. Do not tick it for someone else. | Operations and ComplianceOfficer | [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §8 is filled with host, build, register number, and receipt numbers. | [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §8 |

### Marketplace

Only for a mandant on a gastronomy or gastronomy-tables profile. Marketplace orders are not fiscal receipts until a cashier pays the cart on POS.

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Request Wolt partner OAuth credentials, Foodora client credentials, and Lieferando (JET Connect) keys from those providers. Store them outside git. | Operations requests them. The Mandanten-Admin holds the tenant secrets. | Credentials exist for each provider that mandant will use. Unused providers stay off. | [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md) · [`ONLINE_ORDER_INTEGRATIONS.md`](ONLINE_ORDER_INTEGRATIONS.md) |
| Enable the provider and map `(provider, external location id)` to the tenant. | Super Admin (`digital.manage`) on FA `/admin/online-order-integrations` | The provider row is enabled. Wolt shows configured after the partner secret is saved. | [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md) §1 |
| Connect Wolt with OAuth. Save Foodora client id, secret, chain id, and webhook token. Save Lieferando authorization key, HMAC secret, Flyt API key, and brand id. | Mandanten-Admin (`digital.orders.manage`) | `GET`/`PUT` credential calls succeed. Secrets are not shown again in plaintext. | [`ONLINE_ORDER_INTEGRATIONS.md`](ONLINE_ORDER_INTEGRATIONS.md) |
| Send one test webhook per enabled provider to `POST /api/webhooks/online-order-integrations/{wolt\|foodora\|lieferando}`. | Operations with the provider's test tool | The order appears in FA `/orders/online`. A bad signature returns HTTP 400 `SIGNATURE_INVALID` and saves nothing. | [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md) §4–§5 |

### Server

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Provision the VM, install Docker, deploy `docker-compose.prod.yml`, publish DNS, and terminate TLS. | Operations | `api.regkasse.at`, `admin.regkasse.at`, and `pos.regkasse.at` answer on HTTPS. Postgres and Redis stay on loopback. | [`PRODUCTION_SERVER_SETUP.md`](PRODUCTION_SERVER_SETUP.md) |
| Apply migrations with the approved `backend-production-migrations` job. Do not copy Staging rows. Production PostgreSQL is a new instance, not a restore of local `kasse_db`, Staging, or any other non-production dump. | Operations | `pendingCount=0`. The first real tenant is created later with `seedDemo=false`. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Database · [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) |
| After migrations and **before** the D-0 demo tenant (`seedDemo=true`), run the leftover demo/test account queries in [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Database. | Operations | Both counts are **0**. Leftover `admin@admin.com`, `demo@demo.com`, `cashier1`, `manager1`, `chef1`, `admin1`, `dev`, `dev-*`, `test-onboarding-*`, `lt-*`, or `k6cashier*` block go-live. The later D-0 demo tenant is outside this check. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Database |

### Smoke test

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Run `node scripts/pre-flight-cutover.mjs` on the host after secrets are exported. Pass `--api-base`, `--admin-base`, and `--pos-base`. | Operations | Exit code 0. A laptop run without host env is expected to fail. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Pre-flight · [`../scripts/pre-flight-cutover.mjs`](../scripts/pre-flight-cutover.mjs) |
| Check liveness and readiness on the public API. | Operations | `GET /health/live`, `GET /api/health/live`, `GET /health/ready`, and `GET /api/health/ready` return HTTP 200. Readiness includes a Healthy database check. | [`MONITORING.md`](MONITORING.md) · [`ENVIRONMENT_CONFIGURATION.md`](ENVIRONMENT_CONFIGURATION.md) |
| Check Fiskaly and FinanzOnline probes. | Operations | `/health/fiskaly` is Healthy only when the host probe key authenticates. `/health/finanzonline` shows simulation off. Tenant readiness is still the credentials GET above. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Verify after the API is up |

### Monitoring

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Set the API and FA Sentry DSNs before the production image is promoted. | Operations | A thrown test error in a non-production check appears in the matching Sentry project. Health, `/api/health*`, and `/metrics` are not sent. | [`MONITORING.md`](MONITORING.md) |
| Confirm the uptime workflow can reach the public hosts and that `SLACK_WEBHOOK_URL` is set. | Operations | A failed probe posts the URL and HTTP status to Slack. Probes: `https://api.regkasse.at/api/health/live`, `/api/health/ready`, `https://admin.regkasse.at/login`, `https://pos.regkasse.at`. | [`.github/workflows/uptime-check.yml`](../.github/workflows/uptime-check.yml) · [`ALERTING.md`](ALERTING.md) |
| Open FA `/admin/monitoring` after Super Admin TOTP login. | Super Admin | The page shows the API, Sentry, and Slack path. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Cutover |

### Backup

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Confirm backup execution is `PgDump`, not `Fake`, and that staging and archive directories exist. | Operations | A system backup run succeeds. | [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) · [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) §4.1 |
| Run an isolated restore drill on the production host. Do not restore over the live database. | Operations. Two Super Admins approve where the product requires dual approval. | A new **Passed** row in [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md). The 2026-09-06 workstation drill is not production evidence. | [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md) · [`PITR_RESTORE.md`](PITR_RESTORE.md) |

### Rollback plan

App binaries can move back. Fiscal history cannot. Production smoke failure does not roll the app back by itself. Applied migrations stay. Do not delete or rewrite payments, receipts, TSE signatures, or FinanzOnline outbox rows.

| What to do | Who | Expected outcome | More info |
|------------|-----|------------------|-----------|
| Roll the API back to the previous image with `sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh`. | Operations, with the ComplianceOfficer informed | `/api/health/live` and `/api/health/ready` return 200 on the previous build. TSE and FinanzOnline stay on the production lock. | [`../DEPLOYMENT.md`](../DEPLOYMENT.md) · [`../scripts/rollback-production.sh`](../scripts/rollback-production.sh) |
| Redeploy the previous FA image. Roll marketing back in Vercel or with the previous nginx build. | Operations | FA and the marketing site match the previous release. `NEXT_PUBLIC_*` is already baked into that image. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Rollback |
| Leave the database schema in place. A schema revert is a separate change: restore a pre-migrate backup to an isolated database first. | Operations | Live fiscal rows are unchanged. | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Rollback · §6 below |

---

**Sign-off packet (send for review):** [`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md) — circulate to Technical Lead, Operations, ComplianceOfficer, Product Owner. Fiskaly LIVE: [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md). Deploy gate: [`FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md`](FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md).

### Engineering evidence (repo, 2026-08-17) — unsigned

Code can fail closed and document gates. It cannot replace DNS, vendor keys, a restore drill, or human sign-off. **Engineering recommendation: NO-GO** until §8 is signed and the conditions below are closed.

| Area | In repo | Host / human still required |
|------|---------|-----------------------------|
| EF model snapshot | Sync migration present; `has-pending-model-changes` clean when applied | Apply on Production **after** a DB backup |
| Production config lock | `ProductionRuntimeConfigurationGuard` (CSRF, FON not Simulation, backup `PgDump`, gateway not Mock, 2FA, rate limit, Redis) | Real env values + secrets on the host |
| CSRF | Default `Enabled=true`; Production post-configure | Confirm no Dev bypass in Production |
| `/metrics` | IP allowlist (not JWT) | Scrape from private CIDR; `AllowedCidrs` if Prometheus is public |
| POS `console.log` | Gated via `safeLog` / `__DEV__` | — |
| Alertmanager | Example: Slack + email `ops@regkasse.at` + optional PagerDuty; tracked file still **null**; `scripts/ops/test-alertmanager-routing.ps1` | Render + mount on host; AM was not running on the workstation (127.0.0.1:9093) |
| Backup restore drill | Local System dump + isolated `pg_restore` **Passed** 2026-09-06 14:16 UTC (drill `67edd366-…`) — [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md) | Repeat on the **Production** host; dual Super Admin approval still required there |
| Production System Backup | Template + operator checklist ready — [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) §4.1 (`PgDump`, archive, encryption+key, `ops@regkasse.at`, isolated weekly drill) | **Not executed** 2026-09-06 — no Production host. First Succeeded dump + archive + alerts still required |
| TSE / FON Production | [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md); startup lock if misconfigured | LIVE SCU + FON Real credentials; cutover checklists |
| §8 sign-off | Packet ready — [`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md) | Named humans sign after host evidence |

**Conditions for a later GO (must all be true):** FON Production (not Simulation); TSE Device/Real; backup `PgDump`; CSRF + 2FA + Redis on; Alertmanager **non-null** receivers on the host with a successful routing test; restore-drill evidence row **Passed**; AVV signed for first pilots; on-call named.

**Highest priority after this doc (work next):**

1. **TSE Production Configuration** (P0)  
2. **FinanzOnline Production Configuration** (P0)  
3. **Production System Backup + WAL/PITR** (P0 remaining) — PgDump on the Production host, first Succeeded dump + archive, email/webhook alerts, then WAL `archive_command` + isolated drill + PITR dry-run. Workstation isolated restore drill is **Passed**. **Do not mark GO_LIVE PASSED** until Production host rows exist and §8 is signed. Tenant Validation Restore is **postponed to P2**.  
4. **Monitoring Setup** (P1)  
5. **Customer Onboarding Process** (P2)

---

## 1. Pre-Go-Live (4 weeks before)

Maps to readiness Weeks **1–4** (DNS/TLS, TSE/FON, backup, monitoring).

### 1.1 Infrastructure setup

- [ ] **Production DNS configuration**
  - [ ] `api.regkasse.at` → Production API
  - [ ] `admin.regkasse.at` → Production Admin UI (FA)
  - [ ] `pos.regkasse.at` → Production POS (Single POS UI; tenant from JWT)
  - [ ] Optional: Sites / custom domains if sold (`frontend-sites`, verified `TenantDomain`)
  - [ ] SSL/TLS certificates installed; HTTPS redirect verified
  - [ ] Wildcard `*.regkasse.at` only if still needed for legacy/custom hosts (not required for Single POS UI)
  - [ ] Reserved labels respected: `pos`, `api`, `admin`, `www`

- [ ] **Production environment**
  - [ ] EU/EEA hosting region chosen; disk encryption at rest
  - [ ] PostgreSQL production database provisioned (HA optional; backups mandatory)
  - [ ] Redis provisioned and healthy
  - [ ] Production compose / host stack with resource limits (API, DB, Redis, UIs)
  - [ ] Production config via env / secret store (never commit secrets)
  - [ ] Connection strings tested from API containers
  - [ ] JWT secret rotated (≥32 chars); old keys retired
  - [ ] Durable volumes mounted:
    - [ ] Postgres data
    - [ ] `App_Data/dep-exports` (or `DepExportStorage:StorageRootRelativeDirectory`)
    - [ ] DEP archive root (if `DepExportArchive` enabled)
    - [ ] `App_Data/data-exports` (GDPR ZIP)
    - [ ] Backup staging / archive roots
  - [ ] `DataExport:PublicApiBaseUrl` = `https://api.regkasse.at` (no trailing slash)
  - [ ] `DepExportStorage` production paths + `CleanupEnabled` / `CleanupIntervalHours` verified
  - [ ] EF migrations applied (incl. DEP download-token migration); DB backup taken **before** migrate
  - [ ] `ASPNETCORE_ENVIRONMENT=Production` confirmed on API

- [ ] **Backup strategy**
  - [ ] Automated System backup schedule (cron) enabled **on Production** (`Backup:ScheduledBackupEnabled` + `ScheduledBackupCron`)
  - [ ] Tenant backup available to Mandanten-Admin (`backup.manage`) — Tenant **validation restore** (Manager self-service) is **P2 / postponed**
  - [ ] Retention: Tenant **~30d**, System **~90d** (or documented policy)
  - [x] Restore **validation** on isolated DB tested (dual Super Admin approval understood) — evidence: [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md) (**PASSED** 2026-09-06 workstation, latest drill `67edd366-9bce-498b-91c9-5e7174b977ac` on System dump `329398a6-4264-48d9-9e02-98387f522bca`; L4 passed; fiscal SQL `RESULT: OK` on clone. Production host drill still required.)
  - [ ] **No** automatic restore to production
  - [ ] Mandanten-Admin can list/download **own** tenant packages; cannot see System dumps
  - [ ] Backup failure alerts configured (activity + email `Backup:FailureAlertEmailRecipients` / webhook `OperationalDr:Alerts`) — **Production host evidence required**
  - [ ] Disk usage alert ~**80%** on backup staging + export volumes
  - [ ] First Production System backup Succeeded + archive copy verified — cutover: [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) §4.1
  - [ ] PostgreSQL WAL archiving on the **Production** DB host (`wal_level=replica`, `archive_mode=on`, `archive_timeout=300`, `archive_command` writing to a durable volume). **Not executed** 2026-09-06 — no Production host from engineering.
  - [ ] `Backup:WalArchiveDirectory` matches `archive_command`; `WalArchiveRetentionDays=7`; `GET /api/admin/backup/pitr/wal` shows `fileCount > 0`
  - [ ] `Backup:IncrementalBackupEnabled=true` only **after** WAL files appear (daily Tenant incrementals at `IncrementalBackupCron`)
  - [ ] Production isolated restore drill **Passed** (L4 + fiscal SQL on clone) — append a row to [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md). Workstation 14:16 is **not** Production evidence.
  - [ ] PITR planning dry-run on Production (`POST /api/admin/backup/pitr/dry-run` or FA `/backup/pitr`) — isolated clone only. Host WAL replay (`recovery_target_time`) is a DBA procedure, not an API production restore.

**Refs:** [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) · [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md) · [`PITR_RESTORE.md`](PITR_RESTORE.md) · [`DOCKER_PRODUCTION.md`](DOCKER_PRODUCTION.md)

### 1.2 TSE & FinanzOnline setup

- [ ] **TSE Production configuration**  
  **Refs:** [`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md) · [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md)
  - [ ] `Tse:TseMode=Device` (or approved Real/Device posture — **not** `Off` / `Demo`)
  - [ ] `Tse:Mode=Real` (**not** `Fake`)
  - [ ] `Tse:Provider=fiskaly` (or approved vendor; soft/stub forbidden in Production)
  - [ ] Align `RKSV:Mode` / `RKSV:TseMode` with Production lock validators
  - [ ] Fiskaly (or vendor) API credentials in secret store
  - [ ] TSE device(s) / SCU provisioned per canary + pilot registers
  - [ ] TSE health check passing; `/health/tse/mode` fail-closed as expected
  - [ ] NTP / time sync OK (`isSynchronized`; online fiscal blocked if offset bad)
  - [ ] Soft/Fake/Demo **forbidden** in Production (no unsafe escape hatch in live)

- [ ] **FinanzOnline Production configuration**  
  **Refs:** [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md)
  - [ ] Complete **TEST** BMF drills before Production cutover
  - [ ] `FinanzOnline:Session:UseSimulation=false` (and Registrierkassen / TransmissionQuery layers as required)
  - [ ] `FinanzOnline:RksvSubmission:ClientKind=Real` (**not** `Fake` in Production)
  - [ ] FON credentials configured (TID, BENID, PIN / benutzerschlüssel) per mandant policy
  - [ ] FON session test successful (ComplianceOfficer sign-off)
  - [ ] Kasse + SCU registered in FON for canary / first pilots
  - [ ] Startbeleg path proven on TEST, then Production canary (**Startbeleg is not auto-created**)
  - [ ] Ausfall / outbox retry policy understood for Production
  - [ ] Production FON mode only after **ComplianceOfficer** sign-off

**Week −4…−2 exit:** DNS/TLS green; durable volumes; TSE locked; FON Production gated; health live/ready OK.

---

## 2. Week before go-live

Maps to readiness **Week 5** (+ final verification of Weeks 1–4).

### 2.1 Data migration & seeding

- [ ] **Production database migrations**
  - [ ] All migrations applied
  - [ ] `dotnet ef migrations list` (or equivalent) shows no pending
  - [ ] Migration rollback / restore-from-backup plan documented
  - [ ] DEP download-token columns present on `dep_export_history`

- [ ] **Tenant onboarding readiness (target ~10)**
  - [ ] Onboarding kit dry-run on **internal canary** mandant complete
  - [ ] Process ready to create 10 tenant rows (do **not** enable all 10 on day 0 — prefer 1–3 pilots first)
  - [ ] Each pilot: Mandanten-Admin user created
  - [ ] Each pilot: ≥1 cash register + TSE commissioning path
  - [ ] Products: demo catalog **or** real import agreed with customer
  - [ ] License key / sale row ready (`REGK-{yyyyMMdd}-{slug}-…`)
  - [ ] AGB + AVV signed before fiscal Production use

### 2.2 Monitoring & alerts

- [ ] **Monitoring setup**  
  **Refs:** [`MONITORING.md`](MONITORING.md) · [`ALERTING.md`](ALERTING.md)
  - [ ] Prometheus scrapes API `/metrics`
  - [ ] Health: `/api/health/live`, `/api/health/ready` (and FA/POS health as deployed)
  - [ ] Uptime / blackbox monitoring on public hosts
  - [ ] Error rate + latency dashboards
  - [ ] FA `/admin/monitoring` accessible to Super Admin
  - [ ] Sentry (FA) project + basic alert recipes

- [ ] **Alerting setup**  
  **Repo:** [`ALERTING.md`](ALERTING.md) + `monitoring/alertmanager/alertmanager.yml.example` (Slack, `ops@regkasse.at`, optional PagerDuty). Tracked `alertmanager.yml` is still **null** until the host renders it.
  - [ ] Critical errors → Slack / email / on-call webhook
  - [ ] TSE health / fleet alerts
  - [ ] FinanzOnline submission failure alerts
  - [ ] Backup failure / missing Succeeded run alerts
  - [ ] License expiry reminders (30 / 14 / 7 days) verified
  - [ ] Controlled alert fire test on Staging (API down / fiscal degrade)
  - [ ] On-call rota named for first 10 customers (even founder-led)

### 2.3 Security & compliance

- [ ] **Security hardening**
  - [ ] `ASPNETCORE_ENVIRONMENT=Production`
  - [ ] CSRF enabled (`Security:Csrf:Enabled=true`; no Dev bypass in Production)
  - [ ] SuperAdmin 2FA enabled (`TwoFactorAuth:Enabled=true`; no Dev bypass)
  - [ ] Rate limiting configured
  - [ ] Security headers enabled
  - [ ] CORS restricted to production domains
  - [ ] Production clients do **not** use `X-Tenant-Id` / `?tenant=`
  - [ ] Cross-tenant IDOR smoke → HTTP **404** (not 403)
  - [ ] Tenant hard-delete disabled in Production (soft-delete / archive only)
  - [ ] Swagger disabled or network-restricted in Production

- [ ] **Compliance**
  - [ ] GDPR AVV/DPA prepared from [`DPA_TEMPLATE.md`](DPA_TEMPLATE.md); Annex C sub-processors filled
  - [ ] Privacy policy (Datenschutzerklärung) published
  - [ ] AGB published; fiscal responsibility of mandant clear
  - [ ] Customer SLA PDF from [`SLA_CUSTOMER.md`](SLA_CUSTOMER.md) (99.5%, exclusions)
  - [ ] TOMs + breach runbook (≤72h supervisory where required)
  - [ ] RKSV compliance / cutover docs signed for Production image
  - [ ] Data retention matrix communicated (RKSV ≥7 years vs GDPR Delete)
  - [ ] GDPR data-management smoke: View / Export ZIP / Delete approval (canary); RKSV rows retained
  - [ ] DEP export smoke: generate → history `Completed` → download by id → token issue/expire
  - [ ] Prüftool spot-check on one stored DEP file (canary)
  - [ ] `DepExportCleanupHostedService` / archive purge enabled per policy (hot cleanup ≠ 7-year archive wipe)

### 2.4 Documentation

- [ ] **Customer documentation**
  - [ ] User manual / quickstart (German) for POS cashiers + Mandanten-Admin
  - [ ] FAQ (incl. cancel → Grace → Locked → Export / Delete; RKSV kept)
  - [ ] Support email / phone defined (matches SLA)
  - [ ] Onboarding / welcome email template ready
  - [ ] Cashier one-pager: offline limit **50**, voucher never offline, when to escalate

- [ ] **Internal documentation**
  - [ ] Runbooks: API down, TSE unhealthy, FON fail, backup fail, DEP download fail
  - [ ] Escalation procedures (Support → Engineering → ComplianceOfficer)
  - [ ] On-call contacts list
  - [ ] Staging → Canary → Production promote path; `deployment.approve` separation of duties
  - [ ] Link pack: this checklist + readiness + Docker gate + RKSV cutover + DEP + SLA + DPA

**Week −1 exit:** Legal pack ready; monitoring live; security Production; canary onboarding dry-run done; smoke suite green.

---

## 3. Go-Live day

### 3.1 Pre-launch verification

- [ ] **Deployment verification**
  - [ ] Backend API responding (`GET /api/health` and `/api/health/live` / `ready`)
  - [ ] Admin UI accessible (`https://admin.regkasse.at/login`)
  - [ ] POS UI accessible (`https://pos.regkasse.at`)
  - [ ] Swagger disabled or restricted
  - [ ] Current image tag has ComplianceOfficer `deployment.approve` sign-off
  - [ ] Docker production readiness Part A evidence complete

- [ ] **Smoke tests**
  - [ ] API smoke (auth, health, tenant isolation 404)
  - [ ] Admin UI smoke (login, permission-gated pages)
  - [ ] POS login + cart smoke
  - [ ] POS payment + **TSE signature** successful (canary / first pilot)
  - [ ] Receipt generation successful
  - [ ] Tagesabschluss path verified (or scheduled same day with ComplianceOfficer)
  - [ ] DEP export + download successful
  - [ ] Tenant backup list/download (Mandanten-Admin scope) OK
  - [ ] FON submission path healthy (or explicitly deferred only if Go criteria allow — default: required)

### 3.2 Customer onboarding

Prefer **1–3 pilots on day 0**, then stagger remaining mandants over Week 1–2.

#### Per-mandant kit (repeat for each)

| Step | Action | Done |
|------|--------|------|
| O-1 | Sign AGB + AVV (+ SLA annex) | [ ] |
| O-2 | Create tenant + first Mandanten-Admin | [ ] |
| O-3 | Create/apply license sale key | [ ] |
| O-4 | Company Stammdaten + ATU tax number | [ ] |
| O-5 | Cash register + TSE commissioning + **Startbeleg** | [ ] |
| O-6 | FON credentials (Production) | [ ] |
| O-7 | Train: Tagesabschluss, Storno, DEP download, backup download | [ ] |
| O-8 | Optional: website / online orders (non-fiscal) | [ ] |
| O-9 | Hand over: support contact, SLA PDF, `/tenant/[id]/data-management` | [ ] |

- [ ] **First customer (pilot #1)**
  - [ ] Tenant provisioned
  - [ ] Admin credentials delivered securely
  - [ ] Welcome email sent
  - [ ] Support contact provided
  - [ ] Startbeleg + first real payment signed

- [ ] **Remaining customers (toward #2–10)**
  - [ ] Schedule staggered enablement (not all at once)
  - [ ] Credentials + welcome emails prepared
  - [ ] Capacity check before each batch (API replicas, disk, Fiskaly seats)

**Refs:** [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) · readiness §4.6

### 3.3 Go-live announcement

- [ ] Internal team notified
- [ ] Support team briefed (known issues, escalation)
- [ ] Monitoring dashboard open for launch window
- [ ] Rollback plan reviewed (Section 6)
- [ ] Status / incident template ready

---

## 4. Post-Go-Live (Week 1)

### 4.1 Monitoring & validation

- [ ] **Day 1**
  - [ ] Error rates checked (API / FA / POS)
  - [ ] TSE health checked
  - [ ] FinanzOnline submissions / outbox checked
  - [ ] Backup completion verified (Succeeded run)
  - [ ] DEP storage disk headroom checked
  - [ ] Pilot customer can take payments end-to-end

- [ ] **Day 2–7**
  - [ ] Performance metrics reviewed (latency, error ratio)
  - [ ] Customer feedback collected
  - [ ] Support tickets triaged within SLA (critical ≤1h business hours)
  - [ ] SLA compliance spot-check
  - [ ] After ~2 weeks stable: invite next mandants toward ~10

### 4.2 Quick wins

- [ ] Address critical bugs (P0 / P1) within SLA
- [ ] Update docs / FAQ from real ticket themes
- [ ] Schedule first maintenance window (Week 2+) with ≥48h notice if customer-facing
- [ ] Sev-1 postmortem within 5 business days if applicable

---

## 5. Go / No-Go decision criteria

### 5.1 Decision table

| Criteria | Status |
|----------|--------|
| All critical pre-launch checklist items complete? | ⬜ Yes / No |
| Smoke tests passing (incl. TSE + DEP download)? | ⬜ Yes / No |
| Backups verified (Succeeded + validation restore)? | ⬜ Yes / No |
| Monitoring alerts configured and tested? | ⬜ Yes / No |
| On-call engineer / rota available? | ⬜ Yes / No |
| Rollback plan reviewed (and preferably tested)? | ⬜ Yes / No |
| Customer onboarding kit ready? | ⬜ Yes / No |
| AVV signed for first paying pilots? | ⬜ Yes / No |
| TSE Real/Device + FON Production (not Simulation)? | ⬜ Yes / No |
| Durable volumes for DB + DEP + data-exports? | ⬜ Yes / No |
| Tenant isolation 404 verified? | ⬜ Yes / No |
| ComplianceOfficer production image sign-off? | ⬜ Yes / No |

**Decision:** ⬜ **GO** / ⬜ **NO-GO** / ⬜ **GO with conditions**

**Automated checker (engineering, not a signed decision):** Super Admin FA **Deployment & System → Go-Live (GO/NO-GO)** (`/admin/deployments/go-live`) calls `GET /api/admin/deployments/go-live-status`. It fail-closes on Fiskaly LIVE, Production config lock, FON Real, System backup + restore drill, monitoring + Alertmanager attestation, and §8/AVV/on-call flags plus a valid production compliance sign-off. Setting `GoLive:*` true without named-human evidence does not authorize fiscal Production traffic.

Engineering note (2026-08-17, **not** a signed decision): recommend **NO-GO**. Host TSE/FON, Alertmanager receivers, restore-drill evidence, and §8 signatures are still open.

### 5.2 Automatic No-Go triggers

| # | Trigger | If true → **No-Go** |
|---|---------|---------------------|
| N1 | FinanzOnline still Simulation / Fake client in Production | |
| N2 | TSE Soft / Demo / Fake or production lock bypassed | |
| N3 | Ephemeral FS for DB or DEP / data-exports | |
| N4 | No signed AVV for first paying customers | |
| N5 | DEP download still metadata-only (no stored file) | |
| N6 | No on-call **or** no System backup Succeeded in last 7 days | |

### 5.3 Decision record

| Field | Value |
|-------|--------|
| **Meeting date** | [YYYY-MM-DD] |
| **Decision** | ⬜ GO · ⬜ NO-GO · ⬜ GO with conditions |
| **Conditions / follow-ups** | Unsigned. Required before GO: FON Real; TSE Device; PgDump backups; CSRF+2FA+Redis; Alertmanager non-null + routing test; restore drill Passed; AVV for pilots; on-call named. |
| **First customer enable date** | [YYYY-MM-DD] |
| **Signed — Programme owner** | |
| **Signed — ComplianceOfficer** | |
| **Signed — Founder / Product Owner** | |

---

## 6. Rollback plan (emergency)

Use only if go-live fails in a way that cannot be fixed forward safely.

### 6.1 Application rollback

1. Redeploy previous known-good image tag (ComplianceOfficer aware).
2. Switch load balancer / reverse proxy to previous version.
3. Smoke: `/api/health/live`, `/api/health/ready`, FA login, POS login (read-only fiscal if unsure).
4. Confirm TSE/FON posture still Production-locked on the rolled-back build.

### 6.2 Database rollback

1. Prefer **forward fix** for additive EF migrations.
2. If schema must revert: restore from pre-migrate backup to **isolated** verification first.
3. Production DB restore is **last resort** — document data-loss risk; never casual `pg_restore` over live fiscal data.
4. Tenant ZIP packages are **not** full `pg_restore` substitutes (see backup docs).

### 6.3 Communication

1. Notify affected customers (impact, start UTC, workaround, next update).
2. Give estimated resolution time aligned with SLA.
3. Post-mortem after resolution (Sev-1 within 5 business days).

---

## 7. Timeline summary

| Phase | Timeline | Key activities |
|-------|----------|----------------|
| **Pre-Go-Live** | Week −4 to −2 | Infrastructure, DNS/TLS, TSE/FON lock, durable volumes |
| **Pre-Go-Live** | Week −2 to −1 | Backup proof, monitoring/alerts, DEP/GDPR smoke |
| **Week before** | Week −1 | Legal pack, security hardening, docs, canary onboarding dry-run |
| **Go-Live day** | Week 0 | Deploy verify, smoke, 1–3 pilots, monitoring window |
| **Post-Go-Live** | Week 1–2 | Daily health, tickets, stagger customers toward ~10 |

**Capacity sketch (~10 mandants):** plan ~2–5 POS terminals each; API ≥2 replicas preferred; alert storage at 80%. See readiness §4.7.

---

## 8. Owner & sign-off

> **Do not forge signatures.** Print names and dates only when the named human has reviewed host evidence ([`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md)). Circulate that packet; this table stays empty until they sign.

| Role | Owner (print name) | Sign-off date |
|------|--------------------|---------------|
| **Technical Lead / Engineering** | ________________________ | |
| **Operations** | ________________________ | |
| **ComplianceOfficer** | ________________________ | |
| **Product Owner / Founder** | ________________________ | |
| **Support lead** | ________________________ | |
| **Finance (billing)** | ________________________ | |

---

## Progress summary

| Phase | Focus | Exit met? | Notes |
|-------|--------|-----------|-------|
| §1 Pre-Go-Live | Infra, TSE/FON, backup | ⬜ | Restore drill **not executed** — see evidence log |
| §2 Week before | Migrations, monitoring, security, docs | ⬜ | Alertmanager example ready; host receivers not live |
| §3 Go-Live day | Deploy, smoke, pilots | ⬜ | |
| §4 Post Week 1 | Monitoring, fixes | ⬜ | |
| §5 Go/No-Go | Decision record | ⬜ | Engineering recommendation **NO-GO**; circulate [`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md); §8 unsigned |

---

## Related documents

| Doc | Role |
|-----|------|
| [`CLOUD_PRODUCTION_READINESS.md`](CLOUD_PRODUCTION_READINESS.md) | Master readiness (GDPR, DEP, SLA, pricing, deploy gate) |
| [`SLA_CUSTOMER.md`](SLA_CUSTOMER.md) | Customer-facing SLA |
| [`DPA_TEMPLATE.md`](DPA_TEMPLATE.md) | AVV / Art. 28 |
| [`DOCKER_PRODUCTION_READINESS.md`](DOCKER_PRODUCTION_READINESS.md) | Container gate |
| [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) | Fiscal cutover |
| [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) | FON Production cutover |
| [`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md) | TSE Production lock |
| [`DEPLOYMENT_COMPLIANCE.md`](DEPLOYMENT_COMPLIANCE.md) | Deploy audit + sign-off |
| [`DEP_EXPORT_DEVELOPMENT.md`](DEP_EXPORT_DEVELOPMENT.md) | DEP generate + download |
| [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) | Mandant onboarding flow |
| [`MONITORING.md`](MONITORING.md) · [`ALERTING.md`](ALERTING.md) | Observability |
| [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) | Backup / DR |
| [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md) | Restore drill log (empty until executed) |
| [`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md) | Circulate for §8 signatures |
| FA `/admin/deployments/go-live` | Automated GO/NO-GO (`GET /api/admin/deployments/go-live-status`) |
| [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md) | LIVE SCU / FON / host config |
| [`FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md`](FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md) | Deploy gates — do not skip |
| [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) | Ordered D-7 to D+1 cutover |
| [`PRODUCTION_SERVER_SETUP.md`](PRODUCTION_SERVER_SETUP.md) | Single-host VM, Compose, DNS, TLS |

---

## Next step

Work through items in this order unless ComplianceOfficer overrides:

1. Circulate [`GO_LIVE_SIGN_OFF_PACKET.md`](GO_LIVE_SIGN_OFF_PACKET.md) for §8 signatures  
2. **TSE / Fiskaly LIVE** — [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md) / §1.2  
3. **FinanzOnline Production** — §1.2  
4. Restore drill with a real System dump — [`BACKUP_RESTORE_DRILL_EVIDENCE.md`](BACKUP_RESTORE_DRILL_EVIDENCE.md)  
5. Render Alertmanager on the host — [`ALERTING.md`](ALERTING.md)  
6. Deploy only after gates — [`FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md`](FINAL_PRODUCTION_DEPLOYMENT_CHECKLIST.md)

---

## Revision history

| Date | Change |
|------|--------|
| 2026-08-17 | Sign-off packet for circulation; Fiskaly LIVE procedure; final deploy gate; backup probe (no dump); Alertmanager still null locally; **no** forged §8 signatures; recommendation remains NO-GO |
| 2026-08-07 | Initial 6-week tabular plan from Cloud Production Readiness |
| 2026-08-07 | Expanded detailed checkbox Go-Live Checklist (pre-launch → Week 1, Go/No-Go, rollback, owners) aligned with readiness + actual TSE/FON config keys |
