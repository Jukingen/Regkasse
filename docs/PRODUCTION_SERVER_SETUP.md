# Production server setup

Single-host reference for the production Compose stack. It is the VM, Docker, DNS, and TLS path. Fiscal cutover, BMF TEST, and marketplace setup stay in [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) and the operator sequence in [`GO_LIVE_CHECKLIST.md`](GO_LIVE_CHECKLIST.md).

This file is operational. It is not a legal RKSV or FinanzOnline certificate. Do not write secrets into it.

**Last updated:** 2026-12-04

| Related | Link |
|---------|------|
| Compose file | [`../docker-compose.prod.yml`](../docker-compose.prod.yml) |
| Env template | [`../.env.production.example`](../.env.production.example) |
| App settings template | [`../backend/appsettings.Production.template.json`](../backend/appsettings.Production.template.json) |
| Compose guide | [`DOCKER_PRODUCTION.md`](DOCKER_PRODUCTION.md) · [`DOCKER_ENV_VARS.md`](DOCKER_ENV_VARS.md) |
| Readiness gate | [`DOCKER_PRODUCTION_READINESS.md`](DOCKER_PRODUCTION_READINESS.md) |
| Deploy | [`../DEPLOYMENT.md`](../DEPLOYMENT.md) |

## Recommended VM

| Item | Starting size |
|------|----------------|
| vCPU | 2 |
| RAM | 4 GB |
| Disk | 80 GB SSD |
| OS | Ubuntu 24.04 LTS |
| Region | EU/EEA |

This size fits the API, PostgreSQL, Redis, and a TLS proxy on one machine for the first hosts. The Compose file's default memory caps are API 2 GB, PostgreSQL 2 GB, and Redis 512 MB. Those three caps together are larger than 4 GB. On this VM set lower caps in `.env.production` before the first start, for example `API_MEMORY_LIMIT=1G`, `POSTGRES_MEMORY_LIMIT=1536M`, and `REDIS_MEMORY_LIMIT=256M`. Raise the VM before you turn the file defaults back on. Disk holds the Postgres volume, backup archive, and container logs. Plan a separate durable disk if the backup archive must survive replacement of this VM.

Marketing (`regkasse.at`) can stay on its own host. This guide covers `api`, `admin`, and `pos`.

## Install Docker

Use Docker Engine's Ubuntu instructions if they differ from the block below. The repository does not ship an installer.

```bash
sudo apt-get update
sudo apt-get install -y ca-certificates curl
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
sudo chmod a+r /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
sudo apt-get update
sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo docker compose version
```

Confirm the plugin prints a Compose v2 version. Do not install a second `docker-compose` v1 binary for this stack.

## Deploy docker-compose.prod.yml

From a checkout of the release commit on the VM:

```bash
cp .env.production.example .env.production
# Edit .env.production on the host. Do not commit it.
docker compose -f docker-compose.prod.yml --env-file .env.production up -d --build
docker compose -f docker-compose.prod.yml --env-file .env.production --profile admin up -d --build
docker compose -f docker-compose.prod.yml --env-file .env.production --profile pos up -d --build
```

Never add `docker-compose.override.yml` to this command. That file turns on Soft TSE and FinanzOnline simulation, and the production file is written to fail closed without it.

The API, Admin, and POS profiles publish ports on `127.0.0.1` only:

| Service | Host bind | Container port |
|---------|-----------|----------------|
| API | `127.0.0.1:5184` | 8080 |
| FA (`admin` profile) | `127.0.0.1:3000` | 3000 |
| POS (`pos` profile) | `127.0.0.1:8081` | 80 |
| PostgreSQL | `127.0.0.1:5432` | 5432 |
| Redis | `127.0.0.1:6379` | 6379 |

Sites, when sold, use the `sites` profile on `127.0.0.1:3001`.

## Environment variables

Compose reads `.env.production`. A host that does not use Compose fills the same values in `backend/appsettings.Production.json` from [`appsettings.Production.template.json`](../backend/appsettings.Production.template.json). Never commit either filled file.

Required names with no Compose default: `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB`, `JWT_SECRET_KEY`, `ADMIN_API_URL`, `POS_API_URL`.

| Value | Env var | Notes |
|-------|---------|--------|
| Database | `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_DB` | Compose builds `ConnectionStrings__DefaultConnection` as `Host=postgres;Port=5432;…`. |
| JWT | `JWT_SECRET_KEY` | Maps to `JwtSettings:SecretKey`. Generate with `openssl rand -base64 32`. |
| Fiskaly probe | `FISKALY_API_KEY`, `FISKALY_API_SECRET`, `FISKALY_SCU_ID` | Environment is hardcoded `LIVE` and the base URL defaults to `https://rksv.fiskaly.com/api/v1`. Tenant receipts use FA `/settings`, not this host key. |
| Sentry | `SENTRY_DSN_BACKEND` | Empty leaves the API SDK off. |
| Admin Sentry | `NEXT_PUBLIC_SENTRY_DSN` | Baked at FA image build, with `NEXT_PUBLIC_SENTRY_ENVIRONMENT` and `NEXT_PUBLIC_SENTRY_RELEASE`. |
| FinanzOnline | `FINANZONLINE_USERNAME`, `FINANZONLINE_PASSWORD`, `FINANZONLINE_TELEMATIK_ID`, `FINANZONLINE_HERSTELLER_ID` | TEST user first. `HerstellerId` comes from Compliance. Simulation flags in this Compose file are `false`. |
| Public origins | `ADMIN_API_URL=https://api.regkasse.at`, `POS_API_URL=https://api.regkasse.at/api` | FA and POS images read these at build time. |

Full key list: [`DOCKER_ENV_VARS.md`](DOCKER_ENV_VARS.md) and [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md) § Production Config Checklist.

## DNS

Create A or AAAA records that point at this VM:

| Name | Role |
|------|------|
| `api.regkasse.at` | API |
| `admin.regkasse.at` | FA |
| `pos.regkasse.at` | POS |

Reserved labels stay `pos`, `api`, `admin`, and `www`. A wildcard is not required for the single POS host. Tenant identity on POS comes from the JWT, not from a mandant subdomain.

`regkasse.at` and `www.regkasse.at` are the marketing site. Point them here only when this VM also serves that site.

## SSL

Terminate TLS on this host with Caddy or another reverse proxy. The repository does not ship a Caddyfile. The block below is an operator example. Caddy obtains and renews Let's Encrypt certificates when ports 80 and 443 reach this VM and the three names resolve to it.

```caddyfile
api.regkasse.at {
	reverse_proxy 127.0.0.1:5184
}
admin.regkasse.at {
	reverse_proxy 127.0.0.1:3000
}
pos.regkasse.at {
	reverse_proxy 127.0.0.1:8081
}
```

Install Caddy from its Ubuntu package, put that file in `/etc/caddy/Caddyfile`, and reload Caddy. An nginx edge can use the certificate paths already shown in [`frontend-admin/nginx.conf`](../frontend-admin/nginx.conf) (`/etc/letsencrypt/live/admin.regkasse.at/`). Confirm each certificate is valid and is not inside the renewal window you treat as too close to expiry.

## Firewall

Allow SSH, HTTP, and HTTPS from the internet. Leave the Compose ports on loopback so they are not a second public listener.

```bash
sudo ufw allow OpenSSH
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
sudo ufw enable
sudo ufw status
```

Do not add `5432`, `6379`, `5184`, `3000`, or `8081` to `ufw`. If a cloud security group sits in front of `ufw`, allow the same three ports there and nothing else.

## Health checks

After Compose reports the API healthy:

```bash
curl -fsS http://127.0.0.1:5184/api/health/live
curl -fsS http://127.0.0.1:5184/api/health/ready
curl -fsS -o /dev/null -w '%{http_code}\n' http://127.0.0.1:3000/health
curl -fsS -o /dev/null -w '%{http_code}\n' http://127.0.0.1:8081/healthz
```

Through TLS, the same API paths are `https://api.regkasse.at/health/live`, `/api/health/live`, `/health/ready`, and `/api/health/ready`. Readiness must include a Healthy database check. Then run the pre-flight script from [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md).

`/health/fiskaly` is Healthy when the host probe key authenticates. An empty host key does not mean a tenant can sign. `/health/finanzonline` must show simulation off. The BMF TEST Startbeleg and Jahresbeleg run remains a Staging gate.

## Log rotation

`docker-compose.prod.yml` already rotates container logs with the json-file driver: `max-size` defaults to `10m` and `max-file` defaults to `5` (`LOG_MAX_SIZE`, `LOG_MAX_FILES`). Docker deletes older files. Do not add a second logrotate job on `/var/lib/docker/containers`.

Follow a service with:

```bash
docker compose -f docker-compose.prod.yml --env-file .env.production logs --tail=100 backend
```

## Timeline

Product checks for each day are in [`PRODUCTION_CUTOVER.md`](PRODUCTION_CUTOVER.md). This list is only the server work.

| Day | Do this |
|-----|---------|
| D-7 | Order the Ubuntu 24.04 VM. Install Docker. Copy `.env.production.example` and fill database, JWT, Sentry, and FinanzOnline secrets. Lower the memory caps for 4 GB. Do not open fiscal traffic. |
| D-5 | Publish DNS for `api`, `admin`, and `pos`. Install Caddy (or nginx) and confirm HTTPS on all three names. |
| D-3 | Start PostgreSQL from this Compose file as a new data volume. Apply migrations with the approved `backend-production-migrations` job. Confirm `pendingCount=0`. Do not restore Staging into this volume. |
| D-2 | Confirm `Tse__TseMode=Device` and FinanzOnline simulation flags stay false. Leave tenant Fiskaly keys for FA `/settings`. |
| D-1 | Build and start the API, `admin`, and `pos` profiles. Run `node scripts/pre-flight-cutover.mjs` against the three HTTPS origins. Exit 0 is the gate. |
| D-0 | Smoke `/api/health/live` and `/api/health/ready`. Take one system backup and record an isolated restore drill. Do not restore over this database. |
| D+1 | Watch Sentry, the uptime workflow, and Slack for 24 hours. No unacked critical alert is the exit. |

Rollback of the API image is `sudo REGKASSE_ROLLBACK_CONFIRM=YES ./scripts/rollback-production.sh`. Applied migrations and signed fiscal rows stay. See [`GO_LIVE_CHECKLIST.md`](GO_LIVE_CHECKLIST.md) § Rollback plan.
