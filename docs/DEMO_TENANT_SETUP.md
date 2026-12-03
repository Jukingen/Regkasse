# Demo tenant setup (Development / Staging)

> **Audience:** developers and QA preparing a realistic mandant for UI and flow tests.  
> **Environments:** Development (`releaseStage=dev`) and Staging / Demo & QA (`releaseStage=staging`) only.  
> **Do not** run against Production or Canary.

Related: [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) (wizard `seedDemo`), [`scripts/seed-test-data.mjs`](../scripts/seed-test-data.mjs) (generic bulk sales), vertical EF seeds in `backend/Data/Seed/`.

---

## What already exists (do not duplicate)

| Source | What it creates | Notes |
|--------|-----------------|-------|
| `DevTenantSeeder` + `TenantDemoSeeder` (startup, Development only) | Per-vertical catalog (~4 products, ~2 customers), closed register, profile extras | **Never** writes payments, receipts, TSE signatures, vouchers, or online orders |
| `DemoTenantRichCustomerCatalog` (gastronomy / gastronomy-tables) | **25** German customers (`DEMO-CUST-01`…`25`) with email, phone, address | Idempotent by customer number |
| `backend/Data/demo-products.json` via `IDemoProductImportService` | **~178** products across **16** categories (Salate, Pizza, Pasta, Desserts, drinks, …) | FA: import UI; API: `POST /api/admin/products/demo/import` |
| `TableController` | Tables **1–10** in memory | No DB table catalog; POS also hardcodes 1–10 |
| Wizard **Demo-Mandant anlegen** (`seedDemo: true`) | One vertical profile via `ITenantDemoSeeder` | Still no fiscal sales; restaurant menu import is separate (`ImportDemoMenu`) |
| `scripts/seed-test-data.mjs` | Generic `seed Produkt N` catalog + many sales | Prefer `seed:demo-tenant` for gastronomy demos |

Baseline after a normal Development API start on slug `dev` (gastronomy-tables): a few vertical products, rich customers after this change, tables 1–10 available in POS, **no** completed sales until you run the HTTP seed below.

---

## Demo logins (Development)

| Surface | Username | Password | Notes |
|---------|----------|----------|-------|
| FA / POS Mandanten-Admin | `admin1` | `DevCashier1!` | Role `Manager` on slug `dev`. Synced by `DevTenantSeeder` on API startup. |
| POS cashier | `cashier1` | `DevCashier1!` | Primary cashier on `dev`. |
| Kitchen | `chef1` | `DevCashier1!` | Kitchen display user. |
| Super Admin | `admin@admin.com` | `Admin123!` | Platform operator. |
| Legacy email admin (seed) | `admin@dev.regkasse.at` | `DemoTenant1!` | `DemoTenantAdminSeed`. Prefer `admin1` / `DevCashier1!` after align. |

If an existing local DB still rejects `DevCashier1!`:

```bash
npm run reset:demo-passwords
```

### Soft TSE (local Development)

Local `backend/appsettings.Development.json` (gitignored) should match Soft TSE. Example: `backend/appsettings.Development.example.json`.

| Key | Soft TSE value | Notes |
|-----|----------------|-------|
| `RKSV:Mode` | `Demo` | There is **no** `Development` value for `RKSV:Mode`. |
| `RKSV:TseMode` | `Simulation` | `Real` disables Development TSE health bypass. |
| `Tse:Mode` | `Fake` | Soft signer path. |
| `Tse:TseMode` | `Demo` | |
| `Tse:SoftTseEnabled` | `true` | |
| `Tse:Provider` | `fake` | |

Clear a persisted DB overlay (`Production`/`Real`) via FA `/admin/rksv/config` or `POST /api/admin/rksv/config`.

---

## How to run

1. Start the API in Development (or Staging Demo & QA), for example:

```bash
npm run dev:backend
# or: npm run dev
```

2. From the repository root:

```bash
npm run seed:demo-tenant
```

Defaults:

| Env | Default |
|-----|---------|
| `SEED_API_URL` | `http://localhost:5184` |
| `SEED_TENANT_SLUG` | `dev` (`X-Tenant-Id`, Development only) |
| `SEED_ADMIN_EMAIL` | `admin1` |
| `SEED_ADMIN_PASSWORD` | `DevCashier1!` |
| `SEED_SALES_COUNT` | `15` |
| `SEED_VOUCHER_COUNT` | `4` |
| `SEED_ONLINE_ORDER_COUNT` | `3` |
| `SEED_TABLE_COUNT` | `6` (opens POS carts on tables 1…N) |

Examples:

```bash
# Dry run (still needs a reachable API for health + login)
SEED_DRY_RUN=1 npm run seed:demo-tenant

# Skip fiscal sales
SEED_SKIP_SALES=1 npm run seed:demo-tenant

# Another Development tenant slug
SEED_TENANT_SLUG=dev-gastronomy-tables npm run seed:demo-tenant
```

### Safety guard

The script calls `GET /api/health/ready` and continues only when `releaseStage` is `dev` or `staging`.  
`production` and `canary` are refused. Override only on a local throwaway API with `SEED_FORCE=1` (never against real Production data).

---

## What the script creates

| Step | Mechanism | Idempotency |
|------|-----------|-------------|
| Customers | `POST/PUT /api/Customer` for `DEMO-CUST-*` | Skip or refresh blank contact fields |
| Products | `POST /api/admin/products/demo/import` (`overwriteExisting: false`) | Existing names/categories skipped by import service |
| Tables | `GET /api/pos/cart/current?tableNumber=` for 1…N | Opens/returns active cart; catalog itself is in-memory 1–10 |
| Register | Startbeleg (if needed) + open register | `409` tolerated |
| Sales / receipts / QR | `POST /api/pos/payment` (real payment contract) | Stable `idempotencyKey` `demo-tenant-{slug}-sale-{n}` |
| Vouchers | `POST /api/vouchers/issue` | Issues only until list count ≥ target |
| Online orders | `POST /api/public/online-orders` | Issues only until list count ≥ target; may fail outside working hours |

Sales go through the normal POS payment path so Development soft-TSE can produce receipts and QR codes. The EF demo seeders intentionally **do not** insert fiscal rows.

---

## Reset demo data

There is no dedicated “unseed” API. Options, from lightest to heaviest:

1. **Re-run the script** — customers and product import stay idempotent; sales with the same idempotency keys are skipped (`409`).
2. **Customers only** — delete rows with `customer_number` like `DEMO-CUST-%` in the local DB (tenant-scoped), then re-run.
3. **Catalog** — FA demo import with overwrite, or delete imported categories/products for that tenant in Development.
4. **Full local reset** — drop/recreate the Development database and restart the API so `DevTenantSeeder` runs again, then `npm run seed:demo-tenant`.

Do **not** run destructive SQL against Staging shared databases without an explicit ops plan. Never against Production.

---

## Related commands

```bash
# Generic bulk products/users/sales (different catalog prefix)
npm run seed:test-data

# Focused demo tenant (this doc)
npm run seed:demo-tenant

# Extra dishes, customers, receipts, vouchers, and inbox orders on slug dev
npm run seed:demo-polished

# Re-sync admin1/cashier1/… passwords to DevCashier1!
npm run reset:demo-passwords
```
