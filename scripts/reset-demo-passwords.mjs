#!/usr/bin/env node
/**
 * Development-only: reset documented demo staff passwords via SuperAdmin API.
 *
 *   node scripts/reset-demo-passwords.mjs
 *
 * Env:
 *   SEED_API_URL          default http://localhost:5184
 *   SEED_TENANT_SLUG      default dev
 *   SEED_ADMIN_EMAIL      SuperAdmin login (default admin@admin.com)
 *   SEED_ADMIN_PASSWORD   SuperAdmin password (default Admin123!)
 *   DEMO_PASSWORD         password to apply (default DevCashier1!)
 *
 * Targets: admin1, cashier1, chef1, manager1 (when present on the tenant).
 * Refuses releaseStage production/canary unless SEED_FORCE=1.
 */

const config = {
  baseUrl: (process.env.SEED_API_URL || 'http://localhost:5184').replace(/\/$/, ''),
  tenantSlug: (process.env.SEED_TENANT_SLUG || 'dev').trim(),
  adminEmail: process.env.SEED_ADMIN_EMAIL || 'admin@admin.com',
  adminPassword: process.env.SEED_ADMIN_PASSWORD || 'Admin123!',
  demoPassword: process.env.DEMO_PASSWORD || 'DevCashier1!',
  force: process.env.SEED_FORCE === '1',
};

const TARGETS = ['admin1', 'cashier1', 'chef1', 'manager1', 'cashier-tables', 'cashier-gastro'];

async function api(method, path, { body, token } = {}) {
  const headers = { Accept: 'application/json', 'Content-Type': 'application/json' };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (config.tenantSlug) headers['X-Tenant-Id'] = config.tenantSlug;
  const res = await fetch(`${config.baseUrl}${path}`, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });
  const text = await res.text();
  let parsed = null;
  try {
    parsed = text ? JSON.parse(text) : null;
  } catch {
    parsed = text;
  }
  return { status: res.status, body: parsed };
}

async function main() {
  const ready = await api('GET', '/api/health/ready');
  const stage = String(ready.body?.releaseStage || '').toLowerCase();
  console.log(`API ${config.baseUrl} releaseStage=${stage || 'unknown'}`);
  if (!config.force && (stage === 'production' || stage === 'canary')) {
    throw new Error(`Refusing password reset on releaseStage=${stage}`);
  }

  const login = await api('POST', '/api/Auth/login', {
    body: {
      loginIdentifier: config.adminEmail,
      password: config.adminPassword,
      clientApp: 'admin',
    },
  });
  if (!login.body?.token) {
    throw new Error(`SuperAdmin login failed (${login.status})`);
  }
  const token = login.body.token;

  const usersRes = await api('GET', '/api/admin/users', { token });
  const users = Array.isArray(usersRes.body) ? usersRes.body : [];
  const byName = new Map(users.map((u) => [String(u.userName || '').toLowerCase(), u]));

  let ok = 0;
  let missing = 0;
  let failed = 0;
  for (const name of TARGETS) {
    const user = byName.get(name.toLowerCase());
    if (!user?.id) {
      console.log(`skip ${name} (not found)`);
      missing += 1;
      continue;
    }
    const reset = await api('PUT', `/api/UserManagement/${user.id}/reset-password`, {
      token,
      body: { newPassword: config.demoPassword },
    });
    if (reset.status >= 200 && reset.status < 300) {
      console.log(`reset ${name} (${user.id})`);
      ok += 1;
    } else {
      console.log(`FAIL ${name} → ${reset.status} ${JSON.stringify(reset.body).slice(0, 200)}`);
      failed += 1;
    }
  }

  console.log(`done: reset=${ok} missing=${missing} failed=${failed}`);
  console.log(`password: ${config.demoPassword}`);
  if (failed > 0) process.exitCode = 1;
}

main().catch((err) => {
  console.error(err instanceof Error ? err.message : err);
  process.exitCode = 1;
});
