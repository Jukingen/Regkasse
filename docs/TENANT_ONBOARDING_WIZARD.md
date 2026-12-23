# Tenant onboarding wizard

Super Admin POS-ready setup for one mandant. The wizard creates the tenant and Manager, then walks company data, vertical profile, cashier, and Startbeleg so the first POS login can sell.

**Related:** [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md) (first login, POS setup, first sale) · [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md) · [`COUNTRIES.md`](COUNTRIES.md) · [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md) (Startbeleg on POS uses the tenant PIN)

**Last updated:** 2026-12-23

The older two-step create form (`CreateTenantWizard`: country → tenant form) remains at `/admin/tenants/create`. This document covers the POS-ready wizard (`TenantOnboardingWizard`).

---

## FA pages

| Route | Use |
|-------|-----|
| `/admin/tenants/create/wizard` | Start a new mandant |
| `/admin/tenants/{tenantId}/onboarding` | Resume after create, or continue an existing mandant |

Access: Super Admin / `system.critical`. Other roles see the FA access-denied alert.

UI: `frontend-admin/src/features/super-admin/components/TenantOnboardingWizard/`. After the tenant exists, Back from company stays on company (country and tenant steps are not reopened).

---

## Seven setup steps

The Steps control also shows a **Summary** screen after step 7.

| Step | Id | What happens |
|------|----|----------------|
| 1 | `country` | Country and VAT regime (`GET /api/admin/countries`) |
| 2 | `tenant` | Name, slug, email, optional trial license and demo products. Creates the mandant, Manager, and default cash register. One-time admin password is shown and kept in `sessionStorage` for the summary |
| 3 | `company` | Company name, address, tax number, optional VAT ID and receipt thank-you message |
| 4 | `vertical` | Vertical profile. Draft default `gastronomy` |
| 5 | `cashier` | Create a Cashier (the Manager cannot sign in to POS) and assign the default register |
| 6 | `startbeleg` | Austria: create the Startbeleg, then open the register with the opening balance. Other countries skip Startbeleg (`rksvRequired` false) and still open the register |
| 7 | `optional` | POS UI (Storno, Gutschein, cart left/right), optional Fiskaly API key / secret / SCU, optional FinanzOnline username / password. **Skip** goes to summary without saving |

Finish on the summary screen opens `/admin/tenants/{tenantId}` and clears the stored one-time passwords.

Default POS PIN after create is `1034` until the Manager changes it. See [`POS_PIN_OVERRIDE.md`](POS_PIN_OVERRIDE.md).

---

## API

Tenant create uses the existing Super Admin API:

| Call | Purpose |
|------|---------|
| `POST /api/admin/tenants` | Create mandant + Manager + default register |
| `POST /api/admin/tenants/{tenantId}/users` | Create the Cashier |
| `PUT /api/admin/tenants/{tenantId}/vertical-profile` | Set the vertical profile |

POS-ready setup binds the route `tenantId` onto the ambient tenant accessor. Ambient JWT tenant is not required. Cross-tenant misses return HTTP 404.

| Call | Purpose |
|------|---------|
| `GET /api/admin/tenants/{tenantId}/onboarding-setup` | Status: company, vertical, cashiers, register, Startbeleg, `rksvRequired` |
| `GET` / `PUT /api/admin/tenants/{tenantId}/company-settings` | Company and optional FinanzOnline credentials |
| `GET` / `POST /api/admin/tenants/{tenantId}/receipt-settings` | Receipt thank-you message |
| `POST /api/admin/tenants/{tenantId}/cash-registers/{registerId}/assign` | Assign the cashier |
| `POST /api/admin/tenants/{tenantId}/rksv/startbeleg` | Create Startbeleg via `IRksvSpecialReceiptService` (no new signing path) |
| `POST /api/admin/tenants/{tenantId}/cash-registers/{registerId}/open` | Open the register. AT returns `STARTBELEG_REQUIRED` if Startbeleg is missing |
| `GET` / `PUT /api/admin/tenants/{tenantId}/pos-ui` | Optional Storno, Gutschein, cart position |
| `GET` / `PUT /api/admin/tenants/{tenantId}/fiskaly-credentials` | Optional per-tenant Fiskaly BYOK |

Controller: `backend/Controllers/AdminTenantOnboardingSetupController.cs`. Service: `TenantOnboardingSetupService`.

---

## Tests

```bash
cd frontend-admin && npx vitest run src/features/super-admin/components/__tests__/tenantOnboardingWizard.test.tsx
dotnet test backend/KasseAPI_Final.sln --filter "FullyQualifiedName~TenantOnboardingSetup"
```
