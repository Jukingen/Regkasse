# AI context

One-page start for a new chat. Canonical rules stay in `AGENTS.md` and `.cursor/rules/`.

**Last updated:** 2026-12-21

## What this project is

Regkasse is a multi-tenant SaaS point-of-sale system for Austria. The production fiscal path is RKSV (TSE, signature chain, DEP), and the product covers 11 verticals.

## Stack at a glance

.NET 10 / EF Core 10.0.14. Expo SDK 58 (`expo` `^58.0.0`, lockfile 58.0.26, React Native 0.88.1, React 19.3.0) for the POS. Next.js 16.4.6 and Ant Design 6 for FA, Sites, and Marketing. Node 22+ (CI runs 22). Exact pins: `AGENTS.md` § Stack pins.

## Repo layout

- `backend/` — ASP.NET Core API, fiscal/TSE/RKSV, EF Core, PostgreSQL
- `frontend/` — Expo POS; UI text is German (de-DE)
- `frontend-admin/` — Next.js admin (FA); i18n de/en/tr
- `frontend-sites/` — Next.js tenant storefronts
- `frontend-marketing/` — marketing site; SEO and de/en/tr
- `localization/` — shared i18n tooling

## Canonical rules

- Fiscal path (TSE/RKSV/DEP) is high-risk; never touch it unless asked.
- Cross-tenant access returns HTTP 404, not 403.
- Migrations are additive only. Do not edit a committed migration.
- POS UI is German; FA is i18n (de/en/tr).
- No direct push to `main`; branch protection is active.

## Where to read more

- `AGENTS.md` — GitHub-visible index of the rules
- `.cursor/rules/*.mdc` — modular Cursor rules (`000-core.mdc` always applies)
- `docs/` — human documentation
- `ai/` — domain contracts and guardrails
- RKSV outage mode (3 phases): unsigned outage receipts, Sammelbeleg on recovery, and manual paper-receipt re-entry. Guide: `docs/RKSV_OUTAGE_MODE.md`.
- Cutover checklist: `docs/PRODUCTION_CUTOVER.md`.
- Tenant cashier UI (Storno, Gutschein, cart side): `docs/TENANT_UI_CONFIG.md`.
- POS responsive layout / touch targets / layout E2E: `docs/RESPONSIVE_TESTING.md`.
- POS cashier UI: split payment, barcode scan (`barcodeScan`), charts, offline indicator, table merge/move/split, toast notifications, and light/dark/system theme.

## Recent milestones

- RKSV outage mode (3 phases). Phase 1 stores unsigned receipts while the signature device is down (`Sicherheitseinrichtung ausgefallen`). Phase 2 signs one Sammelbeleg on Wiederinbetriebnahme. Phase 3 re-enters paper receipts with `POST /api/pos/manual-sale` after a total POS failure. Guide: `docs/RKSV_OUTAGE_MODE.md`.
- POS responsive go-live polish: cashier FavoritesBar cards use `minHeight: 44`; Playwright covers phone portrait/landscape stack, tablet cart left/right, and a 50-table strip + range counter (`frontend/tests/e2e/pos-responsive-layout.spec.ts`). Manual iOS PaymentModal keyboard steps are in `docs/RESPONSIVE_TESTING.md`.
- Tenant cashier UI (Storno, Gutschein, cart side) is stored on `tenant_vertical_overrides.overrides_json`. FA `/settings/pos-layout` (`settings.view` read, `pos.ui.manage` write). POS reads `GET /api/pos/vertical-profile`. A false flag returns HTTP 400 `FEATURE_DISABLED`. Guide: `docs/TENANT_UI_CONFIG.md`.
- Sales and accounting reports are display and export only, not RKSV receipts. FA `/reporting/sales-detailed` (`report.view`) rolls sales up by product, category, or Vienna day. CSV/XLSX export and the BMD/RZL booking CSV (`report.export`) are documented in `docs/SALES_REPORTS.md` and `docs/ACCOUNTING_EXPORT.md`. POS Tagesumsatz is `GET /api/pos/reports/tagesumsatz`.
- Local customer demo for slug `dev`: `npm run seed:demo-polished`. Logins and a five-minute flow are in `docs/DEMO_GUIDE.md`.
- POS web shortcuts are F1–F7, Esc, and `?` (`frontend/utils/posKeyboardShortcuts.ts`). List screens use `PosListSkeleton` while the first page loads. Adding a cart line is optimistic and rolls back when `POST /api/pos/cart/add-item` fails.
- Fiskaly SIGN AT is per tenant (`tenant_fiskaly_credentials`). Mandanten-Admin enters API key, secret, and SCU on FA `/settings`. Production does not use one shared host key. See `docs/FISKALY_PRODUCTION_CUTOVER.md`.
- Marketplace intake is implemented for Wolt (OAuth), Foodora (`client_credentials`), and Lieferando (JET Connect). Tables: `online_order_integration_providers`, `online_order_integration_tenant_credentials`. FA: `/admin/online-order-integrations`. See `docs/ONLINE_ORDER_INTEGRATIONS.md`.
- GDPR purge anonymizes non-fiscal PII and keeps payment/invoice amounts, TSE signatures, and the RKSV issuer snapshot (company name, address, Steuernummer) on payments (`DataDeletionService` / `TenantPiiPurge`).
- Audit log search is PostgreSQL full-text (`SearchVector`, `PlainToTsQuery`) over action, entity type, description, and actor email. Export: `GET /api/admin/audit-logs/export?format=csv|xlsx` (`audit.view`, same filters as the list, capped at 100,000 rows → HTTP 400 `EXPORT_TOO_LARGE`). FA: activity log export.
- `PaymentService` was split into focused services (5,487 → 1,271 lines in `PaymentService.cs`, plus two `CreatePaymentCore` partials). The refactor was meant to preserve behavior, with golden-master tests added first. The sale order is sale gate → fiscal transaction → settlement → post-commit. Extracted units, all in `backend/Services/`:
  1. `PaymentQueryService` — reads
  2. `PaymentReceiptReadService` — receipt reads (reprint creates no fiscal document)
  3. `PaymentFinanzOnlineSubmissionService` — FinanzOnline submit, after commit
  4. `PaymentOfflineIntentService` — offline intents
  5. `PaymentBenefitService` — benefits
  6. `PaymentVoucherLedgerService` — voucher ledger writes
  7. `PaymentSaleGateService` — checks before the fiscal transaction
  8. `PaymentSettlementService` — settlement inside the open transaction
  9. `PaymentDocumentPersistenceService` — fiscal document staging
  10. `PaymentPostCommitService` — post-commit audit and dispatch
  11. `PaymentCommitFailureHandler` — commit failure handling
  12. `PaymentCommitFailureMapper` — pure static failure mapping (not in DI)
  13. `PaymentStornoRefundGate` — storno/refund admission
  14. `PaymentStornoService` — fiscal storno
  15. `PaymentRefundService` — partial refund
- Public customer dashboard requires the full phone number and an order number.
- Demo tenant seed expanded (46 products, 22 customers, vertical-specific rows).
- Marketing site at `frontend-marketing` with SEO and de/en/tr.
- Monitoring: Sentry, uptime, Slack alerts, `/admin/monitoring`.
- ImageSharp replaced by SkiaSharp (MIT).
- Dependabot guard and branch protection are active.
- Expo SDK 58 upgrade (PR #256) and Next.js 16.4.6 (security bump). `npm audit` on the SDK 58 lockfile reports 0 high and 26 moderate (checked 2026-11-27). Accepted dev-time risk, see `docs/SECURITY_ADVISORIES.md`. Do not run `npm audit fix --force`.
- Load test: production target is 50-200 cashiers. 100 cashiers pass the 3 s lab budget, 200 do not, 500 is a stress test. See `docs/LOAD_TEST_FINDINGS.md`.

## High-risk do-not

- Never bypass branch protection.
- Never edit committed migrations.
- Never log raw voucher codes or TSE secrets.
- Never use `--admin` merge.
