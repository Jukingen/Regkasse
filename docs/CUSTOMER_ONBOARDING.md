# Customer Onboarding Process

> **Audience:** Super Admin operators, support, Mandanten-Admins, FA maintainers.  
> **UI language (operators):** German (de-AT). **Technical/API:** English.  
> **Related:** [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md), [`TENANT_ONBOARDING_WIZARD.md`](TENANT_ONBOARDING_WIZARD.md), [`COUNTRIES.md`](COUNTRIES.md), [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md), [`MULTI_TENANT.md`](MULTI_TENANT.md), [`LICENSE_SYSTEM.md`](LICENSE_SYSTEM.md), [`EMAIL_CONFIGURATION.md`](EMAIL_CONFIGURATION.md), [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md).

End-to-end guide from **Super Admin tenant creation** through **Mandanten-Admin first login**, **POS setup**, and **first sale**.

---

## Process flow (overview)

```text
SuperAdmin → Mandant anlegen (wizard) → Credentials handoff
         → Mandanten-Admin first login (password change)
         → POS setup (shared POS UI)
         → First sale / Testverkauf
```

```mermaid
flowchart LR
    SA[Super Admin<br/>CreateTenantWizard] --> PROV[Provision<br/>tenant + admin + Kasse]
    PROV --> HAND[Credentials<br/>UI + optional email]
    HAND --> LOGIN[Mandanten-Admin<br/>first login]
    LOGIN --> PWD[Force password change]
    PWD --> POS[POS setup<br/>pos.regkasse.at]
    POS --> SALE[First sale]
```

| Phase | Actor | Where |
|-------|--------|--------|
| Create tenant | Super Admin | `admin.regkasse.at` → `/admin/tenants` or `/admin/tenants/create` |
| Receive credentials | Customer / operator handoff | Welcome email and/or FA result screen |
| First login | Mandanten-Admin (`Manager`) | Admin FA session (tenant-scoped JWT) |
| POS setup | Mandanten-Admin / Kassierer | Shared POS: `https://pos.regkasse.at` |
| First sale | Kassierer / Mandanten-Admin | POS → payment → TSE receipt |

---

## Step 1: Super Admin creates tenant

### Entry

1. Login as **SuperAdmin** on `https://admin.regkasse.at`
2. Open **Mandanten** → `/admin/tenants`
3. Click **Mandant anlegen** → navigates to `/admin/tenants/create`
4. Complete the **two-step** `CreateTenantWizard` (country → tenant form)
5. Wait for processing → copy credentials from the result screen

**UI:** `frontend-admin/src/features/super-admin/components/CreateTenantWizard/`  
**API:** `POST /api/admin/tenants` (Super Admin JWT)  
**Backend:** `TenantOnboardingService.CreateAsync` → DB transaction + `TenantProvisioningService`

### Wizard steps

Live UI: `CreateTenantWizard.tsx` — phases `country` → `form` → processing → success. The archived 5-screen flow under `CreateTenantWizard.multistep/` is **not** live.

| Step | UI | What is collected |
|------|-----|-------------------|
| **1. Country** | `CreateTenantCountryStep` | ISO country (AT / DE / CH from `GET /api/admin/countries`) and compatible `vatRegime`. Non-AT banner: RKSV/TSE is not enabled. Defaults AT / `AT_RKSV_STANDARD`. `EU_DEFAULT` is omitted. |
| **2. Tenant form** | `TenantFormFields` | Company name, slug (live availability), contact email, optional phone/address, Mandanten-Admin credentials, register / license / trial / demo-product toggles |
| **Processing** | `CreateTenantProcessingView` | Animated provisioning (company → slug → admin → license → register → products → credentials) |
| **Result** | `OnboardingSuccessModal` | One-time password, login URL, copy / handoff actions |

**API:** `POST /api/admin/tenants` includes `country` and `vatRegime`. See [`COUNTRIES.md`](COUNTRIES.md) §5.

**Country after create:** Super Admin tenant overview shows the Country & Fiscal Regime card (`PATCH /api/admin/tenants/{id}/country`). Historical invoices keep `CountryCodeAtIssue` — [`COUNTRIES.md`](COUNTRIES.md) §15.

**Rollback:** If provisioning fails after the tenant row is inserted, the transaction is rolled back (no partial customer). UI: `OnboardingErrorModal` with German rollback note.

### Demo-Mandant anlegen

Super Admin operators who need a customer demo do not fill the catalog by hand. **Demo-Mandant anlegen** sits next to **Mandant anlegen** on `/admin/tenants` and is shown only when the signed-in user has `system.critical`.

The button opens the same `CreateTenantWizard` with:

- Country **AT**
- Trial **14 days** (editable)
- Name `Demo YYYY-MM-DD` and slug `demo-YYYYMMDDHHmm` (both editable)
- Hidden `seedDemo: true` on submit
- Restaurant demo-menu import is not applied. The server also skips the three generic provisioning products, so the catalog is the vertical seed only

After the tenant row exists, `POST /api/admin/tenants` calls `ITenantDemoSeeder` for that tenant. The tenant then has **46 products** (4 per vertical profile, plus `iPhone 15` and `Haarschnitt Damen`), **22 customers** (2 per profile), and one open **KASSE-001**. The success modal shows the tenant name, the one-time admin username, email, and password, and the line `46 Produkte, 22 Kunden, KASSE-001 ist geöffnet. Demo bereit.`

`seedDemo` defaults to false. A regular **Mandant anlegen** does not seed this catalog. A caller who is not Super Admin and sends `seedDemo: true` receives **HTTP 403** before the tenant is created. The seed writes audit event `TenantDemoSeeded` (152) with tenant id, added counts, and cash register id. It does not write receipts, TSE signatures, or payments.

### From a demo request to a demo tenant

1. Super Admin opens `/admin/demo-requests` and reads the inbound request (name, email, company, industry, status).
2. On `/admin/tenants`, Super Admin clicks **Demo-Mandant anlegen**. The industry on the request is the branch to show the customer; the seed still loads all 11 vertical profiles, including that one.
3. Follow the demo flow: Austria, 14-day trial, then the success line `46 Produkte, 22 Kunden, KASSE-001 ist geöffnet. Demo bereit.`

The demo tenant has one open cash register (`KASSE-001`), four catalog products per profile, two customers per profile, and vertical-specific rows:

| Profile | Demo rows |
|---------|-----------|
| `beherbergung` | Rooms `101` (Deluxe, Occupied, folio with one charge `Frühstück`), `102` (Standard, Available), `103` (Standard, Cleaning). Folio balance equals the sum of its items. |
| `ticket-sales` | Event `Konzert A` (starts in 7 days, venue Wiener Konzerthaus), 20 seats (rows A–B × 10, 2 VIP), prices standard €49 and VIP €89. |
| `handy-shop` | Product `iPhone 15` (`is_ticket=false`, `imei_tracked=true`) and 3 IMEIs in stock. |
| `vet` | First customer `clinical_data`: species Hund, breed Labrador, birth date 2020-05-15, vaccines Tollwut and Parvovirose. |
| `doctor` | First customer `clinical_data`: allergy Penicillin, chronic condition Diabetes Typ 2. |
| `hair-salon` | Product `Haarschnitt Damen` (`duration_minutes=60`) and two `Waiter` users with `MustChangePasswordOnNextLogin`. |
| `gastronomy-tables` | No dining-table entity exists (`table_orders` stores orders), so no table rows are added. |
| `taxi` | Catalog product `Stadtfahrt` price €25.00. |
| `mobile-services` | First customer `address_data`: Hauptstraße 1, 1010 Wien. |
| `gastronomy`, `retail` | Catalog products and customers only. |

Clinical and address values use the existing JSON columns (`clinical_data`, `address_data`). Vaccine, allergy, and condition values are stored in those string fields. The seed does not write receipts, TSE signatures, or payments. A failed profile rolls the seed back and writes audit `TenantDemoSeedPartial` (153) with tenant id and the failed profile. Tenant creation still succeeds.

The marketing site at `https://regkasse.at` links to the demo form. That form posts to `POST /api/public/demo-requests`. The write is not a tenant and does not touch receipts, TSE, or payments.

### Slug check

- Live: `GET /api/admin/tenants/slug-availability?slug={slug}`
- Conflict suggestions: `GET /api/admin/tenants/slug-suggestions?name=…&slug=…`
- Reserved: `admin`, `www`, `api`, `pos`, …

---

## Step 2: Tenant receives credentials

After success, Super Admin (or SMTP) delivers:

| Item | Source |
|------|--------|
| **Admin email** | Wizard Step 2 / `provisioning.adminEmail` |
| **Temporary password** | Shown **once** on Step 5 (and in welcome email if SMTP works) |
| **Portal / handoff URL** | Prefer `https://admin.regkasse.at` (shared FA). FA helper `buildTenantPortalUrl` may still emit `https://{slug}.regkasse.at` — align with [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) when retiring slug hosts |
| **Force password change** | `MustChangePasswordOnNextLogin = true` |

### Welcome email (SMTP)

**Service:** `WelcomeEmailService`  
**Trigger:** After successful commit (outside the DB transaction). Email failure does **not** undo the tenant.

| SMTP configured | Result |
|-----------------|--------|
| Yes | Email to contact/admin with URL, email, temporary password, first steps (DE) |
| No / send failed | Onboarding still succeeds; audit `TENANT_ONBOARDING_WELCOME_EMAIL` = Warning; Super Admin must copy credentials from Step 5 |

---

## Step 3: Mandanten-Admin first login

```text
1. Open admin / portal URL from handoff (or https://admin.regkasse.at)
2. Sign in with admin email + temporary password
3. System forces password change (MustChangePasswordOnNextLogin)
4. Land on FA dashboard (tenant-scoped JWT)
5. Check registers under Kassen / tenant overview
6. Optionally open POS for first sale (next step)
```

### Checklist (operator → customer)

- [ ] Customer can open the login URL
- [ ] Temporary password works exactly once for first login
- [ ] Password change succeeds (min length / complexity per Identity policy)
- [ ] Dashboard loads without cross-tenant errors
- [ ] License status looks valid (30/90/365 days as created)
- [ ] Cash register `KASSE-001` (or custom number) is visible

**Role:** Backend role string remains `Manager`; UI label **Mandanten-Admin**.

---

## Step 4: POS setup

Production uses a **single shared POS UI** (not a per-tenant POS host). See [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md).

| Surface | Production URL |
|---------|----------------|
| POS | `https://pos.regkasse.at` |
| Admin FA | `https://admin.regkasse.at` |
| API | `https://api.regkasse.at` |

```text
1. Open https://pos.regkasse.at (or mobile POS app pointing at production API)
2. Create a Cashier (or Kitchen) user — Manager cannot sign in to POS
3. Assign KASSE-001 to that cashier (FA → Kassen). Unassigned registers stay out of the POS picker (emptyReason=none_assigned)
4. Login at POS with the cashier credentials
5. Tenant is resolved from JWT tenant_id after login (not from Host slug)
6. Select cash register KASSE-001 / Hauptkasse
7. Create the Startbeleg (POS PIN default 1034 until changed), then open the register / shift
8. Confirm TSE / NTP health as required by fiscal rules
9. Start selling (Testverkauf recommended first)
```

### Development tips

- POS: `http://localhost:8081` with `EXPO_PUBLIC_DEV_TENANT_ID` / DevTenantSwitcher
- API: `http://localhost:5184` with `X-Tenant-Id: {slug}` or `?tenant={slug}` (Development only)

---

## Step 5: First sale (Testverkauf)

Recommended first-day path for the customer:

1. Ensure register is selected and TSE is healthy
2. Add a **demo product** (provisioned on create) to the cart
3. Complete payment → fiscal receipt with TSE signature
4. Verify receipt in FA (reports / payments) if needed
5. Optionally configure printer, additional users, and real product catalog

Do **not** treat demo products as production assortment — replace or deactivate after go-live.

---

## Auto-provisioned assets

Executed inside **one database transaction** (`TenantOnboardingService`); failure → **rollback**.

| Asset | Default | Notes |
|-------|---------|--------|
| Tenant row | `status=active`, `isActive=true` | Slug unique |
| Cash register | `KASSE-001`, *Hauptkasse*, `Closed`, unassigned | Optional custom number from wizard. Assign the register to a Cashier before POS can list or open it |
| **TSE device** | Soft/Fake or Device row bound to register (`KassenId`) | Via `ITseProvisioningService`; skipped when `TseMode=Off`. Signature chain row initialized. Active vendor from `Tse:Provider` (`fiskaly` supported; `epson`/`swissbit` stubs). **Startbeleg is not auto-created** — create via RKSV after go-live readiness |
| **TSE DR backup** | Optional Super Admin snapshot | `ITseBackupService` → encrypted `tse_backups` (devices + `signature_chain_state` + BelegNr sequences). **No vendor private keys.** FA: `/admin/tse-management` |
| Category / products | *Allgemein* + 3 demo SKUs, or full demo menu | `importDemoMenu` |
| Admin user | `Manager`, **owner** membership | Password change forced. Employee number is unique per tenant (`A` + tenant hex), not the shared `ADMIN001` |
| License | 30 / 90 / 365 days from start date | `licenseValidUntilUtc` |

Response `provisioning` (one-time): `adminEmail`, `generatedPassword`, `cashRegisterId`, `cashRegisterNumber`, `productIds[]`, `trialLicenseValidUntilUtc`, `welcomeEmailSent`, `forcePasswordChangeOnNextLogin`, optional `tseDeviceId` / `tseProvisioned`.

### TSE provisioning flow (actual)

```mermaid
flowchart TB
    START([New Tenant Created]) --> STEP1[Create Tenant Record]
    STEP1 --> STEP2[Create Cash Register]
    STEP2 --> STEP3{TseMode / Provider}
    STEP3 -->|Off| SKIP[Skip TSE]
    STEP3 -->|Demo / Fake| SOFT[Provision Soft/Fake device]
    STEP3 -->|Device + fiskaly| FISK[Provision fiskaly device row]
    STEP3 -->|epson / swissbit| STUB[Pending stub device]
    SOFT --> CHAIN[Initialize SignatureChainState]
    FISK --> CHAIN
    STUB --> CHAIN
    CHAIN --> READY([Ready for operator Startbeleg])
    SKIP --> END([Tenant Ready])
    READY --> END
```

Startbeleg is **not** auto-created during onboarding (FON / fiscal risk). Create it via RKSV special-receipt APIs after go-live readiness.

---

## Troubleshooting

| Symptom | Likely cause | What to do |
|---------|--------------|------------|
| **Slug bereits vergeben** / `slug_taken` | Slug already used | Pick a suggestion from error modal or change slug; live check on Step 1 |
| **Admin-E-Mail bereits vergeben** / `admin_email_taken` | Identity user email collision | Use another admin email |
| **Password too short** | Manual password &lt; 8 chars | Wizard Step 2 validation; server also rejects |
| **Create fails mid-progress** | Provisioning error | Transaction rollback; fix cause and retry — no partial tenant in production DB |
| **No welcome email** | SMTP missing/misconfigured | Copy credentials from Step 5; fix `Email:Smtp` (see [`EMAIL_CONFIGURATION.md`](EMAIL_CONFIGURATION.md)) |
| **Customer cannot login** | Wrong host, typo, or suspended tenant | Confirm URL, email, password; check tenant status on `/admin/tenants` |
| **Password change loop / stuck** | Client not completing force-change flow | Support: verify `MustChangePasswordOnNextLogin`; Super Admin can reset password from tenant users tab |
| **POS shows wrong / no tenant** | Dev header vs production JWT | Production: login only (no `X-Tenant-Id`); Dev: set `EXPO_PUBLIC_DEV_TENANT_ID` |
| **No cash register on POS** | Register unassigned, not selected, or inactive | FA → Kassen → assign `KASSE-001` to the cashier; POS picker lists assigned registers only |
| **Manager cannot open POS** | `ClientAppPolicy` allows Cashier, Kitchen, SuperAdmin | Create a Cashier user; Mandanten-Admin stays on FA |
| **Cannot sell (TSE / NTP)** | Fiscal gate | Check TSE health and NTP offset before treating online payments as allowed |
| **License expired immediately** | Wrong start date / duration | Super Admin → tenant **Lizenz** tab; extend or re-issue |

### Structured API error codes

| Code | Meaning |
|------|---------|
| `slug_invalid` | Bad slug format / reserved |
| `slug_taken` | Slug already exists |
| `admin_email_taken` | Admin email in use |
| `provisioning_failed` | User/register/products setup failed |
| `unknown` | Generic failure |

### Audit trail (system)

Per attempt (correlation id):  
`TENANT_ONBOARDING_STARTED` → `TENANT_ONBOARDING_TENANT_CREATED` → `TENANT_ONBOARDING_PROVISIONED` → `TENANT_ONBOARDING_WELCOME_EMAIL` → `TENANT_ONBOARDING_COMPLETED` (or `…_FAILED`).

---

## API example (create)

```bash
curl -X POST "https://admin.regkasse.at/api/admin/tenants" \
  -H "Authorization: Bearer <super-admin-jwt>" \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Cafe Muster GmbH",
    "slug": "cafe-muster",
    "email": "info@cafe-muster.at",
    "adminEmail": "admin@cafe-muster.at",
    "grantTrialLicense": true,
    "licenseValidUntilUtc": "2027-07-17T23:59:59.999Z",
    "importDemoMenu": true,
    "cashRegisterNumber": "KASSE-001"
  }'
```

Slug preview:

```bash
curl -H "Authorization: Bearer <super-admin-jwt>" \
  "https://admin.regkasse.at/api/admin/tenants/slug-availability?slug=cafe-muster"
```

---

## Key files

| Layer | Path |
|-------|------|
| Create route | `frontend-admin/src/app/(protected)/admin/tenants/create/page.tsx` |
| Wizard | `frontend-admin/src/features/super-admin/components/CreateTenantWizard/` |
| Steps | `Step1TenantInfo`, `Step2AdminUser`, `Step3RegisterLicense`, `Step4Summary`, `Step5Result` |
| Progress / errors | `CreateTenantProcessingView`, `OnboardingErrorModal` |
| Backend onboarding | `backend/Services/AdminTenants/TenantOnboardingService.cs` |
| Provisioning | `backend/Services/AdminTenants/TenantProvisioningService.cs` |
| TSE provisioning | `backend/Services/TseProvisioningService.cs` (`ITseProvisioningService`) |
| TSE DR backup | `backend/Services/TseBackupService.cs` (`ITseBackupService`); FA `/admin/tse-management` |
| Slug helpers | `backend/Services/AdminTenants/TenantSlugSuggestions.cs` |
| Scenario tests | `backend/KasseAPI_Final.Tests/CreateTenantWizardScenarioTests.cs` |
| i18n (DE) | `frontend-admin/src/i18n/locales/de/tenants.json` → `create.*`, `onboarding.*`, `provisioning.*` |

---

## Screenshots

Place PNGs under `docs/images/onboarding/` (see [`images/onboarding/README.md`](images/onboarding/README.md) if present):

- Wizard Step 1–5
- Processing view
- Result / credentials handoff
