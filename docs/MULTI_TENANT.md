# Multi-Tenant Architecture (Regkasse)

> Authoritative overview for operators, backend developers, and admin/POS integrators.  
> Legal/compliance guarantees are **not** implied by this document.

## Table of contents

1. [Overview](#overview)
2. [Architecture diagram](#architecture-diagram)
3. [Tenant identification](#tenant-identification)
4. [Request pipeline](#request-pipeline)
5. [Data isolation](#data-isolation)
6. [Super Admin](#super-admin)
7. [Multi-tenant security](#multi-tenant-security)
8. [Setup: new tenant](#setup-new-tenant)
9. [API reference: tenant endpoints](#api-reference-tenant-endpoints)
10. [Migrating existing databases](#migrating-existing-databases)
11. [Client configuration](#client-configuration)
12. [Deployment](#deployment)
13. [Background services and scoped DI](#background-services-and-scoped-di)
14. [Troubleshooting](#troubleshooting)
15. [Super Admin Tenant Management UI (FA)](#super-admin-tenant-management-ui-fa)
16. [License display for different roles](#license-display-for-different-roles)
17. [Tenant switcher behavior](#tenant-switcher-behavior)
18. [Known gaps and roadmap](#known-gaps-and-roadmap)
19. [Related documentation](#related-documentation)

---

## Overview

Regkasse runs as a **single backend instance** serving many **tenants** (companies/customers). Each tenant has:

- A unique **`tenants.id`** (UUID, primary key for `tenant_id` columns)
- A unique **`tenants.slug`** (string, e.g. `dev`, `prod`) used for subdomain and dev header resolution

Production entry points (**Single POS UI** — see [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md)):

| Host | Purpose |
|------|---------|
| `pos.regkasse.at` | Shared POS UI for **all** tenants (tenant from JWT after login) |
| `admin.regkasse.at` | Admin FA (Super Admin + mandant admin sessions) |
| `api.regkasse.at` | Shared API |
| `{slug}.regkasse.at` | Legacy / transition only — **not** the POS production entry |

Reserved Host labels (never tenant slugs): `pos`, `api`, `admin`, `www`.

---

## Architecture diagram

```mermaid
flowchart TB
    subgraph clients [Clients]
        POS["POS pos.regkasse.at"]
        FA["FA admin.regkasse.at"]
    end

    subgraph edge [Edge]
        DNS["pos / admin / api (+ optional *.regkasse.at)"]
        TLS[TLS]
    end

    subgraph api [ASP.NET Core API]
        TRM[TenantResolutionMiddleware]
        AUTH[Authentication]
        TCM[TenantContextMiddleware]
        EF[AppDbContext + global filters]
    end

    subgraph db [PostgreSQL]
        TBL_T[tenants]
        TBL_D[ITenantEntity tables]
    end

    POS --> DNS
    FA --> DNS
    DNS --> TLS --> TRM
    TRM -->|"reserved pos/api/admin ≠ slug"| AUTH
    AUTH --> TCM
    TCM -->|"JWT tenant_id (authoritative for POS)"| EF
    EF --> TBL_T
    EF --> TBL_D
```

**Data flow (production POS — target):**

```text
Host: pos.regkasse.at / api.regkasse.at
  → Login resolves membership → JWT tenant_id
  → TenantContextMiddleware → ICurrentTenantAccessor.TenantId = {uuid}
  → EF queries: WHERE tenant_id = {uuid}  (ITenantEntity types)
```

**Data flow (dev / legacy subdomain host):**

```text
Host: dev.regkasse.local  (or Development X-Tenant-Id / ?tenant=)
  → SubdomainTenantProvider or header → slug "dev"
  → CurrentTenantService → tenants row → accessor Guid
  → [after login] JWT tenant_id overrides accessor
```

---

## Tenant identification

| Environment | Resolution |
|-------------|------------|
| **Production (POS / shared API)** | Tenant from JWT `tenant_id` after login. Hosts `pos.regkasse.at` / `api.regkasse.at` are **not** tenant slugs. |
| **Production (legacy slug host)** | First label of `Host` (`cafe.regkasse.at` → `cafe`), except reserved `admin` / `www` / `pos` / `api` |
| **Development** | Prefer `X-Tenant-Id: {slug}`; fallback `?tenant={slug}`; or hosts-file slug host |
| **After login** | JWT `tenant_id` claim **overrides** ambient/host-resolved accessor (`TenantContextMiddleware`) |
| **Stored value** | Always **UUID** on rows; slug is for routing / display / login membership |

**JWT vs header:** FA header switcher and POS `EXPO_PUBLIC_DEV_TENANT_ID` / DevTenantSwitcher set **ambient** tenant before login (Development only). After authentication, APIs prefer JWT `tenant_id`. Production must **not** accept `X-Tenant-Id`. Reserved-host + JWT-authoritative POS path: [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md).

Code:

- `backend/Tenancy/TenantHostNames.cs`
- `backend/Tenancy/SubdomainTenantProvider.cs`
- `backend/Tenancy/CurrentTenantService.cs`

**Admin host:** slug `admin` is normalized to the **platform sentinel tenant** (`SystemTenantIds.Platform` / slug `platform`) for operational APIs until Super Admin **impersonates** a target tenant. In Development, localhost/`admin` remaps to the seeded **`dev`** business tenant for DX.

---

## Request pipeline

Order in `ApplicationHost.cs` (simplified; see `backend/docs/MIDDLEWARE_GUARDRAILS.md`):

1. `CsrfMiddleware` — double-submit CSRF (before tenant work; no tenant dependency)
2. `TenantResolutionMiddleware` — host (or Dev header/query) → ambient `ICurrentTenantAccessor` (platform hosts left unset)
3. `TokenValidationMiddleware` + `UseAuthentication`
4. `TenantContextMiddleware` — Production: JWT `tenant_id` only; Development: header/query override wins
5. `TenantValidationMiddleware` — fail-closed 404 when ambient tenant missing (public/ops paths exempt)
6. `LicenseMiddleware` — deployment + mandant lockdown (needs JWT + ambient tenant)
7. `UseAuthorization` + controllers
8. `AppDbContext` — global query filters on `ITenantEntity`

---

## Data isolation

### Global query filters

All entities implementing `ITenantEntity` receive:

```text
WHERE tenant_id = @currentTenantId   -- when accessor is set
```

Implementation: `AppDbContext.CreateTenantQueryFilter<TEntity>()`. The filter is fail-closed: no ambient tenant means no tenant-scoped rows.

### IgnoreQueryFilters

Do not use `IgnoreQueryFilters()` on a normal tenant request path. Cross-tenant access returns **HTTP 404**. Documented exceptions (Super Admin, seed, hosted, GDPR, public slug, webhooks, and the other categories in the policy) must still re-constrain by tenant or resolve the tenant before returning data. Full policy: [`IGNORE_QUERY_FILTERS_POLICY.md`](IGNORE_QUERY_FILTERS_POLICY.md).

### Cross-tenant access

- Lookup by id in another tenant’s scope → **HTTP 404** (not 403)
- Tests: `backend/KasseAPI_Final.Tests/TenantIsolationTests.cs`

### Not tenant-filtered

Examples: `tenants` table, ASP.NET Identity users, some global settings. Super Admin lists tenants via dedicated service with explicit queries (not business-table filters).

### Offline queue

`offline_transactions`:

- Column `tenant_id uuid NOT NULL`
- Set on insert from ambient tenant / owning `CashRegister`
- Preserved through replay; global filter isolates per request tenant

---

## Super Admin

### Access

- Host: **`admin.regkasse.at`**
- Role: **`SuperAdmin`** on all `/api/admin/tenants/*` endpoints

### Capabilities

| Capability | Implementation |
|------------|----------------|
| List tenants | `GET /api/admin/tenants` |
| Create tenant | `POST /api/admin/tenants` |
| Edit tenant | `PUT /api/admin/tenants/{id}` |
| Suspend / reactivate | `PUT` with `status`: `suspended` / `active` |
| Soft-delete (archive) | `DELETE /api/admin/tenants/{id}` |
| Delete dependency summary | `GET /api/admin/tenants/{id}/delete-dependencies` |
| Permanent hard-delete (dev-only) | `DELETE /api/admin/tenants/{id}/permanent` |
| Restore archived tenant | `POST /api/admin/tenants/{id}/restore` |
| Tenant license metadata | `licenseKey`, `licenseValidUntilUtc` on tenant row |
| Issued licenses (full lifecycle) | `/api/admin/license/*` — **tenant-scoped**; use impersonation for other tenants |
| Impersonate | `POST /api/admin/tenants/{tenantId}/impersonate` |
| Cross-tenant SaaS metrics API | **Not implemented** — dashboard metrics are per-tenant context |

### Impersonation flow

```mermaid
sequenceDiagram
    participant UI as Admin FA /admin/tenants
    participant API as AdminTenantsController
    participant JWT as JwtAccessTokenIssuer

    UI->>API: POST /api/admin/tenants/{id}/impersonate
    API->>JWT: token with tenant_id + tenant_impersonation
    API-->>UI: token, tenantSlug, refreshToken
    alt Preferred production (shared FA)
        UI->>UI: stay on admin.regkasse.at with impersonation JWT
    else Legacy FA handoff (still in code)
        UI->>UI: redirect https://{slug}.regkasse.at/impersonate-callback#impersonate_token=…
        UI->>UI: /impersonate-callback stores JWT, → /dashboard
    else Development
        UI->>UI: localStorage token + dev_tenant_id, reload same origin
    end
    UI->>API: Business APIs with impersonation JWT
```

POS remains `pos.regkasse.at` (not part of this handoff). Details: [`IMPERSONATION_FLOW.md`](IMPERSONATION_FLOW.md), [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md).

**Restrictions:** cannot impersonate deleted, suspended, or inactive tenants.

### Tenant deletion policy (archive vs hard-delete)

Permanent tenant removal is **compliance-gated**. Implementation: **`TenantDeletionService`** (`backend/Services/Tenancy/TenantDeletionService.cs`) with **`TenantHardDeletePolicy`** and stable failure codes in **`TenantPermanentDeleteFailureCodes`**.

| Step | Operator action | API | Production |
|------|-----------------|-----|------------|
| **Archive (primary)** | *Mandant archivieren* | `DELETE /api/admin/tenants/{id}` | ✅ Allowed (except platform sentinel) |
| **Review dependencies** | *Abhängigkeiten prüfen* | `GET /api/admin/tenants/{id}/delete-dependencies` | ✅ Returns counts + `canHardDelete` |
| **Permanent delete** | *Endgültig löschen* (archived only) | `DELETE /api/admin/tenants/{id}/permanent` | ❌ `403 production_policy` |
| **Restore** | *Wiederherstellen* | `POST /api/admin/tenants/{id}/restore` | ✅ |

**Hard-delete preconditions (development):**

- Tenant must be **soft-deleted** (`status=deleted`) first
- `confirmSlug` must match `tenants.slug`
- No **cash registers** on tenant
- No **fiscal footprint** (payments, signed receipts, daily closings, etc.)
- Not the **platform sentinel** (`SystemTenantIds.Platform` / slug `platform`)

**RKSV:** Payment and audit data may require **7-year retention**; archive (soft-delete) is the recommended path. See [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md) → Delete section.

**FA delete-preparation UI:** `/admin/tenants/{tenantId}/delete-preparation` — full dependency table, archive/hard-delete CTAs, links to related admin pages.

**Audit:** structured logs on server; `AuditLog.impersonated_by` field **not yet** in schema.

**Admin UI:** `frontend-admin/src/app/(protected)/admin/tenants/page.tsx`  
**API client:** `frontend-admin/src/features/super-admin/api/adminTenants.ts`  
**Handoff:** `docs/IMPERSONATION_FLOW.md`, `frontend-admin/src/lib/auth/tokenHandler.ts`

---

## Multi-tenant security

### Tenant isolation guarantees

| Guarantee | Status |
|-----------|--------|
| DB-level filtering via EF global filters | ✅ |
| API clients cannot bypass filters with query params | ✅ |
| Cross-tenant IDOR returns 404 | ✅ (tested) |
| Offline queue includes `tenant_id` through replay | ✅ |
| Every business table has `tenant_id` | ⚠️ Partial — most tenant business entities implement `ITenantEntity` (e.g. `Customer` **does**); platform tables (Identity, `tenants`, sessions) stay non-tenant-scoped |

### Tenant spoofing prevention

| Control | Status |
|---------|--------|
| Production: no client tenant header/query | ✅ |
| Dev `X-Tenant-Id` / `?tenant=` disabled in Production | ✅ |
| Super Admin extra role check | ✅ |
| Reserved hosts `pos` / `api` / `admin` / `www` not treated as tenant slugs | ✅ `TenantHostNames.IsReservedPlatformHostLabel` |
| JWT `tenant_id` authoritative for shared POS/API hosts | ⚠️ Target (middleware already prefers JWT after login) |
| JWT `tenant_id` must match host subdomain in Production | ❌ **Not enforced** — see [Known gaps](#known-gaps-and-roadmap) |

---

## Setup: new tenant

### 1. Create tenant row (Super Admin)

**API:**

```bash
curl -X POST "https://admin.regkasse.at/api/admin/tenants" \
  -H "Authorization: Bearer <super-admin-jwt>" \
  -H "Content-Type: application/json" \
  -d '{
    "name": "Cafe Example",
    "slug": "dev",
    "email": "ops@example.com"
  }'
```

**Or** use FA: `/admin/tenants` → Create.

Slug rules: lowercase alphanumeric, hyphens/underscores; must be unique.

### 2. DNS (production)

- Wildcard `*.regkasse.at` already points to API
- No per-tenant DNS record required if wildcard is in place
- Verify: `https://api.regkasse.at/api/health` (production) or `http://localhost:5184/api/health` (local). Dev tenant header: `X-Tenant-Id: dev` (Development only).

### 3. User membership

- Create or assign users with `user_tenant_memberships` for the new tenant UUID
- Login issues JWT with `tenant_id` for that tenant

### 4. License (POS)

- Issue license via admin license tools **in tenant context** (impersonate or tenant subdomain)
- POS activation: `POST /api/license/activate` → persists `tenant_id`, `tenant_slug`, `api_base_url`

### 5. Company / fiscal settings

- Configure `company_settings`, cash registers, TSE, FinanzOnline under tenant-scoped APIs
- Use tenant subdomain or impersonation JWT

### 6. Smoke test

```bash
# Development example
curl -H "X-Tenant-Id: cafe" http://localhost:5184/api/health

dotnet test backend/KasseAPI_Final.Tests/KasseAPI_Final.Tests.csproj \
  --filter "FullyQualifiedName~TenantIsolation"
```

---

## API reference: tenant endpoints

Base: `/api/admin/tenants`  
Auth: `SuperAdmin` role  
OpenAPI: `backend/swagger.json`

### `GET /api/admin/tenants`

Query: `includeDeleted` (bool, default `false`)

Response: array of `AdminTenantListItemDto` — `id`, `name`, `slug`, `email`, `phone`, `status`, `isActive`, `licenseKey`, `licenseValidUntilUtc`, `createdAt`, `updatedAt`

### `GET /api/admin/tenants/{tenantId}`

Response: `AdminTenantDetailDto` (+ `address`, `deletedAtUtc`)  
Errors: `404` tenant not found

### `POST /api/admin/tenants`

Body (`CreateAdminTenantRequest`):

| Field | Required | Notes |
|-------|----------|--------|
| `name` | yes | Display name |
| `slug` | yes | Unique subdomain key |
| `email`, `phone`, `address` | no | |
| `licenseKey`, `licenseValidUntilUtc` | no | Tenant-level license hints |
| `adminEmail`, `adminPassword` | no | Provisioned tenant admin (default email `admin@{slug}.regkasse.at`; password auto-generated when omitted) |
| `grantTrialLicense` | no | Default `true`: sets `licenseValidUntilUtc` to +30 days when not provided |

Response: `201 Created` + `AdminTenantDetailDto` including one-time `provisioning` (admin password, register id, demo product ids); `400` if slug invalid, taken, or provisioning fails

### `PUT /api/admin/tenants/{tenantId}`

Body (`UpdateAdminTenantRequest`): partial fields including `status` (`active` | `suspended` | `deleted`), `isActive`, license fields

### `DELETE /api/admin/tenants/{tenantId}`

Soft-delete (archive): `status=deleted`, `isActive=false`  
`400` if platform sentinel tenant

### `GET /api/admin/tenants/{tenantId}/delete-dependencies`

Response: `TenantDeleteDependenciesDto` — dependency counts, `canHardDelete`, `hasFiscalFootprint`, `blockingDependencies`, optional `failureCode`  
Used by FA delete-preparation page and permanent-delete modal.

### `DELETE /api/admin/tenants/{tenantId}/permanent`

Body: `{ "confirmSlug": "tenant-slug" }`  
Success: `204 No Content`  
Errors: `403` (`production_policy` in production), `400` with `TenantPermanentDeleteErrorResponse` (blockers + updated dependencies)

Requires tenant to be soft-deleted first. Implemented by `TenantDeletionService`.

### `POST /api/admin/tenants/{tenantId}/restore`

Restores archived tenant to `status=active`, `isActive=true`.

### `POST /api/admin/tenants/{tenantId}/impersonate`

Response (`TenantImpersonationResponseDto`):

| Field | Type | Description |
|-------|------|-------------|
| `token` | string | Access JWT |
| `expiresIn` | int | Seconds |
| `refreshToken` | string? | Refresh token |
| `refreshTokenExpiresAtUtc` | datetime? | |
| `tenantId` | uuid | Target tenant |
| `tenantSlug` | string | Subdomain slug |
| `tenantDisplayName` | string? | |
| `impersonation` | bool | Always `true` |

Errors: `404` not found; `400` suspended/deleted/inactive

JWT claims include `tenant_id` and `tenant_impersonation=true`.

---

## Migrating existing databases

### Do not use a single generic migration name

The repository applies **wave migrations**. Existing installs should run:

```bash
dotnet ef database update \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj
```

### Migration chain (summary)

| Migration | Purpose |
|-----------|---------|
| `20260403190133_AddTenantsAndSettingsTenantId` | `tenants` table + Wave-0 seed (now `SystemTenantIds.Platform` / slug `platform`) |
| `20260811140000_RenameDefaultTenantToPlatform` | Rename leftover `default` → `platform`, deactivate sentinel |
| `20260811150000_DeleteLeftoverDefaultTenantSlug` | Idempotent delete of any leftover `slug=default` row (same Guid only if still `default`) |
| `20260403203332_UserTenantMemberships` | User–tenant links |
| `20260403202249_AuthSessionTenantId` | Session tenant |
| `20260404010055_Wave2TenantScopedPaymentMethodsAndCashRegisters` | Wave 2 |
| `20260404022312_Wave3ATenantScopedCategoriesAndProducts` | Wave 3A |
| `20260404165130_Wave3BTenantScopedModifierRelations` | Wave 3B |
| `20260516101549_AddTenantIdToFiscalAndAuditTables` | Fiscal, audit, offline, invoices, … |
| `20260516104349_ExtendTenantsForSuperAdmin` | Super Admin tenant columns |

### Pattern for adding `tenant_id` to a table

1. Add column `uuid NOT NULL` with **default** `SystemTenantIds.Platform` (Guid constant in migrations)
2. Backfill if needed (separate data migration)
3. Add FK to `tenants.id` and index
4. Map entity to `ITenantEntity` + global filter in `AppDbContext`

**Do not** use string `'legacy'` as SQL default — use the seeded platform sentinel **Guid**. Business DX default is the **`dev`** tenant, not `platform`.

### New migration

```bash
dotnet ef migrations add <DescriptiveName> \
  --project backend/KasseAPI_Final.csproj \
  --startup-project backend/KasseAPI_Final.csproj
```

---

## Client configuration

### Admin (`frontend-admin`)

| Mode | Tenant source | API calls |
|------|----------------|-------------|
| **Production** | Subdomain of FA URL (`dev.regkasse.at`) | JWT `tenant_id` after login; Super Admin on `admin.*` uses impersonation for mandant data |
| **Development** | `HeaderDevTenantSwitch` → `GET /api/tenants/switcher` | `localStorage.dev_tenant_id` + `X-Tenant-Id: {slug}` on reload; JWT overrides after login |

**Production Super Admin:** no header switcher; use **Als Mandant anmelden** or platform routes (`/admin/tenants`, `/admin/license`).

**Development Super Admin:** switcher lists **all** DB tenants; search, status emoji, mandant license tag per row.

Env: `NEXT_PUBLIC_API_BASE_URL` (build-time). See `frontend-admin/README.md`.

### POS (`frontend`)

| Mode | Tenant source |
|------|----------------|
| Production | Shared UI `pos.regkasse.at` → API `api.regkasse.at`; tenant from **JWT** after login ([`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md)) |
| Development | `EXPO_PUBLIC_DEV_TENANT_ID`, `DevTenantSwitcher` → `X-Tenant-Id` |

See `REGKASSE_AI_ONBOARDING.md` → POS Tenant Configuration.

---

## Deployment

### DNS

- Explicit hosts: `pos.regkasse.at`, `admin.regkasse.at`, `api.regkasse.at`
- Optional wildcard **A** / **AAAA**: `*.regkasse.at` if legacy `{slug}` hosts remain

### TLS

- Certificate must cover `pos`, `admin`, `api` (and `*.regkasse.at` if used)

### Proxy

- Forward **`Host`** header unchanged (reserved-host detection + any legacy slug hosts)

### Environment

| Variable | Value | Effect |
|----------|-------|--------|
| `ASPNETCORE_ENVIRONMENT` | `Production` | No `X-Tenant-Id` / `?tenant=` overrides |
| `ASPNETCORE_ENVIRONMENT` | `Development` | Dev header/query enabled |

---

## Background services and scoped DI

Singleton services (no per-request scope) must not resolve `AppDbContext` or `IDbContextFactory<AppDbContext>` from the **root** provider when the context constructor requires **`ICurrentTenantAccessor`** (scoped).

**Required pattern:**

```csharp
using var scope = _scopeFactory.CreateScope();
var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
await using var db = await factory.CreateDbContextAsync(cancellationToken);
```

**Example:** `LicenseService` (`EvaluateOnStartup`, `GetCurrentStatusAsync`, key restore helpers).

**Tenant at startup:**

- No HTTP request → accessor often **null** → global filters on `ITenantEntity` are off until a scope/request sets `TenantId`.
- Deployment-local tables (e.g. `activated_licenses`) are **not** `ITenantEntity`; license startup queries use **machine fingerprint**, not tenant slug.

**`AppDbContext`:**

- Design-time constructor: `AppDbContext(DbContextOptions<AppDbContext> options)` — migrations only.
- Runtime constructor: `AppDbContext(options, ICurrentTenantAccessor)` with `[ActivatorUtilitiesConstructor]`.

See `REGKASSE_AI_ONBOARDING.md` (Scoped service resolution, License service architecture).

---

## Troubleshooting

### `Cannot resolve scoped service from root provider`

| Item | Detail |
|------|--------|
| **Symptom** | `InvalidOperationException` for `ICurrentTenantAccessor` when a singleton calls `IDbContextFactory.CreateDbContext()` |
| **Cause** | Factory activator runs on root provider; scoped tenant accessor unavailable |
| **Fix** | `IServiceScopeFactory.CreateScope()` then resolve factory/context from `scope.ServiceProvider` |
| **Reference** | `backend/Services/LicenseService.cs` |

### Wrong tenant data visible

| Symptom | Check |
|---------|--------|
| Sees another tenant’s rows | JWT `tenant_id` vs host slug; dev header stale in `localStorage` |
| Empty lists | Accessor tenant UUID mismatch; missing `tenants` row for slug |
| Super Admin sees only platform/ambient data | Expected until impersonation; use impersonate API |

**Fix (dev):** clear `dev_tenant_id`, re-select tenant in FA header switcher, re-login.

### `404` on valid id

Often **correct isolation** — id belongs to another tenant. Verify `tenant_id` on row with `IgnoreQueryFilters()` in admin tooling only.

### Impersonation fails with `400`

Tenant may be `suspended`, `deleted`, or `isActive=false`. Check `GET /api/admin/tenants/{id}`.

### Subdomain does not resolve tenant

| Check | Action |
|-------|--------|
| `tenants.slug` matches host first label | `dev.localhost` → slug `dev`, not `dev` |
| Hosts file for `*.regkasse.local` | Use `dev.regkasse.local` or dev header |
| `admin` host | Maps to platform sentinel (`platform`); Development remaps to `dev` |

### CORS errors with `*.localhost` API host

`*.localhost` is not in `IsLocalDevelopmentDomain`. Prefer `localhost:5184` + `X-Tenant-Id` for browser API tests.

### Migration fails on `tenant_id`

- Ensure `tenants` seed migration ran first
- Check FK conflicts before NOT NULL without default
- Review `backend/Migrations/` for wave order

### Tests

```bash
dotnet test backend/KasseAPI_Final.Tests/KasseAPI_Final.Tests.csproj \
  --filter "FullyQualifiedName~TenantIsolation"
```

---

## Super Admin Tenant Management UI (FA)

Operator UI is **German**; routes and code identifiers are **English**. Full detail: [`TENANT_MANAGEMENT.md`](TENANT_MANAGEMENT.md).

### Screenshots (place assets under `docs/images/tenant-management/`)

| Screenshot | Route / component |
|------------|-------------------|
| ![Tenant list](images/tenant-management/fa-tenant-list.png) | `/admin/tenants` — list, create, suspend, impersonate |
| ![Tenant detail users](images/tenant-management/fa-tenant-detail-users.png) | `/admin/tenants/{id}?tab=users` — `TenantDetailUsersTab` |
| ![Tenant detail license](images/tenant-management/fa-tenant-detail-license.png) | `/admin/tenants/{id}?tab=license` — `LicenseManager` |
| ![Super Admin selector](images/tenant-management/fa-super-admin-selector.png) | `/admin` — `SuperAdminTenantSelector` when no mandant context |

### Primary surfaces

| Surface | Path | Feature module |
|---------|------|----------------|
| Tenant list & CRUD | `frontend-admin/src/app/(protected)/admin/tenants/page.tsx` | `features/super-admin/` |
| Tenant detail (tabs) | `frontend-admin/src/app/(protected)/admin/tenants/[tenantId]/page.tsx` | overview, users, registers, license, settings |
| Delete preparation | `frontend-admin/src/app/(protected)/admin/tenants/[tenantId]/delete-preparation/page.tsx` | dependency table, archive / hard-delete |
| Create tenant | `CreateTenantModal` | slug check, `grantTrialLicense`, provisioning success |
| Platform home | `SuperAdminTenantSelector` | impersonate active tenants; link to tenant management |
| Impersonation | `ImpersonationRedirectOverlay` | production subdomain handoff — [`IMPERSONATION_FLOW.md`](IMPERSONATION_FLOW.md) |

### API boundaries

| Operation | Endpoint | Auth |
|-----------|----------|------|
| List / CRUD / impersonate | `/api/admin/tenants` | `SuperAdmin` |
| Tenant users | `/api/admin/tenants/{id}/users`, `…/users/assign`, `…/role` | `user.manage` / `SuperAdmin` |
| Tenant mandant license | `/api/admin/tenants/{id}/license/*` | `SuperAdmin` |
| Billing license sales | `/api/admin/billing/license-sales/*` | `SuperAdmin` |
| Manager billing extend | `POST /api/admin/license/extend` | `settings.manage` + tenant JWT |
| Manager mandant license (legacy) | `GET/POST /api/admin/license/mandant/*` | `license.manage` |
| Dev switcher list | `GET /api/tenants/switcher` | authenticated; scoped by role |

See [`BILLING_TENANT_LICENSE.md`](BILLING_TENANT_LICENSE.md) for billing key format and service split.

---

## License display for different roles

Two license types must not be conflated — see [`LICENSE_SYSTEM.md`](LICENSE_SYSTEM.md).

| License type | German UI | FA location | API |
|--------------|-----------|-------------|-----|
| **Deployment** | Server-Lizenz (On-Premise) | `/admin/license` | `/api/admin/license/*` |
| **Tenant (Mandant)** | Mandantenlizenz | Tenant list/detail; Manager header | `tenants.license_*`, `/api/admin/tenants/{id}/license` |
| **Billing sale** | Lizenzverkauf | Super Admin billing UI | `/api/admin/billing/license-sales/*`; Manager extend: `POST /api/admin/license/extend` |

| Role / host | Deployment in header | Mandant in header | Expiry banner |
|-------------|---------------------|-------------------|---------------|
| Super Admin on `admin.*` (no impersonation) | Hidden | Hidden (`suppressLicenseWarnings`) | Hidden |
| Super Admin impersonating | Hidden | Via tenant context APIs | Hidden for SA user |
| Manager on `{slug}.*` | `/admin/license` only (Server-Lizenz) | `LicenseStatusIndicator` (Mandantenlizenz, always when valid) | `LicenseExpiryBanner` mandant grace |

Components:

- `frontend-admin/src/components/admin-layout/LicenseStatusIndicator.tsx`
- `frontend-admin/src/components/admin-layout/LicenseExpiryBanner.tsx`
- `frontend-admin/src/components/admin-layout/TenantBadge.tsx`
- `frontend-admin/src/features/tenant/hooks/useHeaderTenantLicense.ts`

---

## Tenant switcher behavior

### Production

- Tenant context from **subdomain** (and JWT `tenant_id` after login). No dev dropdown.
- Super Admin on `admin.regkasse.at` uses **impersonation** or platform pages (`/admin/tenants`, `/admin/license`) until a mandant JWT context exists.

### Development (`HeaderDevTenantSwitch`)

Visible only when `NODE_ENV === 'development'`.

```text
GET /api/tenants/switcher
  → SuperAdmin: all tenants (includeDeleted=false by default)
  → Others: active memberships only
  → persistTenantSlugAndRefresh(slug) → localStorage dev_tenant_id + reload
```

**UX:** search (name/slug/email), status icons (🟢/🟡/🔴/⚫), owner admin line, mandant license tag, no-admin confirmation for Super Admin.

Implementation:

- `frontend-admin/src/features/auth/components/HeaderDevTenantSwitch.tsx`
- `frontend-admin/src/features/tenancy/hooks/useTenantListForSwitcher.ts`
- `frontend-admin/src/features/super-admin/utils/tenantHeaderSwitcher.ts`
- `backend/Controllers/TenantsController.cs`

![Dev header switcher](images/tenant-management/fa-header-tenant-switcher.png)

---

## Known gaps and roadmap

| Item | Status |
|------|--------|
| Single POS UI hosts (`pos` / `api`) reserved in `TenantHostNames` | ✅ Done — also blocked in `TenantSlugSuggestions.IsValidSlug` |
| Production POS fixed API base `https://api.regkasse.at/api` | Target |
| Production impersonation handoff | Prefer FA session / documented handoff; POS remains `pos.regkasse.at` with JWT tenant — do not treat `{slug}.regkasse.at` as POS entry (see [`POS_PRODUCTION_ARCHITECTURE.md`](POS_PRODUCTION_ARCHITECTURE.md)) |
| `AuditLog.impersonated_by` (or metadata) for impersonation | Not implemented |
| JWT `tenant_id` ↔ host subdomain enforcement middleware | Not implemented (less relevant when POS/API hosts are reserved non-slugs) |
| Cross-tenant SaaS metrics API | Not implemented |
| All domain entities on `ITenantEntity` | Mostly complete for business tables; platform Identity / `tenants` remain non-tenant-scoped |
| Customer websites (`frontend-sites`) + `TenantDomain` | Implemented — custom Host → slug via `ITenantDomainService`; FA `/settings/website` (`website.manage`) |

When implementing security middleware, add tests to `TenantIsolationTests` and update this section.

---

## Related documentation

| Document | Content |
|----------|---------|
| `docs/IGNORE_QUERY_FILTERS_POLICY.md` | When `IgnoreQueryFilters()` is allowed vs forbidden |
| `docs/POS_PRODUCTION_ARCHITECTURE.md` | **Single POS UI** production hosts, JWT tenant, dev URLs |
| `docs/DIGITAL_SERVICES.md` / `docs/ONLINE_ORDERS.md` | Website/app generators + non-fiscal online orders |
| `frontend-sites/README.md` | Shared tenant storefront runtime (`/[slug]`) |
| `docs/TENANT_MANAGEMENT.md` | FA tenant CRUD, users, switcher, provisioning |
| `docs/CUSTOMER_ONBOARDING.md` | Onboarding wizard, rollback, welcome email |
| `docs/USER_MANAGEMENT.md` | Platform vs tenant users, direct create, reset |
| `docs/WORKING_HOURS.md` | Website/app hours only (never POS/FA) |
| `docs/CASH_REGISTER_LIFECYCLE.md` | RKSV decommission, Schlussbeleg |
| `docs/LICENSE_SYSTEM.md` | Deployment vs Mandant license, FA badges/banners |
| `docs/CHANGELOG_TENANT_MANAGEMENT.md` | Dated tenant/license FA changes |
| `docs/CHANGELOG_RECENT.md` | Cross-cutting recent engineering changes |
| `docs/IMPERSONATION_FLOW.md` | Super Admin impersonation redirect and token handshake |
| `docs/README.md` | Documentation index |
| `REGKASSE_AI_ONBOARDING.md` | AI brief, dev setup, API headers |
| `AGENTS.md` | Agent rules, multi-tenant summary |
| `backend/README.md` | Backend quick start, middleware paths |
| `frontend-admin/README.md` | Admin setup, Super Admin UI, tenant switching |
| `frontend-admin/docs/api-contract.md` | Admin API modules + tenant reference |
| `ai/02_DATABASE_CONTRACT.md` | Schema + migration waves |
| `ai/05_SECURITY_COMPLIANCE.md` | Security guarantees (Turkish) |
| `ai/01_BACKEND_CONTRACT.md` | Backend contract summary |
