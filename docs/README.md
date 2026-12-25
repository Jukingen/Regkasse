# Regkasse documentation (`docs/`)

Human-facing guides for operators and developers.  
**AI / agent rules:** [`../AGENTS.md`](../AGENTS.md) · **Project brief:** [`../REGKASSE_AI_ONBOARDING.md`](../REGKASSE_AI_ONBOARDING.md) · **Contracts:** [`../ai/`](../ai/README.md) · **CI:** [`../.github/workflows/README.md`](../.github/workflows/README.md)

**Production hosts:** POS `https://pos.regkasse.at` · FA `https://admin.regkasse.at` · API `https://api.regkasse.at`  
**Local:** POS `:8081` · FA `:3000` · Sites `:3001` · API `:5184`

---

## Start here

| Doc | Audience | Topic |
|-----|----------|--------|
| [`DOCUMENTATION_STANDARDS.md`](DOCUMENTATION_STANDARDS.md) | All authors | English docs style, terminology (POS vs cash register, tenant, license) |
| [`TRANSLATION_CHECKLIST.md`](TRANSLATION_CHECKLIST.md) | Authors | Language inventory and remaining Turkish → English work |
| [`MULTI_TENANT.md`](MULTI_TENANT.md) | Dev / ops | Tenant resolution, isolation, hosts, Dev headers |
| [`IGNORE_QUERY_FILTERS_POLICY.md`](IGNORE_QUERY_FILTERS_POLICY.md) | Dev / AI | When `IgnoreQueryFilters()` is allowed vs forbidden |
| [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) | Dev / ops | Single POS UI (`pos.regkasse.at`), JWT tenant |
| [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md) | Super Admin / FA | Mandant CRUD, switcher, provisioning |
| [`TENANT_EXTENSIONS.md`](TENANT_EXTENSIONS.md) | Dev / FA | Additive tenant hooks (`Extensions.Enabled`) |
| [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md) | FA | Platform vs tenant users, Access hub |
| [`PERMISSIONS_MATRIX.md`](PERMISSIONS_MATRIX.md) | FA / security | Role × permission defaults |
| [`PERMISSIONS_MENU_MAPPING.md`](PERMISSIONS_MENU_MAPPING.md) | FA / security | Sidebar menu ↔ permission catalog groups |
| [`PROJECT_SUMMARY.md`](PROJECT_SUMMARY.md) | All | High-level product summary |
| [`TENANT_UI_CONFIG.md`](TENANT_UI_CONFIG.md) | FA / POS | Per-tenant Storno, Gutschein, cart side, tables |
| [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md) | FA / POS | Tenant-wide POS PIN override (default `1034`, 2-minute token) |
| [`POS_FEATURE_FLAGS.md`](POS_FEATURE_FLAGS.md) | FA / POS | Six POS UI flags, defaults, allowlist, how to add a flag |
| [`TENANT_ONBOARDING_WIZARD.md`](TENANT_ONBOARDING_WIZARD.md) | Super Admin | POS-ready tenant wizard (7 setup steps + summary) |
| [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md) | POS | Phone/tablet layout, 44dp touch floor, layout E2E |
| [`PROJECT_COMPREHENSIVE_DOCUMENTATION.md`](PROJECT_COMPREHENSIVE_DOCUMENTATION.md) | Dev / ops | Full improvement inventory, TSE ops wave, deploy checklist |
| [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) | Ops | New mandant onboarding |
| [`TENANT_ONBOARDING_WIZARD.md`](TENANT_ONBOARDING_WIZARD.md) | Super Admin | POS-ready create wizard (country → Startbeleg) |
| [`GETTING_STARTED_SCRIPTS.md`](GETTING_STARTED_SCRIPTS.md) | Dev (Windows) | 5-minute scripts onboarding |
| [`DOCKER_FOR_BEGINNERS.md`](DOCKER_FOR_BEGINNERS.md) | Dev (new to Docker) | Simple Docker concepts + Regkasse commands |
| [`DOCKER_TEST_PLAN.md`](DOCKER_TEST_PLAN.md) | Dev | Step-by-step local Docker verification checklist |
| [`DOCKER_PRODUCTION_READINESS.md`](DOCKER_PRODUCTION_READINESS.md) | Ops | Checklist gate + 4-step production migration plan |
| [`DOCKER_VS_LEGACY.md`](DOCKER_VS_LEGACY.md) | Dev (Windows) | **Legacy vs Docker mode** comparison + switch guide |
| [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) | Ops | Ordered production cutover sequence |
| [`MONITORING.md`](MONITORING.md) | Ops | Health, logs, Prometheus/Grafana/Loki |
| [`ALERTING.md`](ALERTING.md) | Ops | Slack / on-call / fiscal alerts |
| [`METRICS.md`](METRICS.md) | Ops / SRE | `/metrics` catalog |
| [`CI_CD.md`](CI_CD.md) | Ops | CI/CD pipeline map |
| [`GITHUB_ACTIONS.md`](GITHUB_ACTIONS.md) | Ops | Actions / Environments / secrets |
| [`DOCKER_PRODUCTION.md`](DOCKER_PRODUCTION.md) | Ops | Production Compose |
| [`SCRIPTS_REFERENCE.md`](SCRIPTS_REFERENCE.md) | Dev (Windows) | `.bat` / `.ps1` catalog, flowchart, troubleshooting |
| [`SCRIPTS_ECOSYSTEM.md`](SCRIPTS_ECOSYSTEM.md) | Dev (Windows) | Visual decision map (mermaid) |
| [`SCRIPTS_QUICK_REF.md`](SCRIPTS_QUICK_REF.md) | Dev (Windows) | One-screen icon quick card |
| [`SCRIPTS_TEST_PLAN.md`](SCRIPTS_TEST_PLAN.md) | Dev (Windows) | Automated + manual script test checklist |
| [`SCRIPTS_TEST_CHECKLIST.md`](SCRIPTS_TEST_CHECKLIST.md) | Dev (Windows) | Manual PASS/FAIL checklist (fill per session) |
| [`BATCH_FILES.md`](BATCH_FILES.md) | Dev (Windows) | Short `.bat` inventory |

---

## Architecture & tenancy

| Doc | Topic |
|-----|--------|
| [`MULTI_TENANT.md`](MULTI_TENANT.md) | Pipeline, EF filters, 404 cross-tenant, reserved hosts |
| [`IGNORE_QUERY_FILTERS_POLICY.md`](IGNORE_QUERY_FILTERS_POLICY.md) | `IgnoreQueryFilters()` allowed categories, forbidden paths, review checklist |
| [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) | Shared POS; not `{slug}` POS hosts |
| [`IMPERSONATION.md`](IMPERSONATION.md) / [`IMPERSONATION_FLOW.md`](IMPERSONATION_FLOW.md) | Super Admin → mandant session |
| [`CASH_REGISTER_LIFECYCLE.md`](CASH_REGISTER_LIFECYCLE.md) | Register open/close/decommission |
| [`WORKING_HOURS.md`](WORKING_HOURS.md) | Website/app hours only (never POS/FA) |
| [`adr/0001-multi-tenant-architecture.md`](adr/0001-multi-tenant-architecture.md) | Why shared-database multi-tenant, and how isolation works |
| [`adr/0002-fiscal-compliance-rksv.md`](adr/0002-fiscal-compliance-rksv.md) | Why AT receipts are signed, chain and DEP at a glance |
| [`adr/0003-marketplace-integration.md`](adr/0003-marketplace-integration.md) | Wolt, Foodora, Lieferando intake |
| [`adr/0004-fiskaly-byok.md`](adr/0004-fiskaly-byok.md) | One Fiskaly organization per mandant |
| [`adr/0005-pwa-vs-tauri.md`](adr/0005-pwa-vs-tauri.md) | Web-first; PWA and Tauri are not in scope |
| [`EXPORT_GUIDE.md`](EXPORT_GUIDE.md) | Streamed CSV/Excel tenant exports |

---

## Digital services, online orders & online payments

| Doc | Topic |
|-----|--------|
| [`DIGITAL_SERVICES.md`](DIGITAL_SERVICES.md) | Website / app generators, requests |
| [`ONLINE_ORDERS.md`](ONLINE_ORDERS.md) | Non-fiscal website/app order inbox & status |
| [`ONLINE_PAYMENTS.md`](ONLINE_PAYMENTS.md) | POS Kreditkarte / PayPal intents, Stripe/Mock, FA Online-Zahlungen |
| [`CHANGELOG.md`](CHANGELOG.md) | Digital / orders feature wave |

Runtime storefront app: [`../frontend-sites/README.md`](../frontend-sites/README.md) (`/[slug]`, public catalog APIs). Custom hosts: verified `TenantDomain` (`website.manage`).

---

## POS hosted online payments (card / PayPal)

Not the same as website **online orders**. Gateway intents live in `gateway_payment_intents` until fiscal `POST /api/pos/payment`.

| Doc | Topic |
|-----|--------|
| [`ONLINE_PAYMENTS.md`](ONLINE_PAYMENTS.md) | Flow, Stripe/Mock config, FA **Online-Zahlungen** console, webhook/orphan troubleshooting |

---

## Backup & disaster recovery

| Doc | Topic |
|-----|--------|
| [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) | **Hub** (start here) |
| [`BACKUP_SYSTEM.md`](BACKUP_SYSTEM.md) | Full system guide |
| [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md) | Mandanten-Admin vs Super Admin |
| [`BACKUP_CONTENT_POLICY.md`](BACKUP_CONTENT_POLICY.md) | Tenant vs System content / cost |
| [`restore-boundary-notes.md`](restore-boundary-notes.md) | No production restore via API |
| [`RKSV_COMPLIANCE.md`](RKSV_COMPLIANCE.md) | Restore/backup RKSV guardrails |
| [`backup-phase1-runbook.md`](backup-phase1-runbook.md) / [`backup-phase2-runbook.md`](backup-phase2-runbook.md) | Phase runbooks |
| [`backup-orchestrator-distributed-lock.md`](backup-orchestrator-distributed-lock.md) | Orchestrator lock |
| [`restore-verification-drill-runbook.md`](restore-verification-drill-runbook.md) | Restore drills |
| [`restore-verification-distributed-lock.md`](restore-verification-distributed-lock.md) | Drill lock |

FA hub: `/backup` (+ `/backup/costs`, `/backup/compliance`, dashboard, runs, configuration, audit). Legacy aliases `/settings/backup-dr`, `/admin/backup` redirect to `/backup`.

---

## Fiscal / RKSV / FinanzOnline

| Doc | Topic |
|-----|--------|
| [`COUNTRIES.md`](COUNTRIES.md) | **Multi-country hub** (AT production; DE/CH/EU shape-only) |
| [`COUNTRY_LAYER_CUTOVER.md`](COUNTRY_LAYER_CUTOVER.md) | Country-layer production cutover (migrations, flags, FA, blackout windows) |
| [`FISCAL_GERMANY.md`](FISCAL_GERMANY.md) | Germany fiscal **stub** (not production-ready) |
| [`FISCAL_GERMANY_PROVIDER_DECISION.md`](FISCAL_GERMANY_PROVIDER_DECISION.md) | Paket 20: SIGN DE vs Epson/Swissbit (decision; not implemented) |
| [`FISCAL_SWITZERLAND.md`](FISCAL_SWITZERLAND.md) | Switzerland MWST / QR-Rechnung **stub** (not production-ready) |
| [`FISCAL_SWITZERLAND_QR_PLAN.md`](FISCAL_SWITZERLAND_QR_PLAN.md) | Paket 21: SIX IG 2.3 QR-bill plan (not implemented) |
| [`EINVOICING_EU.md`](EINVOICING_EU.md) | EU e-invoicing / ViDA readiness **stub** (no submission) |
| [`EINVOICING_EU_SUBMISSION_PLAN.md`](EINVOICING_EU_SUBMISSION_PLAN.md) | Paket 22: Peppol/UBL vs national platforms (plan; not implemented) |
| [`ENVIRONMENT_CONFIGURATION.md`](ENVIRONMENT_CONFIGURATION.md) | **Dev / Staging / Production / Canary, RELEASE_STAGE, banners, promotion** |
| [`STAGING_SETUP.md`](STAGING_SETUP.md) | **Staging hosts, secrets, smoke, local Staging, CH canary prep** |
| [`CANARY_DEPLOYMENT.md`](CANARY_DEPLOYMENT.md) | **Tenant-based canary: selection, soak monitoring, rollback** |
| [`DEPLOYMENT_COMPLIANCE.md`](DEPLOYMENT_COMPLIANCE.md) | **Production RKSV gate, ComplianceOfficer, audit trail** |
| [`FEATURE_FLAGS.md`](FEATURE_FLAGS.md) | **Feature flags: config defaults, tenant_settings overrides, Admin API, FA UI** |
| [`POS_FEATURE_FLAGS.md`](POS_FEATURE_FLAGS.md) | POS UI flags, allowlist, defaults, how to add a flag |
| [`DATABASE_MIGRATION_STRATEGY.md`](DATABASE_MIGRATION_STRATEGY.md) | **Additive EF migrations, Staging→Prod CI, rollback posture** |
| [`DEPLOYMENT_SMOKE_TEST.md`](DEPLOYMENT_SMOKE_TEST.md) | **Smoke checks, manual run, CI auto vs manual rollback** |
| [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) | Simulation → production cutover |
| [`RKSV_ACTION_PLAN.md`](RKSV_ACTION_PLAN.md) / [`RKSV_IMPLEMENTATION_READINESS.md`](RKSV_IMPLEMENTATION_READINESS.md) | Simulation-first priorities / Go-No-Go |
| [`RKSV_COMPLIANCE.md`](RKSV_COMPLIANCE.md) | Backup/restore compliance notes |
| [`RKSV_CASH_REGISTER_OPERATIONS.md`](RKSV_CASH_REGISTER_OPERATIONS.md) | Register operations |
| [`RKSV_AFTER_TAGESABSCHLUSS.md`](RKSV_AFTER_TAGESABSCHLUSS.md) | After daily closing |
| [`RKSV_RECEIPT_INVOICE_REQUIREMENTS.md`](RKSV_RECEIPT_INVOICE_REQUIREMENTS.md) | Receipt/invoice requirements |
| [`RKSV_OFFICIAL_SOURCES.md`](RKSV_OFFICIAL_SOURCES.md) | Official BMF references |
| [`RKSV_BMF_BELEGCHECK_WORKFLOW.md`](RKSV_BMF_BELEGCHECK_WORKFLOW.md) | Belegcheck workflow |
| [`RKSV_EIGENZERTIFIZIERUNG_TEMPLATE.md`](RKSV_EIGENZERTIFIZIERUNG_TEMPLATE.md) | Self-certification template |
| [`DEP_EXPORT_DEVELOPMENT.md`](DEP_EXPORT_DEVELOPMENT.md) / [`DEP_EXPORT_COMPLETION.md`](DEP_EXPORT_COMPLETION.md) | DEP §7 export |
| [`BACKDATED_TAGESABSCHLUSS.md`](BACKDATED_TAGESABSCHLUSS.md) | Backdated closing |
| [`OFFLINE_SYSTEM_INDEX.md`](OFFLINE_SYSTEM_INDEX.md) | Two offline systems (intents vs orders) |
| [`OFFLINE_PRODUCTION_DEPLOYMENT.md`](OFFLINE_PRODUCTION_DEPLOYMENT.md) | Offline prod deploy |
| [`OFFLINE_MANUAL_TEST_CHECKLIST.md`](OFFLINE_MANUAL_TEST_CHECKLIST.md) / [`OFFLINE_SYSTEM_TEST_PLAN.md`](OFFLINE_SYSTEM_TEST_PLAN.md) | Offline testing |
| [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) | FO production cutover |
| [`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md) | Soft TSE Production lock |
| [`finanzonline-*.md`](finanzonline-pilot-go-no-go-gate.md) | Pilot / BMF test runbooks |

Release notes under [`release/`](release/) (FO reconciliation, offline separation, fiscal export, go-live checklists).

---

## Auth, users, license, billing

| Doc | Topic |
|-----|--------|
| [`AUTH_TWO_FACTOR.md`](AUTH_TWO_FACTOR.md) | SuperAdmin TOTP / Dev bypass |
| [`AUTH_LOGOUT.md`](AUTH_LOGOUT.md) | Logout security (cookies, stamp, CSRF, FA/POS) |
| [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md) | Tenant POS PIN override, gated routes, audit |
| [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md) | Users, Access & Roles hub |
| [`LICENSE_SYSTEM.md`](LICENSE_SYSTEM.md) / [`LICENSE_MANAGEMENT_DESIGN.md`](LICENSE_MANAGEMENT_DESIGN.md) | Deployment vs mandant license |
| [`BILLING_TENANT_LICENSE.md`](BILLING_TENANT_LICENSE.md) | License sales |
| [`BILLING_TESTING.md`](BILLING_TESTING.md) / [`BILLING_E2E_TEST_PLAN.md`](BILLING_E2E_TEST_PLAN.md) | Billing tests |
| [`EMAIL_CONFIGURATION.md`](EMAIL_CONFIGURATION.md) | SMTP / activity email |
| [`API_CONTRACTS.md`](API_CONTRACTS.md) | API contract notes (detail) — see also root [`../API_CONTRACT.md`](../API_CONTRACT.md) |
| [`API_LEGACY_DEPRECATION.md`](API_LEGACY_DEPRECATION.md) | Legacy routes |

---

## Deploy, mobile, ops

| Doc | Topic |
|-----|--------|
| [`ADMIN_FA_DEPLOY.md`](ADMIN_FA_DEPLOY.md) | Admin deploy |
| [`CI_CD.md`](CI_CD.md) | CI/CD pipeline map (`ci.yml`, `deploy.yml`, fiscal gates) |
| [`GITHUB_ACTIONS.md`](GITHUB_ACTIONS.md) | Actions, Environments, secrets checklist |
| [`MONITORING.md`](MONITORING.md) | Health, Prometheus/Grafana/Loki (`monitoring/`) |
| [`ALERTING.md`](ALERTING.md) | Slack / on-call / fiscal alert wiring |
| [`METRICS.md`](METRICS.md) | `/metrics` catalog |
| [`DOCKER.md`](DOCKER.md) / [`DOCKER.de.md`](DOCKER.de.md) | **Docker hub** (EN / DE) — Compose modes, links |
| [`DOCKER_FOR_BEGINNERS.md`](DOCKER_FOR_BEGINNERS.md) | Docker concepts + Regkasse commands |
| [`DOCKER_TEST_PLAN.md`](DOCKER_TEST_PLAN.md) | Local Docker verification (Track A Soft TSE / Track B prod) |
| [`DOCKER_PRODUCTION.md`](DOCKER_PRODUCTION.md) | Production Compose (`docker-compose.prod.yml`) |
| [`DOCKER_PRODUCTION_READINESS.md`](DOCKER_PRODUCTION_READINESS.md) | Checklist gate + 4-step production migration |
| [`DOCKER_ENV_VARS.md`](DOCKER_ENV_VARS.md) | Compose / container env reference |
| [`DOCKER_WINDOWS_SETUP.md`](DOCKER_WINDOWS_SETUP.md) | Docker Desktop + WSL2 on Windows |
| [`DOCKER_WINDOWS_TROUBLESHOOTING.md`](DOCKER_WINDOWS_TROUBLESHOOTING.md) | Docker Windows install / runtime / network fixes |
| [`DOCKER_VS_LEGACY.md`](DOCKER_VS_LEGACY.md) | Legacy host scripts vs Docker Compose (Windows bats) |
| [`DOCKER_SETUP.md`](DOCKER_SETUP.md) / [`DOCKER_SETUP.de.md`](DOCKER_SETUP.de.md) | **Docker migration & setup plan** (EN / DE) |
| [`DOCKER_WINDOWS_SETUP.de.md`](DOCKER_WINDOWS_SETUP.de.md) / [`DOCKER_WINDOWS_TROUBLESHOOTING.de.md`](DOCKER_WINDOWS_TROUBLESHOOTING.de.md) | Docker Windows (Deutsch) |
| [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) | Ordered production cutover sequence |
| [`SALES_REPORTS.md`](SALES_REPORTS.md) | FA detailed sales report |
| [`ACCOUNTING_EXPORT.md`](ACCOUNTING_EXPORT.md) | BMD / RZL booking CSV |
| [`DEMO_GUIDE.md`](DEMO_GUIDE.md) | Dev demo walkthrough (`dev` tenant) |
| [`ANDROID_RELEASE_SIGNING.md`](ANDROID_RELEASE_SIGNING.md) | Android signing |
| [`REGKASSE_APK_INSTALLATIONSANLEITUNG.md`](REGKASSE_APK_INSTALLATIONSANLEITUNG.md) | APK install (de) |
| [`beta-env-matrix.md`](beta-env-matrix.md) / [`beta-smoke-checklist.md`](beta-smoke-checklist.md) | Beta |
| [`ops-known-gaps.md`](ops-known-gaps.md) | Known ops gaps |
| [`backend-postgresql-integration-tests.md`](backend-postgresql-integration-tests.md) | PG integration tests |
| [`E2E_GUIDE.md`](E2E_GUIDE.md) | POS Playwright: Fake TSE for E2E, Fiskaly for manual testing |
| [`acceptance-authoritative-simulation-tests.md`](acceptance-authoritative-simulation-tests.md) | Acceptance simulation |
| [`inventory-lager-optional.md`](inventory-lager-optional.md) | Optional inventory |
| [`contributing-i18n.md`](contributing-i18n.md) | i18n contribution notes |

i18n tooling: [`../localization/README.md`](../localization/README.md).

---

## Changelogs

| Doc | Topic |
|-----|--------|
| [`CHANGELOG.md`](CHANGELOG.md) | Digital services / online orders wave |
| [`CHANGELOG_RECENT.md`](CHANGELOG_RECENT.md) | Recent engineering waves |
| [`CHANGELOG_TENANT_MANAGEMENT.md`](CHANGELOG_TENANT_MANAGEMENT.md) | Tenant/license FA changes |
| [`../CHANGELOG.md`](../CHANGELOG.md) | Root Keep a Changelog |

---

## `release/` (engineering notes)

Focused release/runbook docs (FinanzOnline, offline systems, fiscal export, metrics, go-live). Start from [`release/OFFLINE_SYSTEMS_SEPARATION.md`](release/OFFLINE_SYSTEMS_SEPARATION.md) or the FO reconciliation notes when working those areas. Prefer linking from a hub doc above rather than duplicating.

---

## Conventions

- Prefer updating an existing hub over inventing a parallel guide.
- Production POS is **not** `{slug}.regkasse.at` — see [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md).
- Cross-tenant access → HTTP **404** (not 403).
- Link package READMEs for setup; keep fiscal/RKSV claims diagnostic unless citing official sources.

---

## Full file inventory

Alphabetical list of Markdown under `docs/` (excluding nested package docs). Topic hubs above are the preferred entry points; `release/` holds engineering notes.

### Root `docs/`

| File | Notes |
|------|--------|
| [`acceptance-authoritative-simulation-tests.md`](acceptance-authoritative-simulation-tests.md) | Acceptance simulation tests |
| [`ADMIN_FA_DEPLOY.md`](ADMIN_FA_DEPLOY.md) | Admin FA deploy |
| [`ANDROID_RELEASE_SIGNING.md`](ANDROID_RELEASE_SIGNING.md) | Android signing |
| [`API_CONTRACTS.md`](API_CONTRACTS.md) | API contract notes |
| [`API_LEGACY_DEPRECATION.md`](API_LEGACY_DEPRECATION.md) | Legacy route policy |
| [`AUTH_TWO_FACTOR.md`](AUTH_TWO_FACTOR.md) | SuperAdmin 2FA |
| [`AUTH_LOGOUT.md`](AUTH_LOGOUT.md) | Logout security |
| [`BACKDATED_TAGESABSCHLUSS.md`](BACKDATED_TAGESABSCHLUSS.md) | Backdated daily closing |
| [`backend-postgresql-integration-tests.md`](backend-postgresql-integration-tests.md) | PG integration tests |
| [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) | Backup hub |
| [`BACKUP_CONTENT_POLICY.md`](BACKUP_CONTENT_POLICY.md) | Tenant vs System content |
| [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md) | Backup RBAC |
| [`BACKUP_SYSTEM.md`](BACKUP_SYSTEM.md) | Full backup guide |
| [`backup-orchestrator-distributed-lock.md`](backup-orchestrator-distributed-lock.md) | Orchestrator lock |
| [`backup-phase1-runbook.md`](backup-phase1-runbook.md) / [`backup-phase2-runbook.md`](backup-phase2-runbook.md) | Phase runbooks |
| [`beta-env-matrix.md`](beta-env-matrix.md) / [`beta-smoke-checklist.md`](beta-smoke-checklist.md) | Beta |
| [`BILLING_*.md`](BILLING_TENANT_LICENSE.md) | License sales + tests |
| [`CASH_REGISTER_LIFECYCLE.md`](CASH_REGISTER_LIFECYCLE.md) | Register lifecycle |
| [`CHANGELOG*.md`](CHANGELOG.md) | Docs changelogs |
| [`contributing-i18n.md`](contributing-i18n.md) | i18n notes |
| [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) | Mandant onboarding |
| [`DEP_EXPORT_*.md`](DEP_EXPORT_DEVELOPMENT.md) | DEP §7 |
| [`DIGITAL_SERVICES.md`](DIGITAL_SERVICES.md) | Website / app generators |
| [`DOCKER.md`](DOCKER.md) / [`DOCKER.de.md`](DOCKER.de.md) | Docker hub (EN / DE) |
| [`DOCKER_SETUP.md`](DOCKER_SETUP.md) / [`DOCKER_SETUP.de.md`](DOCKER_SETUP.de.md) | Docker migration & setup plan |
| [`DOCKER_WINDOWS_SETUP.md`](DOCKER_WINDOWS_SETUP.md) / [`.de.md`](DOCKER_WINDOWS_SETUP.de.md) | Docker Desktop + WSL2 |
| [`DOCKER_WINDOWS_TROUBLESHOOTING.md`](DOCKER_WINDOWS_TROUBLESHOOTING.md) / [`.de.md`](DOCKER_WINDOWS_TROUBLESHOOTING.de.md) | Docker Windows troubleshooting |
| [`EMAIL_CONFIGURATION.md`](EMAIL_CONFIGURATION.md) | SMTP |
| [`E2E_GUIDE.md`](E2E_GUIDE.md) | POS Playwright: Fake TSE for E2E, Fiskaly for manual testing |
| [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) | FO cutover |
| [`finanzonline-*.md`](finanzonline-pilot-go-no-go-gate.md) | FO pilot / BMF templates |
| [`IMPERSONATION.md`](IMPERSONATION.md) / [`IMPERSONATION_FLOW.md`](IMPERSONATION_FLOW.md) | Super Admin impersonation |
| [`inventory-lager-optional.md`](inventory-lager-optional.md) | Optional inventory |
| [`LICENSE_*.md`](LICENSE_SYSTEM.md) | License system / design |
| [`MULTI_TENANT.md`](MULTI_TENANT.md) | **Key** — tenancy |
| [`OFFLINE_*.md`](OFFLINE_SYSTEM_INDEX.md) | Offline systems |
| [`ONLINE_ORDERS.md`](ONLINE_ORDERS.md) | Online orders inbox |
| [`ops-known-gaps.md`](ops-known-gaps.md) | Ops gaps |
| [`PERMISSIONS_MATRIX.md`](PERMISSIONS_MATRIX.md) | Role × permission |
| [`POS_FEATURE_FLAGS.md`](POS_FEATURE_FLAGS.md) | POS UI feature flags |
| [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md) | Tenant POS PIN override |
| [`POSTMAN_GUIDE.md`](POSTMAN_GUIDE.md) | Import and run the Postman collection |
| [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) | **Key** — single POS UI |
| [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md) | POS layout / touch / layout E2E |
| [`TENANT_UI_CONFIG.md`](TENANT_UI_CONFIG.md) | Per-tenant cashier UI |
| [`PROJECT_SUMMARY.md`](PROJECT_SUMMARY.md) | Product summary |
| [`README.md`](README.md) | This index |
| [`REGKASSE_APK_INSTALLATIONSANLEITUNG.md`](REGKASSE_APK_INSTALLATIONSANLEITUNG.md) | APK install (de) |
| [`restore-*.md`](restore-boundary-notes.md) | Restore boundary / drills |
| [`COUNTRIES.md`](COUNTRIES.md) | Multi-country fiscal hub |
| [`COUNTRY_LAYER_CUTOVER.md`](COUNTRY_LAYER_CUTOVER.md) | Country-layer production cutover |
| [`EINVOICING_EU.md`](EINVOICING_EU.md) / [`FISCAL_GERMANY.md`](FISCAL_GERMANY.md) / [`FISCAL_SWITZERLAND.md`](FISCAL_SWITZERLAND.md) | Country fiscal stubs (not production-ready) |
| [`FISCAL_GERMANY_PROVIDER_DECISION.md`](FISCAL_GERMANY_PROVIDER_DECISION.md) / [`FISCAL_SWITZERLAND_QR_PLAN.md`](FISCAL_SWITZERLAND_QR_PLAN.md) / [`EINVOICING_EU_SUBMISSION_PLAN.md`](EINVOICING_EU_SUBMISSION_PLAN.md) | Paket 20/21/22 plans (not implemented) |
| [`RKSV_*.md`](RKSV_COMPLIANCE.md) | RKSV / BMF / operations |
| [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md) | **Key** — FA mandant CRUD |
| [`TENANT_ONBOARDING_WIZARD.md`](TENANT_ONBOARDING_WIZARD.md) | Super Admin POS-ready tenant wizard |
| [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md) | **Key** — users / Access hub |
| [`WORKING_HOURS.md`](WORKING_HOURS.md) | Website hours only |

### `docs/release/`

Engineering / go-live notes (FO reconciliation, offline separation, fiscal export, metrics, coverage). Prefer hub docs for day-to-day ops; use `release/` when implementing or verifying a specific wave.

| Area | Examples |
|------|----------|
| Offline | [`OFFLINE_SYSTEMS_SEPARATION.md`](release/OFFLINE_SYSTEMS_SEPARATION.md), [`POS_OFFLINE_QUEUE_UX.md`](release/POS_OFFLINE_QUEUE_UX.md), … |
| FinanzOnline | [`FINANZONLINE_RECONCILIATION.md`](release/FINANZONLINE_RECONCILIATION.md), retry/alerting, test-mode E2E |
| Fiscal export | [`FISCAL_EXPORT_DIAGNOSTICS.md`](release/FISCAL_EXPORT_DIAGNOSTICS.md), terminology, migration timeline |
| Go-live / review | [`GO_LIVE_FISCAL_CHECKLIST.md`](release/GO_LIVE_FISCAL_CHECKLIST.md), [`TECH_REVIEW_BACKLOG.md`](release/TECH_REVIEW_BACKLOG.md) |

Archived delivery notes live under [`_archive/`](_archive/README.md).

**Last reviewed:** 2026-12-23 — POS PIN override, POS feature flags, and the tenant onboarding wizard.