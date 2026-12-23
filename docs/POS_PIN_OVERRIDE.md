# POS tenant PIN override

A tenant-wide 4-digit PIN grants a short-lived override for selected POS admin actions. The default PIN is `1034`. Only a hash is stored in `tenant_settings` under `PosPin:Hash`. The plaintext PIN is never returned by the API.

Mandanten-Admin (`Manager`) manages the PIN at `/settings/pos-pin` (`settings.view` read, `pos.ui.manage` write). Required actions are stored under `PosPin:RequiredActions`. Attempt limit and lockout duration are stored under `PosPin:MaxAttempts` and `PosPin:LockoutMinutes`.

**Related:** [`POS_FEATURE_FLAGS.md`](POS_FEATURE_FLAGS.md) (`EnablePinOverride` hides the POS UI only) · [`FEATURE_FLAGS.md`](FEATURE_FLAGS.md)

---

## POS flow

1. After login, POS loads `GET /api/pos/pin/config` and stores `requiredActions` (`frontend/services/posPin/posPinSession.ts`).
2. A gated cashier action calls `ensurePosPinOverride(action, description)`. If the action is not required, or a live override token exists, the call continues.
3. Otherwise POS prompts for the 4-digit PIN and posts `POST /api/pos/pin/verify` with `{ pin, action }`.
4. Success stores the 2-minute JWT in memory and sends it as `X-Pos-Pin-Override` on later gated requests.
5. While the token is live and `EnablePinOverride` is on, POS shows **PIN aktiv** with a countdown (`PosPinActiveBadge` in the tab header, `PosPinActiveRibbon` in the root layout). The indicator disappears when the token expires.
6. Wrong PIN returns HTTP 401 `POS_PIN_WRONG` and remaining attempts. After the tenant attempt limit, verify returns HTTP 429 `POS_PIN_LOCKED`.
7. `GET /api/pos/pin/status` returns lock state without requiring the PIN.

The override token lifetime is `PosPinService.TokenLifetime` (2 minutes). The token is bound to the cashier user and tenant. FA `app_context=admin` requests are not PIN-gated.

---

## API

| Call | Who | Result |
|------|-----|--------|
| `GET /api/admin/pos-pin` | Manager / SuperAdmin, ambient tenant | `{ isSet, isDefault, requiredActions }` |
| `PUT /api/admin/pos-pin` | `pos.ui.manage` | Body `{ newPin }`. Four digits. |
| `POST /api/admin/pos-pin/reset` | `pos.ui.manage` (Manager) or `system.critical` (SuperAdmin). Tenant from JWT, not the body. | Restores the default PIN for the ambient tenant only. Cross-tenant access is HTTP 404. Cashier is HTTP 403. |
| `PUT /api/admin/pos-pin/required-actions` | `pos.ui.manage` | Body `{ requiredActions: string[] }` |
| `GET /api/admin/pos-pin/config` | Manager / SuperAdmin, ambient tenant | `{ maxAttempts, lockoutMinutes }`. Defaults 5 / 5. |
| `PUT /api/admin/pos-pin/config` | `pos.ui.manage` | Body `{ maxAttempts, lockoutMinutes }`. `maxAttempts` 3–10, `lockoutMinutes` 1–30. |
| `GET /api/admin/pos-pin/audit` | `settings.view` | Filtered PIN verify log. Query: `from`, `to`, `userId`, `action`, `success`, `page`, `pageSize` (max 100). Response: `{ items, totalCount, page, pageSize }`. |
| `GET /api/pos/pin/config` | POS JWT | `{ requiredActions }` |
| `GET /api/pos/pin/status` | POS JWT | `{ isLocked, remainingAttempts, lockoutRemainingSeconds, lockoutDurationSeconds }`. No PIN required. |
| `POST /api/pos/pin/verify` | POS JWT | Body `{ pin, action? }`. Success returns a 2-minute JWT (`scope=pos:pin-override`). Failure is HTTP 401 with `errorCode=POS_PIN_WRONG` plus remaining attempts. Failures at the tenant `PosPin:MaxAttempts` limit lock for `PosPin:LockoutMinutes` (HTTP 429, `errorCode=POS_PIN_LOCKED`). Defaults are 5 attempts and 5 minutes. |

`POST /api/pos/pin/verify` also uses the HTTP `auth` rate-limit policy (5 requests / minute per IP and path). That limiter is separate from the per-cashier lockout in `pos_pin_attempts`.

PIN-gated routes use `[PosPinOverride]`. Authorization succeeds when the caller already has the route permission, or when the override token is valid (signature, expiry, `scope=pos:pin-override`, user, tenant). A missing permission and a missing or invalid token return HTTP 403 `POS_PIN_REQUIRED`. Non-gated routes keep `[HasPermission]` only.

Missing or expired override on a required action returns HTTP 403 `POS_PIN_REQUIRED`.

---

## Config (`tenant_settings`)

| Key | Meaning | Default |
|-----|---------|---------|
| `PosPin:Hash` | PIN hash. Created on first use from default `1034` | Hash of `1034` |
| `PosPin:RequiredActions` | Actions that need the override | All listed actions when the row is missing |
| `PosPin:MaxAttempts` | Failed verifies before lockout | 5 (allowed 3–10) |
| `PosPin:LockoutMinutes` | Lockout length | 5 (allowed 1–30) |

---

## Audit and attempt storage

Verify attempts write `audit_logs` as `POS_PIN_VERIFIED` / `POS_PIN_FAILED` (`AuditEventType` 156 / 157). The PIN is not stored.

Failed-attempt counts and lockout expiry live in `pos_pin_attempts` (one row per tenant and cashier). `FailedCount` expires after `PosPin:LockoutMinutes` from `LastFailedAtUtc`. `LockedUntilUtc` is stored in UTC. The state survives API restarts and is shared across instances.

---

## Default required actions

On a live host, a missing `PosPin:RequiredActions` row means every listed action requires the PIN: Nullbeleg, Startbeleg, Tagesabschluss (`tagesbeleg`), Monatsbeleg, Jahresbeleg, special-receipt reads, cash-register open/close, storno, refund, and discount above limit.

Automatic shift auto-open and auto-close stay ungated so login and logout keep working.

Mapped live routes include `/api/rksv/special-receipts/*`, `POST /api/pos/shift/start|end|daily-closing`, `POST /api/CashRegister/{id}/open|close`, `POST /api/pos/storno`, `POST /api/pos/payment/storno`, and `POST /api/pos/payment/{id}/refund`.

---

## Tests

```bash
dotnet test backend/KasseAPI_Final.sln --filter "FullyQualifiedName~PosPin"
cd frontend && npx jest __tests__/posPinActiveBadge.test.tsx
```
