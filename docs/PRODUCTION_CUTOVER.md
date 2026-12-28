# Production cutover

Ordered checklist for the first real production deployment. Piece-by-piece guides stay in the linked docs. This file is the sequence. It is not a legal RKSV or FinanzOnline compliance certificate.

**Last updated:** 2026-12-06

Responsive testing is complete for phone, tablet, and web (FavoritesBar touch target, layout E2E). The iOS PaymentModal keyboard check is a manual step documented in [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md). Operator go-live steps stay in [`GO_LIVE_CHECKLIST.md`](GO_LIVE_CHECKLIST.md); keep both that file and this sequence in sync with the linked docs below.

| Related | Link |
|---------|------|
| Cashier capacity | [`LOAD_TEST_FINDINGS.md`](LOAD_TEST_FINDINGS.md) |
| POS responsive / touch / layout E2E | [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md) · [`TENANT_UI_CONFIG.md`](TENANT_UI_CONFIG.md) |
| Host deploy | [`PRODUCTION_DEPLOYMENT_RUNBOOK.md`](PRODUCTION_DEPLOYMENT_RUNBOOK.md) · [`../DEPLOYMENT.md`](../DEPLOYMENT.md) |
| Environments | [`ENVIRONMENT_CONFIGURATION.md`](ENVIRONMENT_CONFIGURATION.md) |
| Pipeline | [`CI_CD.md`](CI_CD.md) · [`GITHUB_ACTIONS.md`](GITHUB_ACTIONS.md) |
| RKSV / TSE | [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) · [`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md) · [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md) |
| FinanzOnline | [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) |
| Monitoring | [`MONITORING.md`](MONITORING.md) · [`ALERTING.md`](ALERTING.md) |
| Backup | [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) |
| Marketplaces (Wolt, Foodora, Lieferando) | [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md) · [`ONLINE_ORDER_INTEGRATIONS.md`](ONLINE_ORDER_INTEGRATIONS.md) |
| Marketing | [`../frontend-marketing/README.md`](../frontend-marketing/README.md) |
| Pre-flight script | [`../scripts/pre-flight-cutover.mjs`](../scripts/pre-flight-cutover.mjs) |
| Operator checklist | [`GO_LIVE_CHECKLIST.md`](GO_LIVE_CHECKLIST.md) (operator sequence; §8 stays the signature record) |
| Single-host server | [`PRODUCTION_SERVER_SETUP.md`](PRODUCTION_SERVER_SETUP.md) |
| AI / chat start | [`AI_CONTEXT.md`](AI_CONTEXT.md) |

Hosts: `https://regkasse.at`, `https://www.regkasse.at`, `https://api.regkasse.at`, `https://admin.regkasse.at`, `https://pos.regkasse.at`.

Do not write secrets into this file. Do not run a real sale on a real mandant during D-0.

## Capacity

Lab notes: [`LOAD_TEST_FINDINGS.md`](LOAD_TEST_FINDINGS.md). Fake TSE, one API process, one register per cashier. The pool maximum of 200 is the size for the production target below.

- Validated under 3 s: 50 cashiers (sale p95 1153 ms) and 100 cashiers on pool 200 (sale p95 2269 ms, pay p95 375 ms, HTTP errors 0%, 2026-11-24).
- 200 cashiers on the same pool: sale p95 4131 ms, pay p95 271 ms, HTTP errors 0%. Over the 3 s lab budget. Not a validated pass.
- Stress-tested: 500 cashiers (p95 ~9.4 s, acceptable for stress). That wait is the 200-connection pool queue. It is not a production target.

## Pre-flight (D-7)

- [ ] `Sentry__Dsn` is set for the API. Health and metrics routes stay out of Sentry ([`MONITORING.md`](MONITORING.md)).
- [ ] `SLACK_WEBHOOK_URL` is set and a test alert arrives ([`ALERTING.md`](ALERTING.md)).
- [ ] A deployment license key is issued. Offline verify uses `License__OfflineVerificationPublicKeyPem` or `LicenseSettings__PublicKeyPath`.
- [ ] Production API container keeps a stable license machine fingerprint across restarts. If startup logs `License machine fingerprint is degraded. Sentinels used: NO_MACHINE_ID. ... Production containers should mount /etc/machine-id or set a stable hostname.`, mount the host `/etc/machine-id` into the API container, or set a stable container hostname. There is no `License:*` setting for this.
- [ ] The trial / demo path is confirmed. The first real mandant will be created with `seedDemo=false` (wizard default).
- [ ] Backup target exists (`PgDump`, staging and archive dirs). Execution mode is not `Fake` ([`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md)).
- [ ] Each real mandant will use its own Fiskaly organization. API key, secret, and SCU id go into `tenant_fiskaly_credentials` from FA `/settings` (`cash_register.manage`). Production does not fall back to a host `Fiskaly:ApiKey`. See [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md).
- [ ] Marketplace intake is only for mandants on a gastronomy or gastronomy-tables profile. If one will use it: Super Admin (`digital.manage`) enables the provider and maps `(provider, external location id)` to the tenant. Wolt is connected through OAuth. The Mandanten-Admin (`digital.orders.manage`) saves Foodora and Lieferando credentials, stored in `online_order_integration_tenant_credentials`. Screen: FA `/admin/online-order-integrations`. Steps: [`MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md). Marketplace orders land in `online_orders`. They are not a fiscal receipt until a cashier pays the cart on POS.
- [ ] Audit retention is at least 7 years (`AuditRetention:RetentionYears`, default 7, read with `GET /api/admin/audit/retention`). Audit log export is `GET /api/admin/audit-logs/export?format=csv|xlsx` (`audit.view`). It stops with `EXPORT_TOO_LARGE` above 100,000 rows, so operators narrow the filters.
- [ ] The GDPR purge is understood before go-live. It runs only for an Archived tenant (license more than 30 days overdue): request, confirm, 7-day wait, then the daily `AutoPurgeService` sweep. It is irreversible. It anonymizes non-fiscal personal data (customers, online orders, support, activity) and redacts personal data in audit log rows. It keeps payment and invoice amounts, receipt numbers, and TSE signatures. It does not touch the Fiskaly or marketplace credential rows. Never rehearse it on a real mandant.
- [ ] RKSV/TSE key material for a real tenant is in that tenant row or the secret store, not in git ([`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md)).
- [ ] FinanzOnline credentials are in the secret store ([`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md)).
- [ ] NTP is configured. Online fiscal payments stay blocked when sync fails or the offset is over `MaxAllowedOffsetSeconds`.
- [ ] Marketing URLs are decided: site `https://regkasse.at`, API `https://api.regkasse.at` (`NEXT_PUBLIC_SITE_URL`, `NEXT_PUBLIC_API_BASE_URL` at build time).
- [ ] Legal pages render: `/impressum`, `/datenschutz`, `/agb` (German copy on the marketing site).
- [ ] POS responsive coverage is understood before go-live: phone/tablet/web layout E2E and FavoritesBar touch floor are covered; optional iOS PaymentModal keyboard check follows [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md). Operator sequence: [`GO_LIVE_CHECKLIST.md`](GO_LIVE_CHECKLIST.md).

Manual dry run of the checker (expect FAIL until the host env is exported):

```bash
node scripts/pre-flight-cutover.mjs --help
node scripts/pre-flight-cutover.mjs
```

On the target host, after secrets are in the shell:

```bash
node scripts/pre-flight-cutover.mjs \
  --api-base https://api.regkasse.at \
  --admin-base https://admin.regkasse.at \
  --pos-base https://pos.regkasse.at
```

There is no CI job for this script. `npm run validate:scripts` only checks that the filename stays documented.

## Production Config Checklist

Copy [`backend/appsettings.Production.template.json`](../backend/appsettings.Production.template.json) to the gitignored `backend/appsettings.Production.json` and replace every `__FILL_*__` value. A Compose host can skip that file and copy [`.env.production.example`](../.env.production.example) to `.env.production` instead. `docker-compose.prod.yml` injects the same settings as environment variables. Never commit the filled file.

The API reads `JwtSettings:SecretKey`. Compose maps that from `JWT_SECRET_KEY`. There is no `Jwt:Secret` key.

| Required value | Env var | Where to get it |
|----------------|---------|-----------------|
| `ConnectionStrings:DefaultConnection` | Built from `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` | PostgreSQL admin for the production instance. Compose uses `Host=postgres;Port=5432;Database=…;Username=…;Password=…;Pooling=true`. |
| `JwtSettings:SecretKey` (32+ random characters) | `JWT_SECRET_KEY` | Generate on the host (`openssl rand -base64 32`). Not issued by a vendor. |
| `Fiskaly:ApiKey` | `FISKALY_API_KEY` | Fiskaly dashboard, LIVE organization, SIGN AT (`https://rksv.fiskaly.com/api/v1`). Production receipts use each tenant's own keys saved in FA `/settings`. The host value is the `/health/fiskaly` probe. |
| `Fiskaly:ApiSecret` | `FISKALY_API_SECRET` | Same Fiskaly LIVE organization, API secret. |
| `Fiskaly:ScuId` | `FISKALY_SCU_ID` | Fiskaly dashboard, signature creation unit UUID for that LIVE organization. |
| `Sentry:Dsn` | `SENTRY_DSN_BACKEND` | Sentry project for the API (Client Keys / DSN). Empty leaves the API SDK off. |
| Admin Sentry DSN | `NEXT_PUBLIC_SENTRY_DSN` | Sentry project for the admin app. Baked in at image build, together with `NEXT_PUBLIC_SENTRY_ENVIRONMENT` and `NEXT_PUBLIC_SENTRY_RELEASE`. |
| `FinanzOnline:Session:DefaultCredential:Username` | `FINANZONLINE_USERNAME` | FinanzOnline webservice user (benid) from the account administrator. TEST user first. |
| `FinanzOnline:Session:DefaultCredential:Password` | `FINANZONLINE_PASSWORD` | PIN for that webservice user. Never write it into git or this checklist. |
| `FinanzOnline:Session:DefaultCredential:TelematikId` | `FINANZONLINE_TELEMATIK_ID` | Telematik-ID (tid) issued with the webservice user. |
| `FinanzOnline:Session:DefaultCredential:HerstellerId` | `FINANZONLINE_HERSTELLER_ID` | UID of the software manufacturer, from Compliance. Not issued by BMF. See [`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md). |
| Public API origin for FA and Sites | `ADMIN_API_URL` | `https://api.regkasse.at` |
| POS API origin, including `/api` | `POS_API_URL` | `https://api.regkasse.at/api` |

Compose also requires those six names with no default: `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`, `JWT_SECRET_KEY`, `ADMIN_API_URL`, `POS_API_URL`. The template already sets `Tse:TseMode` to `Device` and `Fiskaly:Environment` to `LIVE`.

Verify after the API is up:

- `GET /health/live` and `GET /api/health/live` return HTTP 200.
- `GET /health/ready` and `GET /api/health/ready` return HTTP 200 with the database check Healthy.
- `GET /health/fiskaly` returns Healthy when the host Fiskaly keys authenticate. An empty host key does not prove a tenant is ready; check `GET /api/admin/fiskaly/credentials` for `configured: true` and `environment: LIVE`.
- `GET /health/finanzonline` shows simulation off. The BMF TEST Startbeleg and Jahresbeleg run is still a separate, not-yet-executed gate ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md)).

License machine fingerprint: the API hashes hostname, MAC, platform, and `/etc/machine-id` (or `/var/lib/dbus/machine-id`). Missing machine-id logs `License machine fingerprint is degraded. Sentinels used: NO_MACHINE_ID. License activation may not be stable across restarts. Production containers should mount /etc/machine-id or set a stable hostname.` On Windows Development that warning is expected. In Production containers, mount the host `/etc/machine-id` read-only, or give the API container a stable hostname, so the fingerprint does not change after a restart. No appsettings or env key overrides the fingerprint.

## DNS and TLS (D-5)

- [ ] `regkasse.at` resolves to the marketing host.
- [ ] `www.regkasse.at` resolves (alias or redirect to the apex).
- [ ] `api.regkasse.at` resolves to the API load balancer or VM.
- [ ] `admin.regkasse.at` resolves to the FA host.
- [ ] `pos.regkasse.at` resolves if POS web is hosted; otherwise the DNS decision is written down.
- [ ] TLS certificates for those names are valid and not inside the renewal window used by the edge.

## Database (D-3)

- [ ] Production PostgreSQL is a new instance. It is not a restore of local `kasse_db`, Staging, or any other non-production dump.
- [ ] Schema is migrated to the latest revision through the approved migrate job (`backend-production-migrations`). No ad-hoc `Down`.
- [ ] `dotnet ef migrations list` on that connection reports `pendingCount=0` (the pre-flight script).
- [ ] No Staging rows were copied. The first real tenant is created later with `seedDemo=false`.
- [ ] After migrations and **before** the D-0 demo tenant (`seedDemo=true`), the verification query below returns **0**. Leftover demo/test users or tenants block go-live. The later D-0 demo tenant is created on purpose and is outside this check.

Verification (read-only; both counts must be **0**):

```sql
-- Users: exact demo names plus load-test prefixes
SELECT COUNT(*) AS leftover_demo_users
FROM "AspNetUsers"
WHERE "UserName" IN (
        'admin@admin.com',
        'demo@demo.com',
        'cashier1',
        'manager1',
        'chef1',
        'admin1'
      )
   OR lower("Email") IN ('admin@admin.com', 'demo@demo.com')
   OR "UserName" ILIKE 'lt-%'
   OR "UserName" ~* '^k6cashier[0-9]+$';

-- Tenants: local/dev leftovers, including cancelled test-onboarding rows
SELECT COUNT(*) AS leftover_demo_tenants
FROM tenants
WHERE "Slug" = 'dev'
   OR "Slug" ILIKE 'dev-%'
   OR "Slug" ILIKE 'test-onboarding-%'
   OR "Slug" ILIKE 'lt-%';
```

A non-zero result stops go-live. The Production startup warning (`WarnIfDefaultSeedUsersExistInProductionAsync`) does not replace this query.

## Fiscal keys (D-2)

- [ ] TSE mode is the real device path (`TseMode=Device` / vendor Real). Demo, Off, and Fake are rejected ([`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md)).
- [ ] Fiskaly is not one shared organization. The Mandanten-Admin of each real tenant saves that tenant's LIVE API key, secret, and SCU UUID on `/settings` before the first LIVE receipt. Host `Fiskaly:ApiKey` stays empty in Production.
- [ ] FinanzOnline `UseSimulation=false` on the production host. `RksvSubmission` client kind is Real.
- [ ] No simulation flag remains in the Production environment file.
- [ ] Staging, if it shares the lock, keeps `Tse:EnforceProductionLockInStaging=true` (Staging example default). That flag does not turn Production simulation on.

## Deploy (D-1)

- [ ] API image is promoted with `deploy.yml` / `deploy-production.yml` into GitHub Environment `backend-production` (reviewers required). Auto-rollback stays off.
- [ ] Migrations were approved on `backend-production-migrations` before the app deploy.
- [ ] `frontend-admin` is deployed with build-time `NEXT_PUBLIC_API_BASE_URL=https://api.regkasse.at` and `NEXT_PUBLIC_RKSV_ENVIRONMENT=PROD`.
- [ ] `frontend-marketing` is deployed to `regkasse.at` (Vercel or nginx) with `NEXT_PUBLIC_SITE_URL` and `NEXT_PUBLIC_API_BASE_URL` set before the build.
- [ ] `frontend-sites` is deployed for tenant storefronts.
- [ ] POS build, if hosted, used `EXPO_PUBLIC_API_BASE_URL=https://api.regkasse.at/api`.
- [ ] Pre-flight script exits 0 against the new hosts.

## Cutover (D-0)

- [ ] Super Admin first login completes TOTP 2FA. Development bypass codes do not work.
- [ ] One demo tenant is created with the demo button (`seedDemo=true`, Super Admin only).
- [ ] One test sale is completed per vertical on that demo tenant only. No test sale on a real mandant.
- [ ] Audit log export works on the demo tenant: `GET /api/admin/audit-logs/export?format=csv` with a narrow date range returns 200 (FA activity log export).
- [ ] One system backup succeeds (`PgDump`) and one restore drill is recorded ([`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md)).
- [ ] Monitoring health check: `/api/health/live` and `/api/health/ready` are 200, and `/admin/monitoring` shows the API, Sentry, and Slack path.

## Post-cutover (D+1)

- [ ] 24 hours of monitoring with no unacked critical alert (Sentry, uptime, Slack).
- [ ] First real tenant is onboarded in the wizard with `seedDemo=false`.
- [ ] That tenant's Mandanten-Admin has saved Fiskaly BYOK credentials (`GET /api/admin/fiskaly/credentials` shows `configured: true` and `environment: LIVE`) and FON/SCU initialization for that ambient tenant is `INITIALIZED` ([`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md)).
- [ ] If that tenant uses a marketplace, one test order per enabled provider (Wolt, Foodora, Lieferando) appears in the online-order inbox (FA `/orders/online`). No receipt exists until the cart is paid on POS.
- [ ] First license is activated for that tenant (`POST /api/license/activate`).
- [ ] First FinanzOnline submission follows the written policy (TEST webservice user first, then PROD). Do not skip the TEST gate in [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md).

## Rollback

App binaries can move back. Fiscal history cannot.

| Surface | How to roll back | Safe to reverse |
|---------|------------------|-----------------|
| Backend | Previous image via the rollback webhook or `scripts/rollback-production.sh` with `REGKASSE_ROLLBACK_CONFIRM=YES` ([`DEPLOYMENT.md`](../DEPLOYMENT.md)) | The published API build |
| Admin | Redeploy the previous FA image. `NEXT_PUBLIC_*` is already baked into that image | The FA build |
| Marketing | Vercel rollback, or the previous nginx static build | The marketing build |
| Database schema | Not automatic. `Down` is a separate high-risk change | Do not roll back applied migrations as part of an app rollback |
| Fiscal rows | Do not delete or rewrite | Payments, receipts, TSE signatures, and FinanzOnline outbox rows stay |

Production smoke failure does not auto-roll the app (unlike Staging). Schema that already migrated stays. Signed receipts and the TSE chain are not rewritten to an earlier time.
