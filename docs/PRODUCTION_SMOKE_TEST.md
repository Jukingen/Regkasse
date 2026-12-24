# Production smoke test

**Audience:** Operators verifying a Production API after cutover or a Production deploy.  
**Last updated:** 2026-12-24  
**Script:** [`scripts/smoke-test.sh`](../scripts/smoke-test.sh)  
**Related:** [`DEPLOYMENT_SMOKE_TEST.md`](DEPLOYMENT_SMOKE_TEST.md) · [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) · [`PRODUCTION_CUTOVER_RUNBOOK.md`](PRODUCTION_CUTOVER_RUNBOOK.md)

This checklist does not create fiscal receipts. Keep `SMOKE_POS_PAYMENT=0` on a live RKSV tenant.

Do not put passwords in this file. Export them in the shell.

---

## 1. What the existing script already tests

`scripts/smoke-test.sh` is the deploy smoke used by Staging, Canary, and Production CI. `scripts/ci/backend-deploy-smoke.sh` delegates to it. `scripts/test/run-comprehensive-smoke.bat` wraps `run-comprehensive-smoke.ps1`, a local Development suite (SuperAdmin/Manager/POS login, RKSV status, Tagesabschluss, DEP export, catalog, cart, payment). That suite is not the Production gate.

| Check id | Surface | Pass criteria (existing) |
|----------|---------|--------------------------|
| `api.health.live` | `GET /api/health/live` | HTTP 200 |
| `api.health.ready` | `GET /api/health/ready` | HTTP 200 when `REQUIRE_READY=1` |
| `api.health` | `GET /api/health` | HTTP 200 or 503 with a body (CI default) |
| `api.health.ready.releaseStage` | ready JSON `releaseStage` | Matches `SMOKE_TEST_EXPECTED_STAGE` when set |
| `health.migrations` | `GET /health/migrations` | HTTP 200 and `pendingCount=0` |
| `fa.ui.login` / `pos.ui` | FA `/login`, POS `/` | Optional when `FA_BASE` / `POS_BASE` are set |
| `fa.login` | `POST /api/Auth/login` `clientApp=admin` | HTTP 200 + JWT |
| `rksv.environment` | `GET /api/rksv/environment` | HTTP 200 |
| `pos.login` / `pos.catalog` | POS login + `GET /api/pos/list` | HTTP 200 |
| `pos.status` | `GET /api/pos/status` | 200 or 404 |
| `pos.payment` | Cart + cash | Only when `SMOKE_POS_PAYMENT=1` |
| `rksv.dep_export` | `GET /api/admin/rksv/dep-export` | HTTP 200 when `REQUIRE_DEP_EXPORT=1` |

There is no `GET /api/pos/products` route. The POS catalog is `GET /api/pos/list`. A single product is `GET /api/pos/{id}`. DEP status is `GET /api/admin/rksv/dep-export/status`, not `/api/rksv/dep-export/status`.

---

## 2. Production checklist

Set `SMOKE_PRODUCTION=1` so the script requires the rows below. Cross-tenant access must return **HTTP 404**, not 403.

| Check id | Surface | Pass criteria |
|----------|---------|---------------|
| `api.health.live` | `GET /api/health/live` | HTTP 200 |
| `api.health.ready` | `GET /api/health/ready` | HTTP 200 |
| `api.health` | `GET /api/health` | HTTP 200 |
| `metrics.prometheus` | `GET /metrics` | HTTP 200 and body contains `api_requests_total` and `api_active_requests` |
| `fa.login` | `POST /api/Auth/login` | HTTP 200 and JWT (`accessToken` or `token`) |
| `auth.me` | `GET /api/Auth/me` | HTTP 200 with the admin JWT |
| `pos.catalog` | `GET /api/pos/list` with tenant A JWT | HTTP 200 |
| `tenant.isolation` | `GET /api/pos/{id}` with tenant A JWT → 200; same id with tenant B JWT → 404 | Cross-tenant miss is HTTP 404 |
| `rksv.environment` | `GET /api/rksv/environment` | HTTP 200; `environment=Production`; `hostEnvironment=Production`; `isSimulationMode=false`; `fiscalConfigLockOk=true` |
| `rksv.dep_export.status` | `GET /api/admin/rksv/dep-export/status` | HTTP 200; `environment=Production`; `isSimulated=false` |
| `auth.rate_limit` | Six rapid `POST /api/Auth/login` | Sixth response is HTTP 429 (`auth` policy: 5 / minute / IP + path) |
| `security.headers` | Response headers on `/api/health/live` | `Content-Security-Policy`, `X-Frame-Options`, `X-Content-Type-Options` present |
| `health.migrations` | `GET /health/migrations` | HTTP 200 and `pendingCount=0` |

`/metrics` is anonymous but IP-allowlisted outside Development (loopback + RFC1918 unless `Monitoring:Prometheus:AllowedCidrs` is set). Run the metrics check from the API host or the scrape network. A GitHub-hosted runner often gets HTTP 403.

The rate-limit probe runs last and uses a dummy identifier so it does not lock the smoke operator account. It sends six `POST /api/Auth/login` calls and requires the sixth response to be HTTP 429. Earlier smoke logins share the same IP + path window (5 / minute), so the sixth probe is past the budget. Auth rate limiting must be enabled (`RateLimiting:Enabled=true` in Production). Wait one minute before a second smoke run.

Tenant isolation needs two mandant logins. Production ignores `X-Tenant-Id`; the JWT `tenant_id` scopes the catalog. `GET /api/pos/list` with tenant B returns tenant B's own catalog (HTTP 200). Isolation is proven by fetching tenant A's product id with tenant B's JWT.

GitHub deploy smoke leaves `SMOKE_PRODUCTION` unset so the existing CI checks stay unchanged. `/metrics` is often HTTP 403 from a hosted runner, and CI has no tenant B secrets. Run the Production checklist from the API host or the scrape network.

---

## 3. How to run

From a host that can reach the API and `/metrics`:

```bash
export API_BASE=https://api.regkasse.at
export SMOKE_PRODUCTION=1
export SMOKE_TEST_EXPECTED_STAGE=production
export REQUIRE_READY=1
export REQUIRE_MIGRATIONS=1
export REQUIRE_DEP_EXPORT=1
export SMOKE_POS_PAYMENT=0

export LOGIN_IDENTIFIER='smoke-admin'
export LOGIN_PASSWORD='YOUR_PASSWORD'
export POS_LOGIN_IDENTIFIER='smoke-cashier-a'
export POS_LOGIN_PASSWORD='YOUR_PASSWORD'

export TENANT_B_LOGIN_IDENTIFIER='smoke-cashier-b'
export TENANT_B_LOGIN_PASSWORD='YOUR_PASSWORD'

bash scripts/smoke-test.sh
echo $?   # 0 = pass
```

`SMOKE_PRODUCTION=1` expects Production host posture (`environment=Production`, rate limiting on). A Development API fails those fiscal and 429 checks.

Optional: `METRICS_BASE` if `/metrics` is scraped on a different origin. `SKIP_METRICS=1` skips the metrics check when the runner is outside the allowlist.

The script uses `curl`. JSON fields are read with `jq` when it is on `PATH`, otherwise `python3`.

Exit code `0` means every required check passed. Any `FAIL` line makes the script exit non-zero.

---

## 4. If smoke fails

1. Read the `FAIL` check id in the log / `SMOKE_SUMMARY`.
2. `api.health.ready` 503: database, fiscal lock, or Fiskaly BYOK coverage (`GET /api/health/ready`).
3. `health.migrations`: apply pending migrations with the approved job. Do not run EF `Down`.
4. `rksv.environment`: Production host must not report simulation. See [`TSE_PRODUCTION_CONFIG_LOCK.md`](TSE_PRODUCTION_CONFIG_LOCK.md).
5. `tenant.isolation` not 404: stop. Cross-tenant reads must stay 404.
6. `auth.rate_limit` not 429: confirm `RateLimiting:Enabled=true`.
7. `metrics.prometheus` 403: rerun from an allowlisted address.
8. Production does **not** auto-rollback. Follow [`PRODUCTION_CUTOVER_RUNBOOK.md`](PRODUCTION_CUTOVER_RUNBOOK.md) §3.
