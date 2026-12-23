# AGENTS.md - Regkasse POS System Development Rules

This file is the GitHub-visible index. Cursor applies [`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc) on every task. Other rules attach by glob, or manually for workflow and deploy. Edit the matching `.mdc` file. Do not paste the full rule set back here.

**Last updated:** 2026-12-23

## Stack pins

`package.json` and `backend/KasseAPI_Final.csproj` are the source of truth. This table is a summary.

| Component | Pin |
|-----------|-----|
| .NET / ASP.NET Core / EF Core | .NET 10 (`net10.0`). EF Core **10.0.15**; EF Identity/Design/InMemory **10.0.14**; JwtBearer **10.0.15**; `Npgsql.EntityFrameworkCore.PostgreSQL` **10.0.3** |
| Node.js | 22+ (CI runs 22). The root `package.json` `engines` still says `>=20`. |
| Next.js (FA, Sites, Marketing) | 16.4.6 (`^16.4.6`) |
| React (web) | 19.3.x |
| Ant Design (FA) | 6 (`^6.4.3`) |
| Expo (POS) | SDK 58 (`expo` `^58.0.0`, lockfile 58.0.26) |
| React Native / React (POS) | 0.88.1 / 19.3.0 |

## Rule files

| File | Applies | Contents |
|------|---------|----------|
| [`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc) | Always | Repo layout, source of truth, working style, language, tenancy, API boundaries, high-risk list |
| [`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc) | `backend/**/*.cs` | EF Core, no `IgnoreQueryFilters()` except Super Admin, auth, limits, backup, caching, security |
| [`.cursor/rules/101-frontend-admin.mdc`](.cursor/rules/101-frontend-admin.mdc) | `frontend-admin/**/*.{ts,tsx}` | FA conventions, `useNotify()`, `useAntdApp()`, no static Ant Design APIs |
| [`.cursor/rules/102-frontend-pos.mdc`](.cursor/rules/102-frontend-pos.mdc) | `frontend/**/*.{ts,tsx}` | German POS UI, offline queue, vouchers, working hours |
| [`.cursor/rules/103-database.mdc`](.cursor/rules/103-database.mdc) | `**/Migrations/**/*.cs`, `**/*.sql` | Additive migrations only; do not edit committed migrations |
| [`.cursor/rules/104-fiscal.mdc`](.cursor/rules/104-fiscal.mdc) | `backend/Services/Tse*`, `backend/Services/Rksv*`, `backend/Tse/**` | Signature chain, receipt numbers, DEP, country regimes |
| [`.cursor/rules/105-testing.mdc`](.cursor/rules/105-testing.mdc) | `**/*.test.*`, `**/*.spec.*`, `**/*Tests.cs` | Test conventions and validation commands |
| [`.cursor/rules/200-workflow.mdc`](.cursor/rules/200-workflow.mdc) | Manual | Pull requests, commit messages, no direct push to `main` / `master` |
| [`.cursor/rules/201-deploy.mdc`](.cursor/rules/201-deploy.mdc) | Manual | Deployment checklist and environment variables |

For medium or large tasks, also read [`REGKASSE_AI_ONBOARDING.md`](REGKASSE_AI_ONBOARDING.md), optionally [`docs/PROJECT_COMPREHENSIVE_DOCUMENTATION.md`](docs/PROJECT_COMPREHENSIVE_DOCUMENTATION.md), and the relevant file under [`ai/`](ai/).

## Recent milestones

- RKSV outage mode (3 phases): outage receipts, Sammelbeleg, and manual receipt entry. Guide: [`docs/RKSV_OUTAGE_MODE.md`](docs/RKSV_OUTAGE_MODE.md).
- Tenant POS UI config (Storno, Gutschein, cart left/right) on `tenant_vertical_overrides.overrides_json`. FA `/settings/pos-layout`. Guide: [`docs/TENANT_UI_CONFIG.md`](docs/TENANT_UI_CONFIG.md).
- Per-tenant Fiskaly credentials (BYOK) and the production cutover note in [`docs/FISKALY_PRODUCTION_CUTOVER.md`](docs/FISKALY_PRODUCTION_CUTOVER.md). Startup still only logs a warning when a tenant row is missing. `FiskalyTenantCredentialHealthCheck` (`ready` tag) makes `GET /api/health/ready` and `GET /health/ready` return 503 in Production/Staging until those rows exist. `GET /api/health` is unchanged.
- `ASPNETCORE_ENVIRONMENT` must be exactly `Development`, `Production`, or `Staging` (`HostEnvironmentNameGuard`). Any other name fails startup. OpenAPI export skips the guard.
- TSE unsafe modes in Production/Staging need both `Tse:AllowUnsafeFiscalModesInProduction=true` and `Tse:BreakGlassAcknowledgedBy`. Startup then writes `AuditEventType.TseBreakGlassActivated`. `FinanzOnline:RksvSubmission:ClientKind=Fake` fails startup outside Development; `AllowFakeClientInProduction` does not override that.
- Wolt, Foodora, and Lieferando online-order intake. Operator steps: [`docs/MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md`](docs/MARKETPLACE_INTEGRATIONS_OPERATOR_GUIDE.md).
- GDPR purge keeps fiscal amounts, TSE signatures, and the RKSV issuer snapshot on payments, and strips other tenant PII.
- `PaymentService` refactor: split into 14 injected services plus one static helper (`PaymentCommitFailureMapper`), under `backend/Services/Payment*.cs`. `PaymentService.cs` went from 5,487 lines (before the first extraction, `926ac2c1`) to 1,271. It is still a high-risk flow. Change the extracted service that owns the step, not the orchestrator. List: [`docs/AI_CONTEXT.md`](docs/AI_CONTEXT.md).
- Audit log export: `GET /api/admin/audit-logs/export?format=csv|xlsx` (`audit.view`). It uses the same filters and PostgreSQL full-text `search` as `api/AuditLog`, and rejects more than 100,000 rows with `EXPORT_TOO_LARGE`. Not a new boundary: it stays under `/api/admin/*`.
- Detailed sales report: `GET /api/admin/reports/sales-detailed` (`report.view`) and `GET /api/admin/reports/sales-detailed/export?format=csv|xlsx` (`report.export`). Group by `product`, `category`, or `day`. Display rollup only; refunds and stornos are omitted. FA: `/reporting/sales-detailed`. Guide: [`docs/SALES_REPORTS.md`](docs/SALES_REPORTS.md).
- Accounting booking CSV: `GET /api/admin/accounting/export?format=csv` (`report.export`). Dialect `regkasse-buchungen-v1` for BMD and RZL import assistants. Not a ledger posting. Guide: [`docs/ACCOUNTING_EXPORT.md`](docs/ACCOUNTING_EXPORT.md).
- Dev demo walkthrough: `npm run seed:demo-polished` on slug `dev` only. Logins, sales report, POS payment, and the website inbox stand-ins: [`docs/DEMO_GUIDE.md`](docs/DEMO_GUIDE.md).
- POS cashier UI: split payment with cash change, product barcode scan (`barcodeScan`), payment-history and sales charts, header offline indicator, table merge, move, and split, in-app toast notifications, and light/dark/system theme. Responsive layout: [`docs/RESPONSIVE_TESTING.md`](docs/RESPONSIVE_TESTING.md). Barcode gating: [`docs/VERTICAL_PROFILES.md`](docs/VERTICAL_PROFILES.md).
- POS PIN override: tenant-wide 4-digit PIN (default `1034`) issues a 2-minute `X-Pos-Pin-Override` token for gated POS actions. Failed attempts persist in `pos_pin_attempts`. Manager reset, FA `/settings/pos-pin`, audit `POS_PIN_VERIFIED` / `POS_PIN_FAILED`, and the POS **PIN aktiv** indicator. Guide: [`docs/POS_PIN_OVERRIDE.md`](docs/POS_PIN_OVERRIDE.md).
- POS UI feature flags (6): `EnableGastroExtraButtons` (default off), plus `EnableQuickQuantity`, `EnableSplitPayment`, `EnableBarcodeScan`, `EnableTableOps`, and `EnablePinOverride` (each default on). Super Admin per-tenant override. POS reads `GET /api/pos/feature-flags`. Guide: [`docs/POS_FEATURE_FLAGS.md`](docs/POS_FEATURE_FLAGS.md). Catalog: [`docs/FEATURE_FLAGS.md`](docs/FEATURE_FLAGS.md).
- Tenant onboarding wizard: seven setup steps (country, tenant + Manager, company, vertical, cashier, Startbeleg, optional) plus a summary. FA `/admin/tenants/create/wizard` and `/admin/tenants/{id}/onboarding`. Guide: [`docs/TENANT_ONBOARDING_WIZARD.md`](docs/TENANT_ONBOARDING_WIZARD.md).
- Backend coverage: Email, DataRights, DataExport, Vouchers, and hosted services (`RemainingCoverageEmailTests`, `RemainingDataExportCoverageTests`, `VoucherExportServiceTests`, `RemainingHostedServiceCoverageTests`, `DataDeletionServiceFlowTests`).
- Rate limiting: `POST /api/Auth/login`, `POST /api/Auth/forgot-password`, and `POST /api/pos/pin/verify` use the `auth` policy (5 requests / minute per IP and path). Other API traffic uses 100 requests / minute per user or IP. Excess returns HTTP 429 with `Retry-After`. Production enables `RateLimiting:Enabled`. Health, swagger, and `/metrics` stay exempt.
- JWT hardening: access tokens must be HS256 (`ValidAlgorithms`), signed, unexpired (`ClockSkew` zero), and presented as `Authorization: Bearer` or the FA cookie. Query-string `access_token` is rejected. `JwtSettings:SecretKey` must be at least 32 characters.
- RKSV QR amount fix: QR Betrag-Satz amounts equal the receipt gross totals from `CartMoneyHelper`. Tender (cash / card / mixed) is not part of the QR payload. Tests: `RksvQrAmountMatchesReceiptTests`.

## Where to read more

- [`docs/AI_CONTEXT.md`](docs/AI_CONTEXT.md) — one-page start for a new chat
- [`docs/RKSV_OUTAGE_MODE.md`](docs/RKSV_OUTAGE_MODE.md) — RKSV outage mode (outage receipts, Sammelbeleg, Nacherfassung)
- [`docs/TENANT_UI_CONFIG.md`](docs/TENANT_UI_CONFIG.md) — per-tenant Storno, Gutschein, and cart position (`/settings/pos-layout`)
- [`docs/POS_PIN_OVERRIDE.md`](docs/POS_PIN_OVERRIDE.md) — tenant POS PIN override
- [`docs/POS_FEATURE_FLAGS.md`](docs/POS_FEATURE_FLAGS.md) — POS UI feature flags
- [`docs/TENANT_ONBOARDING_WIZARD.md`](docs/TENANT_ONBOARDING_WIZARD.md) — Super Admin POS-ready tenant wizard
- [docs/PRODUCTION_CUTOVER.md](docs/PRODUCTION_CUTOVER.md) — ordered production cutover checklist (Fiskaly BYOK, marketplaces, audit export, GDPR purge)
- [`docs/SECURITY_ADVISORIES.md`](docs/SECURITY_ADVISORIES.md) — accepted npm audit risk on the Expo SDK 58 lockfile: 0 high, 26 moderate (checked 2026-11-27), all dev-time. Do not run `npm audit fix --force`.

## Section index

Headings below keep existing doc anchors. The rule text lives in the linked file.

## Purpose
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Cursor / AI Agent Integration
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Language Rules
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Working Style
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Source of Truth
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Read Before Changing Code
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Recent Improvements (2026-07)
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Repo Map
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

### Updated Stack Versions
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Multi-Tenant Architecture (CRITICAL)
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## API Boundaries (DO NOT CROSS)
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## License Sales (Super Admin Only)
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Trial / Demo system
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Tenant Limits
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Self-service portal (Mein Konto)
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Unified license
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Authentication & User Management
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

#### Expired license — customer data management (RKSV)
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Audit & Compliance
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Fiscal Rules (RKSV/TSE)
[`.cursor/rules/104-fiscal.mdc`](.cursor/rules/104-fiscal.mdc)

### DEP §7 Export (Datenerfassungsprotokoll / Signaturjournal)
[`.cursor/rules/104-fiscal.mdc`](.cursor/rules/104-fiscal.mdc)

## Country & Fiscal Regimes (Multi-Country)
[`.cursor/rules/104-fiscal.mdc`](.cursor/rules/104-fiscal.mdc)

## Backup & Disaster Recovery
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Activity Feed & Notifications
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Security Rules
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Directory Hints
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## AI Docs Routing Hints
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Code Quality Rules
[`.cursor/rules/105-testing.mdc`](.cursor/rules/105-testing.mdc)

## High-Risk Flows (DO NOT TOUCH WITHOUT CAREFUL VALIDATION)
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Do NOT
[`.cursor/rules/000-core.mdc`](.cursor/rules/000-core.mdc)

## Database Baseline Rules
[`.cursor/rules/103-database.mdc`](.cursor/rules/103-database.mdc)

## Caching (Backend)
[`.cursor/rules/100-backend.mdc`](.cursor/rules/100-backend.mdc)

## Frontend-Admin (FA) Conventions
[`.cursor/rules/101-frontend-admin.mdc`](.cursor/rules/101-frontend-admin.mdc)

## Frontend-POS (FE) Conventions
[`.cursor/rules/102-frontend-pos.mdc`](.cursor/rules/102-frontend-pos.mdc)

## Quick Reference
[`.cursor/rules/200-workflow.mdc`](.cursor/rules/200-workflow.mdc)

## Validation Commands
[`.cursor/rules/105-testing.mdc`](.cursor/rules/105-testing.mdc)

## Development Workflow
[`.cursor/rules/200-workflow.mdc`](.cursor/rules/200-workflow.mdc) (local setup) and [`.cursor/rules/201-deploy.mdc`](.cursor/rules/201-deploy.mdc) (environment variables)
