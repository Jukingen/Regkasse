# Secret rotation

Operator procedure for rotating the JWT signing key, FinanzOnline credentials, and per-tenant Fiskaly BYOK keys. This is a runbook for the current implementation. It is not a legal RKSV or FinanzOnline compliance certificate.

**Last updated:** 2026-12-23

| Related | Link |
|---------|------|
| Config and secret sources | [`../backend/CONFIGURATION.md`](../backend/CONFIGURATION.md) |
| Compose env mapping | [`DOCKER_ENV_VARS.md`](DOCKER_ENV_VARS.md) |
| Production cutover | [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) |
| Fiskaly BYOK | [`FISKALY_PRODUCTION_CUTOVER.md`](FISKALY_PRODUCTION_CUTOVER.md) · [`adr/0004-fiskaly-byok.md`](adr/0004-fiskaly-byok.md) |
| FinanzOnline cutover | [`FINANZONLINE_PROD_CUTOVER_CHECKLIST.md`](FINANZONLINE_PROD_CUTOVER_CHECKLIST.md) |
| Permissions | [`PERMISSIONS_MATRIX.md`](PERMISSIONS_MATRIX.md) |
| Logout / session revoke | [`AUTH_LOGOUT.md`](AUTH_LOGOUT.md) |

Do not write real secrets into this file, git, tickets, or chat. Use placeholders (`YOUR_NEW_JWT_SECRET`, vault refs).

---

## Current storage

| Secret | Where it lives | Encryption | Who reads it |
|--------|----------------|------------|--------------|
| JWT signing key | Host config `JwtSettings:SecretKey`. Development: `dotnet user-secrets` or env `JwtSettings__SecretKey`. Staging/Production: env / vault. Compose maps `JWT_SECRET_KEY` → `JwtSettings__SecretKey`. Tracked JSON templates omit the key. Production does not load user secrets. | Not encrypted at rest in the process environment. HMAC-SHA256 signs access JWTs and POS PIN override tokens. Minimum 32 characters. Startup fails if the key is missing or shorter. | API process only |
| FinanzOnline username / password (PIN) | Two sources. **Host:** `FinanzOnline:Session:DefaultCredential` and optional `ScopedCredentials` (env `FinanzOnline__Session__DefaultCredential__Password`). **Per tenant:** `company_settings.FinanzOnlineUsername` / `FinanzOnlinePassword`. | **Plaintext** in host env and in PostgreSQL `company_settings`. No Data Protection wrapper. | SOAP session login |
| Fiskaly BYOK API key and secret | Per tenant on `tenant_fiskaly_credentials.api_key_protected` and `api_secret_protected`. One row per `tenant_id`. SCU id and `TEST`/`LIVE` sit on the same row in clear text. | ASP.NET Core Data Protection, purpose `Regkasse.Fiskaly.TenantCredential.v1`. Ciphertext is Base64. FA and `GET /api/admin/fiskaly/credentials` return `apiKeyHint` only. | Signing / DEP for that tenant |

`AddDataProtection()` uses the host key ring. Persist that ring across container recreates. Losing it makes stored Fiskaly ciphertext unreadable until the tenant row is saved again with the plaintext key and secret.

### Which FinanzOnline source wins

`FinanzOnlineSessionCredentialResolver` starts from host `ScopedCredentials` (tenant / branch / register match) or `DefaultCredential`.

When `FinanzOnline:Connectivity:UseCompanySettings` is `true`, non-empty `company_settings` username and password fill in **only if** the host credential is missing username or password. A populated host `DefaultCredential` stays in force. Rotate the source the running host actually uses.

Production comments allow either host env credentials or `UseCompanySettings=true` plus complete `company_settings` FON columns. Confirm the live flag before rotating.

---

## Dual-key and downtime

| Secret | Dual-key / grace period | Downtime if rotated as documented |
|--------|-------------------------|-----------------------------------|
| JWT signing key | **Not implemented.** JwtBearer, `JwtAccessTokenIssuer`, and POS PIN override validation each load one `IssuerSigningKey`. There is no previous-key list. | Access JWTs signed with the old key fail immediately after every API instance restarts on the new key. Refresh tokens are opaque database rows, not JWTs, so a still-valid refresh can mint a new access token. Users whose refresh fails must sign in again. POS PIN override tokens (2 minutes) fail until a new PIN verify. |
| FinanzOnline | No dual credential. One username/password pair per resolved source. | POS sales continue. FON SOAP login fails until the stored PIN matches BMF. Outbox rows retry. |
| Fiskaly BYOK | No dual key on the tenant row. Save replaces ciphertext. | Other tenants are unaffected. That tenant cannot sign until the new key authenticates. A successful `PUT` clears that tenant's credential cache and Fiskaly access-token cache. |

A mixed JWT key across API instances (rolling restart with two secrets) produces intermittent 401s. Switch every instance in one window.

Keep the JWT secret ASCII. JwtBearer builds the key with UTF-8; token issue and PIN validation use ASCII. `openssl rand -base64 32` stays inside ASCII.

---

## Who can rotate

| Secret | Super Admin | Mandanten-Admin (`Manager`) | Host operator |
|--------|-------------|-----------------------------|---------------|
| JWT signing key | No FA screen. Restart with the new env value. | No | Yes. This is a deployment secret. |
| FinanzOnline host env | No FA screen for host `DefaultCredential`. | No | Yes. Restart after the env change. |
| FinanzOnline `company_settings` | Yes. `settings.manage`. FA `/settings` (full settings form) → `PUT /api/company/settings`. Onboarding: `PUT /api/admin/tenants/{tenantId}/company-settings`. | **No write.** Manager has `settings.view` and `finanzonline.manage`, not `settings.manage`. FA `/settings` is read-only for Manager. `PUT /api/finanzonline/config` (`finanzonline.manage`) updates URL, username, and flags. It does **not** accept a password. | Direct SQL is out of band and skips audit. Prefer the API. |
| Fiskaly BYOK | Yes. `cash_register.manage`. Ambient tenant: `PUT /api/admin/fiskaly/credentials`. Onboarding: `PUT /api/admin/tenants/{tenantId}/fiskaly-credentials`. | Yes, own tenant, `cash_register.manage`. FA `/settings`. | Host `Fiskaly:ApiKey` is Development fallback only. Production signing does not use it. |

Cashier and other POS roles cannot rotate these secrets. Cross-tenant access returns HTTP 404.

---

## Audit logging

| Action | What is recorded | What is not recorded |
|--------|------------------|----------------------|
| JWT env change | Host / deploy logs only. The API does not write an audit row for `JwtSettings:SecretKey`. | The secret value |
| `PUT /api/company/settings` | `COMPANY_SETTINGS_UPDATE` with RKSV header snapshot (`CompanyName`, address, tax number, phone, email, website). | The FON password. The snapshot omits FON fields. |
| Onboarding `PUT .../company-settings` | `COMPANY_SETTINGS_UPDATE` with company name / address / tax number. | The FON password |
| `PUT /api/admin/fiskaly/credentials` | `FISKALY_CREDENTIALS_SET` / `FiskalySettingsChanged`. Old/new `apiKeyHint`, SCU id, environment, `isActive`. | API key and secret plaintext |

`AuditLogPersistenceSanitizer` redacts property names such as `password`, `SecretKey`, and `apiKey` if they appear in audit JSON. Callers still must not pass secrets into audit payloads.

After a JWT rotation, confirm login and refresh in API logs. After FON or Fiskaly rotation, confirm the matching FA audit row (`audit.view`).

---

## 1. Rotate the JWT signing key

**Impact:** every outstanding access JWT becomes invalid after restart. Refresh can recover a live session. Plan a short auth blip. There is no grace window.

### Before

1. Generate a new secret of at least 32 ASCII characters:

```bash
openssl rand -base64 32
```

2. Store the current value in the host secret store so rollback is possible.
3. Notify operators that POS and FA may bounce through refresh or login.

### Procedure

1. Set the new value on **every** API instance:
   - Compose: `JWT_SECRET_KEY` in `.env.production` (gitignored).
   - Process env: `JwtSettings__SecretKey`.
   - Local Development: `dotnet user-secrets set "JwtSettings:SecretKey" "YOUR_NEW_JWT_SECRET"` in `backend/`.
2. Restart the API so JwtBearer loads the new key. Startup fails if the value is missing or shorter than 32 characters.
3. Confirm health:

```bash
curl -sS https://api.regkasse.at/api/health
```

4. Sign in on FA and POS. Confirm `POST /api/Auth/login` returns 200 and a later `POST /api/Auth/refresh` succeeds.
5. Confirm an old access token is rejected (401) and that refresh issues a working token.
6. Confirm a POS PIN override still works after a fresh PIN verify (`docs/POS_PIN_OVERRIDE.md`).
7. Destroy the old secret in the store after the soak window. Keep it only as long as rollback requires.

### Expected outcome

- New logins and refreshes succeed.
- Access tokens issued before the restart fail signature validation.
- Refresh tokens remain valid until expiry, revoke, or reuse detection.

### Rollback

1. Restore the previous `JWT_SECRET_KEY` / `JwtSettings__SecretKey`.
2. Restart every API instance.
3. Tokens issued under the failed new key stop working. Clients refresh or sign in again.

Force logout (`POST` session terminate / Super Admin force-logout) is optional. It revokes refresh rows if the old key leaked and stolen refresh tokens must die with the JWT rotation. See [`AUTH_LOGOUT.md`](AUTH_LOGOUT.md).

---

## 2. Rotate FinanzOnline credentials

POS payment and receipt signing do not call FON on the sale path. Failed SOAP stays in the outbox and retries. Rotate one tenant (or the host default) at a time.

Change the PIN in FinanzOnline first, then write the same PIN into Regkasse immediately. The reverse order makes SOAP fail until BMF accepts the new PIN.

### 2a. Per-tenant `company_settings` (UseCompanySettings, host password empty)

**Who:** Super Admin with ambient tenant, or Super Admin onboarding for that `tenantId`.

1. In FinanzOnline, set the new Webservice PIN for that participant.
2. FA `/settings` as Super Admin (`settings.manage`). Enter the new PIN and save. That calls `PUT /api/company/settings` with `finanzOnlinePassword`.
3. Or onboarding API:

```http
PUT /api/admin/tenants/{tenantId}/company-settings
```

Send `finanzOnlinePassword` only when rotating. An empty password leaves the stored value unchanged on the onboarding path. `PUT /api/company/settings` writes the password when the field is non-null.

4. Probe as that tenant:

```http
GET /api/admin/finanzonline-readiness
POST /api/FinanzOnline/test-connection
```

5. Confirm `GET /api/admin/finanzonline-outbox` drains. Retry failed rows with `finanzonline.submit` if needed (`POST /api/admin/finanzonline-outbox/{id}/retry`).

**Expected outcome:** session login succeeds with the new PIN. Sales on POS stay available. Outbox backlog clears.

**Rollback:** set the previous PIN in FinanzOnline if BMF still accepts it, then save that PIN again on `company_settings`. If BMF already invalidated the old PIN, only the new PIN works.

### 2b. Host `DefaultCredential` / `ScopedCredentials`

**Who:** host operator.

1. Change the PIN in FinanzOnline.
2. Update env, for example `FinanzOnline__Session__DefaultCredential__Password`, or the matching `ScopedCredentials` entry.
3. Restart the API so configuration reloads.
4. Run the same readiness and outbox checks as in 2a.

**Expected outcome:** SOAP uses the new host PIN. If host username and password are both set, changing `company_settings` alone does not rotate the live credential.

**Rollback:** restore the previous env value and restart.

### Manager note

Mandanten-Admin can view FON status (`finanzonline.view`) and submit/retry (`finanzonline.submit`). Password rotation on `company_settings` needs Super Admin `settings.manage`.

---

## 3. Rotate Fiskaly BYOK keys

Each mandant owns its Fiskaly organization. Rotate one tenant. Other tenants keep signing.

Create the new API key in that tenant's Fiskaly dashboard **before** revoking the old key. Save the new pair in Regkasse, verify signing, then revoke the old Fiskaly key.

### Procedure

1. In [https://dashboard.fiskaly.com](https://dashboard.fiskaly.com), open that mandant's organization → SIGN AT. Create a new API key and secret. Leave the current key active.
2. FA `/settings` as Mandanten-Admin or Super Admin (`cash_register.manage`). Environment stays `TEST` or `LIVE`. Paste the new API key, API secret, and the same SCU UUID. Save.
3. API equivalent (ambient tenant must be that mandant):

```http
PUT /api/admin/fiskaly/credentials
Content-Type: application/json

{
  "apiKey": "YOUR_NEW_API_KEY",
  "apiSecret": "YOUR_NEW_API_SECRET",
  "scuId": "00000000-0000-0000-0000-000000000000",
  "environment": "LIVE"
}
```

A later save may omit `apiSecret` to keep the stored ciphertext. Rotation must send the new secret.

4. Super Admin onboarding path: `PUT /api/admin/tenants/{tenantId}/fiskaly-credentials` with the same body.
5. Verify:

```http
GET /api/admin/fiskaly/credentials
```

Expect `configured: true`, the new `apiKeyHint`, and the same `scuId`. The response has no secret.

6. Sign a Nullbeleg or run the tenant TSE status probe. Confirm `GET /api/health/ready` stays Healthy in Production/Staging.
7. Revoke the old key in the Fiskaly dashboard.
8. Confirm audit `FISKALY_CREDENTIALS_SET` shows the new hint.

**Expected outcome:** that tenant signs with the new key. Cache invalidation is immediate on save (the resolver TTL is otherwise about 5 minutes). Other tenants are unchanged.

**Rollback:** `PUT` the previous key and secret again **before** the old Fiskaly key is revoked. After revoke, only a still-valid Fiskaly key can be saved.

Do not put BYOK material in `appsettings`, `.env`, or git. Host `Fiskaly:ApiKey` does not repair a Production tenant row.

If Data Protection cannot unprotect the row (lost key ring), save the credentials again from FA. Signing fails closed until that save succeeds.

---

## Security considerations

- Rotate JWT, database password, FON PIN, and Fiskaly keys independently. Do not reuse one value.
- JWT rotation is a host operation. Dual-key validation is not implemented. Treat it as an access-token cutover with refresh recovery.
- After a suspected JWT leak, rotate the signing key **and** revoke sessions / refresh tokens. Refresh tokens survive a signing-key change.
- FON passwords in `company_settings` are plaintext in PostgreSQL. Restrict DB dumps, backups, and `GET /api/company/settings` (`settings.view` returns the `CompanySettings` row, including `finanzOnlinePassword`). Prefer TLS, disk encryption, and backup ACLs already required for production.
- Fiskaly secrets are Data Protection ciphertext. Protect the key ring with the same care as the JWT secret. FA never echoes the API secret.
- Do not log PINs, API secrets, or `JwtSettings:SecretKey`.
- Super Admin JWT rotation does not go through FA. Record the change in the host change log (who, when, which environment). The application audit log will not show it.
- Production Fiskaly rotation is per tenant. A shared host key is not the production signing path.

---

## Quick checklist

- [ ] New secret stored in the vault; old secret retained for rollback only
- [ ] JWT: all API instances restarted on the same key; login + refresh verified
- [ ] FON: BMF PIN changed; matching host env or `company_settings` updated; readiness + outbox checked
- [ ] Fiskaly: new key saved for that tenant; `apiKeyHint` changed; sign probe passed; old Fiskaly key revoked
- [ ] Audit / deploy record written; secrets absent from tickets and chat
