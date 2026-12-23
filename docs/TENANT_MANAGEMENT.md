# Tenant management (Frontend Admin & API)

> **Audience:** Super Admin operators, FA maintainers, backend integrators.  
> **UI language:** Operator-facing copy is **German (de-AT)**. Technical identifiers and code are **English**.

## Terminology (German ↔ English)

| German (UI / operator) | English (code / API) | Meaning |
|------------------------|----------------------|---------|
| **Mandant** / **Firma** | `tenant` | SaaS customer company; `tenants` row + subdomain slug |
| **Mandantenlizenz** | tenant license | `tenants.license_key`, `tenants.license_valid_until_utc` — company subscription |
| **Server-Lizenz** / **On-Premise** | deployment license | `LicenseService`, `/api/admin/license/*` — API host / POS machine entitlement |
| **Als Super Admin anmelden** | impersonate | `POST /api/admin/tenants/{id}/impersonate` |
| **Firma wechseln** (Dev) | tenant switch | `X-Tenant-Id` + `localStorage.dev_tenant_id` reload |
| **Plattform-Admin** | platform admin host | `admin.regkasse.at` — no mandant context until impersonation |

Related: [`MULTI_TENANT.md`](MULTI_TENANT.md), [`LICENSE_SYSTEM.md`](LICENSE_SYSTEM.md), [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md), [`COUNTRIES.md`](COUNTRIES.md), [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md), [`IMPERSONATION_FLOW.md`](IMPERSONATION_FLOW.md), [`BACKUP_SYSTEM.md`](BACKUP_SYSTEM.md), [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md).

---

## Tenant Roles

| UI (de) | Backend (`Roles.cs`) | Responsibilities |
|---------|----------------------|------------------|
| **Mandanten-Admin** | `Manager` | Tenant administrator for a specific Mandant |

**Mandanten-Admin (`Manager`)** is responsible for managing a specific tenant:

- User management (within tenant)
- Cash register management
- Settings (tenant-scoped)
- Reports and exports
- Backup trigger and schedule (`backup.manage`) — **own Tenant** packages only; **no** restore (see [Backup Management](#backup-management))

Cannot access other tenants or platform-wide Super Admin surfaces (`/admin/tenants`, platform user CRUD).

---

## What is a tenant (Mandant)?

A **Mandant** is one SaaS customer company in Regkasse:

- **Row:** `tenants` (UUID `id`, unique `slug`, contact fields, status, Mandantenlizenz columns)
- **Production hosts:** POS `https://pos.regkasse.at` (JWT `tenant_id` after login); FA `https://admin.regkasse.at`; API `https://api.regkasse.at`. Customer websites via `frontend-sites` (`/[slug]` or verified `TenantDomain`). **Not** `{slug}.regkasse.at` as POS/FA entry — see [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md).
- **Data:** All business tables with `tenant_id` (products, registers, receipts, customers, …) are isolated via EF global filters

**Super Admin** works on `admin.regkasse.at` without mandant business context until **impersonation** or (dev only) header switcher selects a slug.

---

## Tenant status meanings

| Status (API) | German (UI) | `isActive` | Operator effect |
|--------------|-------------|------------|-----------------|
| `active` | Aktiv | `true` | Normal operation; impersonation allowed |
| `suspended` | Gesperrt | usually `false` | Login/impersonation blocked; data retained |
| `deleted` | Archiviert (soft-delete) | `false` | Archived; hidden from default lists; restore possible; hard-delete only in dev when eligible |

**List filter:** *Gelöschte anzeigen* → `includeDeleted=true` on `GET /api/admin/tenants`.

---

## Super Admin: tenant lifecycle

### Access

- **Route:** `/admin/tenants` — `frontend-admin/src/app/(protected)/admin/tenants/page.tsx`
- **Detail:** `/admin/tenants/[tenantId]` — tabs: overview, users, cash registers, license, settings; also **digital** (`/tenant/{id}/digital`) and **data-management** (`/tenant/{id}/data-management`) for GDPR / expired-license flows
- **Role:** `SuperAdmin` or permission `system.critical`
- **API module:** `frontend-admin/src/features/super-admin/api/adminTenants.ts` → `GET|POST|PUT|DELETE /api/admin/tenants`

![Tenant list (placeholder)](images/tenant-management/fa-tenant-list.png)

### Tenant detail page (tabs)

| Tab (DE) | Content |
|----------|---------|
| **Übersicht** | Name, slug, status, contact, impersonate, **Country & Fiscal Regime** card (`TenantCountryFiscalRegimeCard`) |
| **Benutzer** | Invite, roles, owner, reset password — see [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md) |
| **Kassen** | Registers, decommission — see [`CASH_REGISTER_LIFECYCLE.md`](CASH_REGISTER_LIFECYCLE.md) |
| **Lizenz** | Mandantenlizenz (`LicenseManager`) — see [`LICENSE_SYSTEM.md`](LICENSE_SYSTEM.md) |
| **Einstellungen** | Address, status, danger zone (archive / permanent delete) |
| **Digitale Dienste** (related routes) | `/tenant/{id}/digital`, website preview — see [`DIGITAL_SERVICES.md`](DIGITAL_SERVICES.md) |
| **Datenverwaltung** (related routes) | `/tenant/{id}/data-management` — expired-license GDPR export/delete — see [`AGENTS.md`](../AGENTS.md) § Expired license |

Route: `/admin/tenants/[tenantId]` — query `?tab=users|registers|license|settings`.

![Tenant detail overview (placeholder)](images/tenant-management/fa-tenant-detail-overview.png)

### Create tenant (onboarding wizard)

**UI:** `CreateTenantWizard` — Super Admin flow documented in [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md). Country layer: [`COUNTRIES.md`](COUNTRIES.md) §5.

POS-ready setup (company, vertical, cashier, Startbeleg) is [`TENANT_ONBOARDING_WIZARD.md`](TENANT_ONBOARDING_WIZARD.md): `/admin/tenants/create/wizard` and `/admin/tenants/{tenantId}/onboarding`.

- **Entry:** `/admin/tenants` → **Mandant anlegen** → `/admin/tenants/create` (modal wizard)
- **Demo:** **Demo-Mandant anlegen** on the same page opens this wizard with Austria, a 14-day trial, and the vertical demo catalog. See [`CUSTOMER_ONBOARDING.md`](CUSTOMER_ONBOARDING.md).
- Steps: **Country** (`CreateTenantCountryStep`) → **tenant form** (`TenantFormFields`) → processing → success
- Country list: `GET /api/admin/countries` (AT / DE / CH; `EU_DEFAULT` omitted). Payload includes `country` and `vatRegime`.
- Live slug availability: `GET /api/admin/tenants/slug-availability`
- License / trial / demo menu via form toggles (`grantTrialLicense`, `importDemoProducts`)
- On success, `OnboardingSuccessModal` shows one-time **provisioning** credentials (admin password, register, login URL)

Country after create is edited on the overview **Country & Fiscal Regime** card (`PATCH /api/admin/tenants/{id}/country`, Super Admin). Mandanten-Admin is view-only. Historical invoices keep `CountryCodeAtIssue` ([`COUNTRIES.md`](COUNTRIES.md) §15).

**Backend:** `AdminTenantService.CreateAsync` → `TenantOnboardingService` + `TenantProvisioningService` (transactional).

See [Customer onboarding](CUSTOMER_ONBOARDING.md) for Mandanten-Admin first login, POS setup (`pos.regkasse.at`), and troubleshooting.

### Edit tenant

- Inline edit modal on list page (name, email, phone, address, status).
- Full settings on detail → **Settings** tab (`TenantDetailSettingsTab`).

### Suspend / reactivate

- List actions: suspend → `status: suspended`; reactivate → `status: active`.
- Impersonation is **disabled** for suspended, deleted, or inactive tenants (API `400`).

### Delete (archive & permanent removal)

Regkasse uses a **compliance-first** two-step lifecycle:

1. **Soft-delete (archive)** — primary operator path; all data retained; restore possible.
2. **Hard-delete (permanent)** — **development-only** for empty tenants without a fiscal footprint; **disabled in production**.

#### Soft-delete (archive) — primary

| Item | Detail |
|------|--------|
| **Operator label (DE)** | *Mandant archivieren* → status badge **Archiviert** |
| **API** | `DELETE /api/admin/tenants/{id}` — sets `status=deleted`, `isActive=false` |
| **UI entry points** | Tenant list **Archivieren**; detail → **Einstellungen** → danger zone; [delete-preparation](#delete-preparation-dependency-review) page |
| **Toast** | *Mandant wurde archiviert.* |
| **Restore** | List or danger zone **Wiederherstellen** → `POST /api/admin/tenants/{id}/restore` |

#### Delete preparation (dependency review)

Operators review blockers before archive or permanent delete:

| Item | Detail |
|------|--------|
| **Route** | `/admin/tenants/{tenantId}/delete-preparation` |
| **Entry** | Tenant detail header **Abhängigkeiten prüfen**; danger zone; list (archived rows) |
| **API** | `GET /api/admin/tenants/{tenantId}/delete-dependencies` |
| **Shows** | Full dependency table (users, registers, payments, audit logs, …) with status badges and links to related admin pages |
| **CTAs** | **Mandant archivieren** (active tenants); **Endgültig löschen** (archived tenants, when eligible) |

Components: `TenantDeletePreparationPage`, `TenantDeletePreparationPanel` — `frontend-admin/src/features/super-admin/components/`.

#### Hard-delete (permanent) — dev-only

| Item | Detail |
|------|--------|
| **Requires** | Tenant already **archived**; matching slug confirmation; no compliance blockers |
| **API** | `DELETE /api/admin/tenants/{tenantId}/permanent` — body `{ "confirmSlug": "{slug}" }` |
| **Production** | `403` with code `production_policy` — permanent deletion not available; use archive |
| **Development** | Allowed when `TenantHardDeletePolicy` passes (no cash registers, no fiscal footprint) |
| **Backend** | `TenantDeletionService` — `backend/Services/Tenancy/TenantDeletionService.cs` |
| **UI** | `TenantPermanentDeleteModal` — slug + phrase *löschen bestätigen* + RKSV retention acknowledgement |
| **Success** | `204 No Content` → redirect to `/admin/tenants` |

Structured errors (`400`/`403`) return `TenantPermanentDeleteErrorResponse` with `code`, `message`, and optional `dependencies` for the modal.

#### Compliance (RKSV retention)

Payment receipts, daily closings, audit logs, and related fiscal data are subject to **7-year retention** under Austrian RKSV.

- **Archive (soft-delete)** is the recommended operator path.
- **Permanent deletion** is not offered in production and is blocked when a **fiscal footprint** exists (`fiscal_footprint_present`).

#### Guards

| Guard | Code | Effect |
|-------|------|--------|
| Legacy default tenant | `legacy_default_tenant` | Cannot archive or hard-delete |
| Not archived | `tenant_not_soft_deleted` | Hard-delete requires prior archive |
| Cash registers present | `cash_registers_present` | Hard-delete blocked |
| Fiscal footprint | `fiscal_footprint_present` | Hard-delete blocked; compliance alert in UI |
| Production environment | `production_policy` | Hard-delete API returns `403` |

### Impersonate (“Login as”)

- List, detail header, `SuperAdminTenantSelector`, and dev switcher no-admin flow.
- **Production:** issue JWT with target `tenant_id` + `tenant_impersonation=true`; prefer staying on FA / documented handoff. POS remains `https://pos.regkasse.at` with JWT tenant (not `{slug}` POS hosts). Legacy slug callback URLs may still exist in FA code — treat as technical debt vs [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md) / [`AGENTS.md`](../AGENTS.md).
- **Development:** same-origin token + `dev_tenant_id` reload.

`ImpersonationRedirectOverlay` — `frontend-admin/src/features/super-admin/components/ImpersonationRedirectOverlay.tsx`

---

## How to create users for a tenant

1. Open tenant → tab **Benutzer** (or `/admin/tenants/{id}/users`).
2. Click **Benutzer anlegen**.
3. Enter **E-Mail**, optional name, **Rolle** (**Mandanten-Admin** / `Manager`, `Cashier`, `Accountant`, …), optionally **Mandanten-Administrator (Owner)**.
4. Confirm — backend creates Identity user + membership; returns a **one-time password** in the UI (no invitation email).

**Bestehenden Benutzer hinzufügen** — attach an existing account (`AddExistingUserModal` → assign membership only; no new login).

Full role and password semantics: [`USER_MANAGEMENT.md`](USER_MANAGEMENT.md).

## Tenant user management (reference)

**UI:** `TenantDetailUsersTab` — `frontend-admin/src/features/super-admin/components/TenantDetailUsersTab.tsx`  
**API:** `frontend-admin/src/features/super-admin/api/tenantUsers.ts`

| Operator action (DE) | API | Component |
|----------------------|-----|-----------|
| Benutzer anlegen | `POST …/users` | `CreateUserModal` |
| Bestehenden Benutzer hinzufügen | `POST …/users/assign` | `AddExistingUserModal` |
| Rolle ändern | `PUT …/users/{userId}/role` | `TenantUserTable` |
| Inhaber setzen | `PUT …/users/{userId}` `{ isOwner: true }` | table action |
| Passwort zurücksetzen | reset endpoint via modal | `ResetPasswordModal` |
| Mitglied entfernen | `DELETE …/users/{userId}` | confirm in table |

Roles for create: `Manager`, `Cashier`, `Accountant`, … (`TENANT_CREATE_ROLES`).

**Owner admin email** on tenant list comes from `user_tenant_memberships` where `is_owner=true`, joined in `AdminTenantService.ListAsync` → DTO field `ownerAdminEmail`. This drives header switcher status (🟢/🟡) and “Kein Admin” warnings.

![Tenant users tab (placeholder)](images/tenant-management/fa-tenant-detail-users.png)

---

## License display: deployment vs tenant (Mandant)

FA shows **two separate license concepts**. Mixing them caused operator confusion; the UI now keeps them apart.

### 1. Deployment / server license (On-Premise)

- **Route:** `/admin/license` — page title *„Server-Lizenz (On-Premise)“* (`license.page.title`); subtitle clarifies this is **not** the header Mandantenlizenz.
- **API:** `/api/admin/license/*`, `/api/license/status` — `frontend-admin/src/api/manual/adminLicense.ts`
- **Scope:** API **host** / machine fingerprint / issued JWT rows (`issued_licenses`).
- **Super Admin on `admin.*`:** may open this route without mandant context (`SUPER_ADMIN_PLATFORM_ALLOWED_PREFIXES`).
- **Not shown** in shell header for Super Admin platform mode (`suppressLicenseWarnings`).

### 2. Tenant / Mandantenlizenz (SaaS row)

- **Stored on:** `tenants.license_key`, `tenants.license_valid_until_utc`, `tenants.current_license_sale_id` (billing link).
- **Super Admin management:** tenant detail → **License** tab — `LicenseManager` + `/api/admin/tenants/{id}/license/*` (`adminTenantLicense.ts`).
- **Super Admin billing sales:** `POST /api/admin/billing/license-sales` → `license_sales` row + billing key — see [`BILLING_TENANT_LICENSE.md`](BILLING_TENANT_LICENSE.md).
- **Mandanten-Admin extend (billing):** `POST /api/admin/license/extend` (`settings.manage`); FA client still on `/api/admin/license/mandant/extend` until migrated (`tenantLicense.ts`).
- **Mandanten-Admin header badge:** `LicenseStatusIndicator` → `useHeaderTenantLicense` — only when `showTenantLicenseInHeader` (Mandanten-Admin / `Manager` + real tenant slug, not Super Admin). Shows **Mandantenlizenz** from `GET /api/tenants/switcher` (via `useCurrentTenant`), never deployment license.
- **Dev switcher rows:** `getTenantSwitcherLicenseBadge` — explicit hint *„Mandantenlizenz (Unternehmen)“*.

Resolution logic (shared):

```10:43:frontend-admin/src/features/super-admin/utils/tenantLicenseLabel.ts
export function resolveTenantLicenseLabel(
    licenseValidUntilUtc: string | null | undefined,
    licenseKey: string | null | undefined,
    now = Date.now(),
): TenantLicenseLabel {
    // … expired / trial (no key or ≤31 days) / valid …
}
```

Badge mapping for header pill (`headerLicenseStatus.ts`):

| Condition | CSS class | German label |
|-----------|-----------|--------------|
| No `license_valid_until_utc` | red | Keine Mandantenlizenz |
| Expired | red | Lizenz abgelaufen |
| ≤7 days left | orange | Lizenz läuft bald ab |
| >7 days left | green | Lizenziert |

Dev switcher / tenant list still use `mandantLicenseBadge.ts` → `mapTenantLicenseLabelToBadge`.

**Expiry banner (Mandanten-Admin only):** `LicenseExpiryBanner` — warning if ≤15 days, error if expired. Super Admin never sees it.

---

## How to switch between tenants (Super Admin)

| Environment | Mechanism |
|-------------|-----------|
| **Production** | **Als Mandant anmelden** (impersonate) → FA/JWT handoff; POS stays on `pos.regkasse.at`. Legacy `{slug}.regkasse.at/impersonate-callback#…` may still appear in older FA flows — see [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md). |
| **Development** | Header **Firma wechseln** (`HeaderDevTenantSwitch`) → `GET /api/tenants/switcher` → `localStorage.dev_tenant_id` + reload |
| **Platform home** | `/admin` — `SuperAdminTenantSelector` search + impersonate |

Super Admin without mandant context sees **Super Admin Modus** in `TenantBadge`; most business routes require tenant selection or impersonation (`useSuperAdminTenantMode`).

If a tenant has **no owner admin** (🟡), switching triggers `TenantSwitcherNoAdminFlow` (create admin or impersonate).

## Tenant switcher behavior

### Development header switcher

**Component:** `HeaderDevTenantSwitch` — `frontend-admin/src/features/auth/components/HeaderDevTenantSwitch.tsx`  
**Visible when:** `NODE_ENV === 'development'` only (not production subdomain UI).

**Data source (DB-synchronized):**

```14:19:frontend-admin/src/features/tenancy/api/getApiAdminTenants.ts
/** GET /api/tenants/switcher — SuperAdmin sees all; others see active memberships only. */
export async function getApiAdminTenants(includeDeleted = false): Promise<AdminTenantListItem[]> {
    const { data } = await AXIOS_INSTANCE.get<AdminTenantListItem[]>('/api/tenants/switcher', {
```

- **Super Admin:** all non-deleted tenants from database.
- **Other users:** `ListForSwitcherAsync` filters to active `user_tenant_memberships`.

**UX features:**

| Feature | Implementation |
|---------|----------------|
| Search | `filterTenantsForHeaderSearch` — name, slug, admin email, contact email |
| Sort | Active tenants first, then `de` locale name; suspended last |
| Status icons | 🟢 active + owner admin; 🟡 active, no owner; 🔴 suspended; ⚫ deleted |
| Admin line | `ownerAdminEmail` under title |
| License tag | Mandant badge from `licenseValidUntilUtc` / `licenseKey` |
| No-admin guard | Super Admin switching to tenant without owner → `TenantSwitcherNoAdminFlow` (impersonate or create admin) |
| Persist | `persistTenantSlugAndRefresh` → `localStorage.dev_tenant_id` + full reload |

Utilities: `tenantHeaderSwitcher.ts` — `getTenantStatusIcon`, `getTenantHeaderTitle`, `sortTenantsForHeaderSwitcher`.

![Header tenant switcher (placeholder)](images/tenant-management/fa-header-tenant-switcher.png)

### Super Admin platform mode (no mandant selected)

On `admin.*` without impersonation / dev override:

- `TenantBadge` → *„Super Admin Modus“* (links to `/admin/tenants`).
- `SuperAdminModeBanner` + home `SuperAdminTenantSelector` (searchable select + table, impersonate).
- `requiresTenantSelection` from `useSuperAdminTenantMode` — most routes gated until tenant context exists.

### Shell header layout

Order in `AdminShellHeader` (`frontend-admin/src/components/layout/Header.tsx`):

`EnvironmentBadge` → `TenantBadge` → `HeaderDevTenantSwitch` (dev) → `LicenseStatusIndicator` (Mandanten-Admin **Mandantenlizenz** via `useHeaderTenantLicense`) → language → user menu.

---

## Auto-provisioning (`TenantProvisioningService`)

**File:** `backend/Services/AdminTenants/TenantProvisioningService.cs`

When create succeeds, provisioning (same transaction) typically creates:

| Asset | Default |
|-------|---------|
| Cash register | `KASSE-001`, location *Hauptkasse* |
| Category | *Allgemein*, 20% VAT |
| Demo products | 3 RKSV demo articles |
| Admin user | `admin@{slug}.regkasse.at` or `adminEmail`; password auto-generated if omitted |
| Membership | Owner + `Manager` role |
| Trial license | If `grantTrialLicense` and no `licenseValidUntilUtc` → **+30 days** UTC |

```145:151:backend/Services/AdminTenants/TenantProvisioningService.cs
        if (grantTrialLicense && !tenant.LicenseValidUntilUtc.HasValue)
        {
            trialUntil = now.AddDays(30);
            tenant.LicenseValidUntilUtc = trialUntil;
            tenant.UpdatedAt = now;
        }
```

Response includes `provisioning` DTO (one-time password, register id, product ids) for `OnboardingSuccessModal`.

---

## Backup Management

Full guide: [`BACKUP_SYSTEM.md`](BACKUP_SYSTEM.md) · Hub: [`BACKUP_AND_DISASTER_RECOVERY.md`](BACKUP_AND_DISASTER_RECOVERY.md) · Always-applied: [`AGENTS.md`](../AGENTS.md) § Backup & Disaster Recovery.

### Tenant Backup

- Each Mandant has its own **Tenant** strategy backups (`BackupStrategyKind.Tenant`, `backup_runs.tenant_id` set).
- Artifact: `*.tenant.zip` — tenant-scoped business/fiscal data (payments, receipts, products, customers, …). **No** AspNet Identity.
- Mandanten-Admin (`Manager`) can **view**, **trigger**, and **download** own tenant backups (`settings.view` + `backup.manage`).
- Mandanten-Admin **cannot restore** via API (restore is Super Admin, validation-only). Tenant ZIP is not `pg_restore`-compatible.
- Backup data and list/download access are tenant-scoped (`BackupRunAccessEvaluator`); cross-tenant → HTTP **404**.
- FA: `/backup` → `TenantBackupView`.

### System Backup (platform)

- Daily scheduled dump at **02:00 UTC** by default (`BackupStrategyKind.System`) — all tenants + Identity + platform settings.
- Used for validation restore / drills and operator-led instance recovery evidence.
- Mandanten-Admin **never** lists or downloads System dumps.

### Access Control

| Actor | Access |
|-------|--------|
| **Mandanten-Admin (`Manager`)** | Own tenant backups only (Tenant strategy). Trigger / list / download / import. **No** restore. **No** System backup. |
| **Super Admin** | All tenant backups **+** system backup. Validation restore + restore drills (dual approval where required). Execution mode / platform config (`settings.manage`). |

Permissions detail: [`BACKUP_PERMISSIONS.md`](BACKUP_PERMISSIONS.md).

---

## Key file index

| Area | Path |
|------|------|
| Tenant CRUD page | `frontend-admin/src/app/(protected)/admin/tenants/page.tsx` |
| Tenant detail | `frontend-admin/src/app/(protected)/admin/tenants/[tenantId]/page.tsx` |
| Delete preparation | `frontend-admin/src/app/(protected)/admin/tenants/[tenantId]/delete-preparation/page.tsx` |
| Archive / hard-delete modals | `TenantArchiveConfirmModal`, `TenantPermanentDeleteModal`, `TenantDeletePreparationPanel` |
| Dependency API hook | `frontend-admin/src/features/super-admin/hooks/useTenantDeleteDependencies.ts` |
| Permanent delete errors | `frontend-admin/src/features/super-admin/utils/parseTenantPermanentDeleteError.ts` |
| Super Admin API | `frontend-admin/src/features/super-admin/api/adminTenants.ts` |
| Tenant users API | `frontend-admin/src/features/super-admin/api/tenantUsers.ts` |
| Mandant license API | `frontend-admin/src/features/super-admin/api/adminTenantLicense.ts` |
| Switcher API hook | `frontend-admin/src/features/tenancy/api/getApiAdminTenants.ts` |
| Current tenant context | `frontend-admin/src/features/tenancy/hooks/useCurrentTenant.ts` |
| Header license hook | `frontend-admin/src/features/tenant/hooks/useHeaderTenantLicense.ts` |
| Backend provisioning | `backend/Services/AdminTenants/TenantProvisioningService.cs` |
| Backend tenant service | `backend/Services/AdminTenants/AdminTenantService.cs` |
| Switcher endpoint | `backend/Controllers/TenantsController.cs` |
| Backup hub (FA) | `frontend-admin/src/app/(protected)/backup/page.tsx` |
| Backup access filter | `backend/Services/Backup/BackupRunAccessEvaluator.cs` |
| i18n (DE) | `frontend-admin/src/i18n/locales/de/admin-shell.json`, `license.json` |

---

## Tests

- `frontend-admin/src/features/super-admin/components/__tests__/TenantDeletePreparationPanel.test.tsx`
- `frontend-admin/src/features/super-admin/components/__tests__/TenantDetailDangerZone.test.tsx`
- `frontend-admin/src/features/super-admin/components/__tests__/TenantPermanentDeleteModal.test.tsx`
- `frontend-admin/src/features/super-admin/utils/__tests__/parseTenantPermanentDeleteError.test.ts`
- `frontend-admin/src/app/(protected)/admin/tenants/__tests__/page.test.tsx`
- `frontend-admin/src/features/super-admin/utils/__tests__/tenantHeaderSwitcher.test.ts`
- `frontend-admin/src/features/super-admin/utils/__tests__/tenantLicenseLabel.test.ts`
- `backend/KasseAPI_Final.Tests/TenantHardDeletePolicyTests.cs`
- `backend/KasseAPI_Final.Tests/AdminTenantsControllerTests.cs` (delete-dependencies, permanent delete, restore)
- `backend/KasseAPI_Final.Tests/TenantProvisioningServiceTests.cs`
