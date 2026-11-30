# Local Staging simulation (for the BMF TEST E2E)

> **Legal notice:** Operational guidance only. It is not legal advice and does not state that the system is RKSV, BMF, or FinanzOnline compliant.

**Purpose:** Run a Staging-like API on a developer machine (Windows, PowerShell) so the BMF TEST E2E checklist ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md), [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md)) can be rehearsed without a cloud host. It is **not** the cloud Staging environment: no TLS, no host/tenant match, no secure cookies, no deploy webhooks.

**Last updated:** 2026-11-29

**Files**

| File | Role |
|------|------|
| `backend/appsettings.Staging.json` | Local config (gitignored). Created by the init script. |
| `scripts/init-staging-local-config.mjs` | Builds that file from `backend/appsettings.Staging.example.json`. |
| `scripts/run-staging-local.ps1` | Guards, builds, optionally migrates, starts Redis, the API, and the web apps. |

---

## 1. Read this first: Staging loads your user secrets, last

In Staging the API adds `dotnet user-secrets` **after** all other configuration sources (`ApplicationHost.CreateWebApplication`). They therefore override environment variables and command-line arguments. The Development secrets store holds the Development `ConnectionStrings:DefaultConnection`, so a plain Staging run uses the **Development database** (`kasse_db`) and everything queued in it, including FinanzOnline outbox rows. **No environment variable can prevent this.**

The run script avoids it by compiling the API with its own secrets id, `regkasse-local-staging`, whose store is separate and empty. It refuses to start unless that id is what was compiled in (`-CheckOnly` shows this without starting anything).

Consequences:

- Fiskaly keys and other values in the Development store do **not** apply here. Put what you need into the Staging store: `dotnet user-secrets set "Key" "Value" --id regkasse-local-staging`.
- Building with this script and building for Development alternate the compiled id, so the API rebuilds when you switch.
- `%APPDATA%\Regkasse\license.dat` is shared by every run on this machine. A Staging run can create or replace it (the key is machine-based, not environment-based).

---

## 2. One-time setup

Prerequisites: PostgreSQL (local), Node 22+, .NET 10 SDK, `dotnet-ef`, Docker (for Redis).

```powershell
# 1. A dedicated database. The init script and the run script refuse kasse_db.
psql -h localhost -U postgres -c "CREATE DATABASE kasse_staging"

# 2. Create backend/appsettings.Staging.json from the example (never overwrites without -Force).
$env:LOCAL_STAGING_DB_PASSWORD = '<your local postgres password>'
.\scripts\run-staging-local.ps1 -Init -CheckOnly

# 3. Apply migrations to the empty database and start Redis, without starting the API.
.\scripts\run-staging-local.ps1 -Migrate -StartRedis -NoBackend
```

Outside Development the API refuses to start with pending migrations, so step 3 is required on a fresh database and after pulling new migrations.

**A fresh database cannot start the API yet (Development or Staging).** Seeding the default SuperAdmin attaches it to the demo `dev` tenant, and the demo category seed uses the `platform` sentinel tenant. Both rows used to come from migrations that were squashed away (`backend/Migrations/_archive/2026-10-28`), and the Development tenant seed runs *after* the step that needs them. Symptoms, in order: `Dev tenant not found. Cannot assign default/platform membership.`, then a foreign-key violation on `categories`. This is a repository issue, not a local one.

Workaround used for the verification: copy those two rows from an already initialized database (read-only on the source). Not-null, non-secret columns only; no license key or foreign-key columns:

```powershell
$cols = 'id,"Name","Slug",created_at,is_active,status,license_grace_period_used_days,license_activation_count,operation_mode,trial_reminder_7d_sent,trial_reminder_3d_sent,trial_reminder_1d_sent'
foreach ($slug in 'dev','platform') {
  psql -h localhost -U postgres -d <source_db> -c "\copy (select $cols from tenants where ""Slug"" = '$slug') to 'tenant-$slug.csv' with csv"
  psql -h localhost -U postgres -d kasse_staging -c "\copy tenants ($cols) from 'tenant-$slug.csv' with csv"
}
```

Delete the CSV files afterwards.

What the init script changes versus the example (everything else is kept, including `FinanzOnline:Mode=Test`, `Registrierkassen:EnableRealTestSubmission=true`, `TransmissionQuery:EnableRealTestQuery=true`, `RksvSubmission:ClientKind=Real`):

| Setting | Local value | Why |
|---------|-------------|-----|
| `ConnectionStrings:DefaultConnection` | `kasse_staging` on localhost | Isolation from `kasse_db` |
| `JwtSettings:SecretKey` | random 64 characters | Required, 32+ |
| `Auth:RequireTenantHostMatch`, `AuthCookies:Secure` | `false` | Plain HTTP on localhost only |
| `AllowedHosts`, `Cors:AllowedOrigins` | localhost | The example lists only the cloud hosts |
| `Redis:ConnectionString` | `localhost:6379` | Docker container `regkasse-staging-redis` |
| `FinanzOnline:Session:DefaultCredential` | `__FILL_*__` placeholders | Real TEST credentials are not available yet |
| `Backup:*` | worker and schedule off, `RetentionPolicyMode=ReportOnly` | Linux paths in the example; see §6 |
| `FinanzOnlineOutbox`, `FinanzOnlineRetryJob` | `Enabled=false` | Nothing is sent to BMF until credentials exist |
| Logging | `FinanzOnline.TransportStartup=Information`, cache category `Warning` | See §3 |

---

## 3. Run and verify

```powershell
.\scripts\run-staging-local.ps1 -StartRedis            # API only, http://localhost:5184
.\scripts\run-staging-local.ps1 -StartRedis -Admin -Pos # also FA and POS web in new windows
```

Verify before anything else:

1. **Database.** The first console line is `[DbDiagnostic] Resolved DefaultConnection (masked): …Database=kasse_staging…`. If it shows any other database, stop the API immediately. Cross-check: `select datname, count(*) from pg_stat_activity where datname like 'kasse%' group by 1;` must list only `kasse_staging`.
2. **FinanzOnline settings.** Look for `FinanzOnline startup snapshot:` (logger `FinanzOnline.TransportStartup`). Expected: Test mode label, `SessionUseSimulation=False`, `RegistrierkassenUseSimulation=False`, `TransmissionQueryUseSimulation=False`, `RegistrierkassenEnableRealTestSubmission=True`, `TransmissionQueryEnableRealTestQuery=True`, and `OutboxEnabled=False` for now. The example's logging hides this line (category name), which is why the init script enables it.
3. **Health.** `GET http://localhost:5184/health/live` and `/health/ready` return 200.
   - Observed on 2026-11-29: `/health/ready` is `Healthy` with `database`, `tse-fiscal-config` ("Production-safe", Staging host), `finanzonline` ("configured for real transport") and `cache` all `Healthy`, and `releaseStage` `staging`.
   - `/health/finanzonline` returns HTTP 200 with `overallStatus` `Unhealthy`, `transportMode` `AllReal`, `realTestSubmissionPossible` `false`, and exactly one finding, `FO_READINESS_OUTBOX_DISABLED`. That is the intended state while the workers are off; it clears after §4 step P4.

Observed once during that start, non-fatal: `Elmah retention sweep failed … relation "elmah_error" does not exist` (the table is not created by the EF migrations).

Stop the API with Ctrl+C. Stop Redis with `docker stop regkasse-staging-redis`.

---

## 4. Running the BMF TEST E2E checklist locally

Once the two sentinel tenants exist (§2), a Staging start seeds roles and the default SuperAdmin (`admin@admin.com`, see `backend/Data/UserSeedData.cs`; startup logged `Database seeding completed successfully`). It creates **no business tenant, cash register, or TSE**, and the Development demo seed does not run. Login itself was not tested. `TwoFactorAuth:Enabled=true` in the example, so the SuperAdmin login may require TOTP ([`AUTH_TWO_FACTOR.md`](AUTH_TWO_FACTOR.md)). These steps are not verified in this setup.

| Checklist step | Local version |
|----------------|---------------|
| P1 TEST webservice user | Get **tid, benid, pin, HerstellerId** (contacts: [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) §1). Put them into `backend/appsettings.Staging.json` under `FinanzOnline:Session:DefaultCredential` (gitignored; never commit). |
| P2 register + SCU registered in FinanzOnline TEST | Unchanged; done in FinanzOnline, not locally. |
| P3 dedicated TEST register | Create a tenant and a register in FA (`http://localhost:3000` with `-Admin`). Signing needs Fiskaly TEST credentials for that tenant (per-tenant, or in the Staging secrets store). Not covered here. |
| P4 configuration | Already in the local file. **Enable the workers only now:** set `FinanzOnlineOutbox:Enabled` and `FinanzOnlineRetryJob:Enabled` to `true` in the file, restart. The script refuses to start with enabled workers and `__FILL_*__` placeholders. |
| P5 startup and health | §3 above. |
| Part A / Part B | Same steps. Use `http://localhost:5184` instead of `api.staging.regkasse.at` in the API examples. |
| Pass rule | Outbox `ProtocolSuccess` with `Mode=TEST`, receipt card `Verified`, **and** the log line `RKSV FinanzOnline belegpruefung submit … mode=Test … endpointHost=finanzonline.bmf.gv.at`. |

---

## 5. Limitations

- **No real BMF calls without real credentials.** With the placeholders and both workers off, nothing is sent. Do not enable the workers before the credentials are real.
- **Queued rows are processed as soon as the worker is on.** With `Mode=Test` and `EnableRealTestSubmission=true`, any pending Startbeleg/Jahresbeleg in the connected database is sent to BMF TEST. That is why the database must be `kasse_staging`.
- No TLS, no `Auth:RequireTenantHostMatch`, no secure cookies, no deploy webhooks, no backup run.
- No Development `X-Tenant-Id` tenant switching; the tenant comes from the login token.
- POS and FA web apps are started but were **not** exercised in this setup.
- The BMF endpoint must be reachable from this machine.

## 6. Problems found while building this

| Finding | Status |
|---------|--------|
| `appsettings.Staging.example.json` sets `Backup:ArtifactRetentionDays` without `RetentionPolicyMode`; the options validator rejects it (`Backup:ArtifactRetentionDays must not be set when Backup:RetentionPolicyMode=Disabled`), so the **example alone does not start**. | Patched in the local file only (`ReportOnly`, as in the Production example). The committed example is not changed. |
| The example's logging hides the `FinanzOnline startup snapshot:` line that the checklist and runbook ask Ops to read. | Fixed in the local file. The checklist and runbook still describe a line the example config does not show. |
| The comment on `ShouldAddUserSecretsAfterDefaultHostConfig` says secrets are added "before environment variables". They are added after. | Not changed. |
| A fresh database cannot start the API: the `dev` and `platform` tenants are no longer created by migrations (§2). | Worked around locally by copying the two rows. Needs a repository fix (seed them before the user seed, or restore them in a migration). |

## 7. Cleanup

```powershell
docker rm -f regkasse-staging-redis
psql -h localhost -U postgres -c "DROP DATABASE kasse_staging"
Remove-Item backend\appsettings.Staging.json
# An older file, if one existed, was kept as backend\appsettings.Staging.backup-<timestamp>.json (gitignored).
```
