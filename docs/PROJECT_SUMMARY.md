# Project Summary

## Product identity

Regkasse is a multi-tenant POS platform for Austrian cash registers (RKSV). It is not a public marketplace site.

It consists of:

- POS client (`frontend/`, Expo SDK 58)
- Admin console (`frontend-admin/`, Next.js)
- Tenant storefronts (`frontend-sites/`)
- Marketing site (`frontend-marketing/`)
- Backend API and domain services (`backend/`)

## Applications

### backend

- **Purpose:** central API and domain logic.
- **Main stack:** ASP.NET Core 10, EF Core, PostgreSQL, JWT/Identity, permission-based authorization.
- **Main responsibility:** auth/session, business/domain rules, persistence, fiscal/RKSV/TSE/FinanzOnline behavior, reporting, API contract surface.

### frontend (POS)

- **Purpose:** operator-facing POS app (Android, iOS, and web). UI copy is German (de-DE).
- **Main stack:** Expo SDK 58, React Native 0.88.1, React 19.3.0.
- **Main responsibility:** table/cart/payment execution, receipt-facing POS flows, stable consumption of POS API boundaries.
- **Cashier UI:** split payment, barcode scan when `barcodeScan` is on, charts, offline indicator, table merge/move/split, toast notifications, and light/dark/system theme.

### frontend-admin

- **Purpose:** web backoffice/admin console.
- **Main stack:** Next.js App Router, Ant Design, TanStack Query, Orval-generated client.
- **Main responsibility:** catalog/inventory/users/roles/reporting operations, RKSV/FinanzOnline operational support surfaces.

### frontend-sites

- **Purpose:** shared tenant storefronts and online-order intake. Not fiscal POS.

## Core workflows

- login/session lifecycle
- table/cart/modifier flow
- payment execution
- receipt creation and fiscal signing
- invoice/receipt read-only and investigation surfaces
- daily/period closing
- admin catalog/inventory/users/reporting operations
- RKSV/TSE/FinanzOnline operational monitoring and reconciliation flows
- backup/restore/DR surfaces (where documented)

## Technical stack

- **Backend:** ASP.NET Core 10, EF Core, PostgreSQL, JWT/Identity, permission-based authorization
- **POS:** Expo SDK 58 / React Native 0.88.1
- **Admin / Sites / Marketing:** Next.js 16, React 19.3
- **Admin UI:** Ant Design 6, TanStack Query, Orval

Exact pins: [`AGENTS.md`](../AGENTS.md) § Stack pins.

## API boundary rules

- POS client uses `/api/pos/*` (plus `/api/Auth/*` and `/api/Receipts/*`).
- Admin client uses `/api/admin/*`.
- Shared auth endpoints may exist where already established.
- Legacy aliases `/api/Payment`, `/api/Cart`, and `/api/Product` were removed. Do not reintroduce them.

## High-risk areas

- payment
- receipt
- fiscal/RKSV/TSE/FinanzOnline
- daily closing
- auth/RBAC
- offline replay
- OpenAPI/Orval contract
- backup/restore
- tenant isolation

## Canonical documentation map

- [`README.md`](README.md) — docs index
- [`AI_CONTEXT.md`](AI_CONTEXT.md) — one-page start
- [`PROJECT_COMPREHENSIVE_DOCUMENTATION.md`](PROJECT_COMPREHENSIVE_DOCUMENTATION.md) — broader system map
- [`../AGENTS.md`](../AGENTS.md) — agent rules index
- [`../REGKASSE_AI_ONBOARDING.md`](../REGKASSE_AI_ONBOARDING.md) — project brief
- [`../ai/`](../ai/README.md) — domain contracts
- [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) — single POS UI hosts
- [`TENANT_UI_CONFIG.md`](TENANT_UI_CONFIG.md) — per-tenant cashier UI
- [`RESPONSIVE_TESTING.md`](RESPONSIVE_TESTING.md) — POS layout checks
- `frontend-admin/docs/FINANZONLINE_ADMIN_SOURCE_OF_TRUTH.md`
- `frontend-admin/docs/rksv-truth-matrix.md`
- `frontend-admin/docs/CONTRACT_TRUTH_SURFACES.md`
- `frontend-admin/docs/archive/`
- `frontend/archive/`

## Development guardrails

- Make small, reversible changes.
- Preserve API contracts and boundary intent.
- Do not casually change fiscal/payment/auth behavior.
- Use separate context/chat and explicit risk notes for high-risk work.
- Preserve generated client workflow (OpenAPI → Orval).
- Prefer canonical API boundaries over legacy aliases.
- Cross-tenant access returns HTTP 404, not 403.

## Current documentation status

- Script delivery announcements and summaries live under [`_archive/`](_archive/README.md).
- Remaining human-review docs:
  - `frontend-admin/docs/OPERATOR_COPY_AND_RUNTIME_I18N.md`
  - `frontend-admin/docs/RKSV_TRUTH_SURFACES_QA_CHECKLIST.md`
  - `frontend-admin/src/features/users/README_TESTS.md`
