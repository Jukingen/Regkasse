#!/usr/bin/env node
/**
 * Seed a realistic Development / Staging (Demo & QA) tenant for UI and flow testing.
 *
 * Run from repo root (API must be running):
 *   npm run seed:demo-tenant
 *
 * Env:
 *   SEED_API_URL            default http://localhost:5184
 *   SEED_TENANT_SLUG        default dev (sent as X-Tenant-Id in Development)
 *   SEED_ADMIN_EMAIL        default admin@dev.regkasse.at
 *   SEED_ADMIN_PASSWORD     default DemoTenant1!
 *   SEED_SALES_COUNT        default 15 (completed payments / receipts via POS payment API)
 *   SEED_VOUCHER_COUNT      default 4
 *   SEED_ONLINE_ORDER_COUNT default 3
 *   SEED_TABLE_COUNT        default 6 (open POS carts on tables 1..N)
 *   SEED_SKIP_SALES         set 1 to skip payment loop
 *   SEED_SKIP_PRODUCTS      set 1 to skip demo menu import
 *   SEED_DRY_RUN            set 1 to log mutating calls only
 *   SEED_FORCE              set 1 to bypass release-stage guard (never use against production)
 *
 * Safety: refuses releaseStage production / canary unless SEED_FORCE=1.
 * Does not invent fiscal rows in SQL — sales go through POST /api/pos/payment.
 *
 * Products: reuses backend/Data/demo-products.json via POST /api/admin/products/demo/import (~178 items).
 * Customers: ensures DEMO-CUST-01..25 (same catalog as TenantDemoSeeder rich gastronomy seed).
 */

if (process.argv.includes('--help') || process.argv.includes('-h')) {
  console.log(`Usage: npm run seed:demo-tenant
       node scripts/seed-demo-tenant.mjs

Seeds demo customers, restaurant catalog, tables (open carts), sales, vouchers,
and online orders against a running Development/Staging API.

See script header for SEED_* env vars. Docs: docs/DEMO_TENANT_SETUP.md
`);
  process.exit(0);
}

const GUEST_CUSTOMER_ID = '00000000-0000-0000-0000-000000000001';
const STEUERNUMMER = 'ATU12345678';
const ALLOWED_STAGES = new Set(['dev', 'staging']);

/** Mirrors backend/Data/Seed/DemoTenantRichCustomerCatalog.cs */
const RICH_CUSTOMERS = [
  ['01', 'Anna Berger', 'anna.berger@example.at', '+43 664 1110001', 'Mariahilfer Straße 12, 1060 Wien'],
  ['02', 'Lukas Hofer', 'lukas.hofer@example.at', '+43 664 1110002', 'Landstraße 8, 4020 Linz'],
  ['03', 'Maria Tisch', 'maria.tisch@example.at', '+43 676 2220003', 'Getreidegasse 5, 5020 Salzburg'],
  ['04', 'Paul Gast', 'paul.gast@example.at', '+43 699 3330004', 'Anichstraße 14, 6020 Innsbruck'],
  ['05', 'Sophie Müller', 'sophie.mueller@example.at', '+43 650 4440005', 'Herrengasse 3, 8010 Graz'],
  ['06', 'Thomas Weber', 'thomas.weber@example.at', '+43 664 5550006', 'Kärntner Straße 22, 1010 Wien'],
  ['07', 'Julia Fischer', 'julia.fischer@example.at', '+43 676 6660007', 'Am Hof 7, 1010 Wien'],
  ['08', 'Michael Wagner', 'michael.wagner@example.at', '+43 699 7770008', 'Wiener Straße 45, 3100 St. Pölten'],
  ['09', 'Laura Schmid', 'laura.schmid@example.at', '+43 650 8880009', 'Bahnhofstraße 9, 9020 Klagenfurt'],
  ['10', 'David Bauer', 'david.bauer@example.at', '+43 664 9990010', 'Hauptplatz 1, 4400 Steyr'],
  ['11', 'Elena Richter', 'elena.richter@example.at', '+43 676 1010011', 'Schillerstraße 16, 4020 Linz'],
  ['12', 'Felix Neumann', 'felix.neumann@example.at', '+43 699 1210012', 'Neubaugasse 28, 1070 Wien'],
  ['13', 'Clara Hoffmann', 'clara.hoffmann@example.at', '+43 650 1310013', 'Linzer Straße 4, 4600 Wels'],
  ['14', 'Jonas Klein', 'jonas.klein@example.at', '+43 664 1410014', 'Europaplatz 2, 8020 Graz'],
  ['15', 'Nina Braun', 'nina.braun@example.at', '+43 676 1510015', 'Franziskanerplatz 6, 8010 Graz'],
  ['16', 'Jonas Wolf', 'jonas.wolf@example.at', '+43 699 1610016', 'Maximilianstraße 11, 5020 Salzburg'],
  ['17', 'Hannah Zimmermann', 'hannah.zimmermann@example.at', '+43 650 1710017', 'Museumstraße 5, 6020 Innsbruck'],
  ['18', 'Leon Krüger', 'leon.krueger@example.at', '+43 664 1810018', 'Praterstraße 33, 1020 Wien'],
  ['19', 'Mia Hartmann', 'mia.hartmann@example.at', '+43 676 1910019', 'Fleischmarkt 9, 1010 Wien'],
  ['20', 'Noah Schäfer', 'noah.schaefer@example.at', '+43 699 2020020', 'Donau-City-Straße 1, 1220 Wien'],
  ['21', 'Emma König', 'emma.koenig@example.at', '+43 650 2120021', 'Gumpendorfer Straße 55, 1060 Wien'],
  ['22', 'Ben Lehmann', 'ben.lehmann@example.at', '+43 664 2220022', 'Favoritenstraße 100, 1100 Wien'],
  ['23', 'Lea Huber', 'lea.huber@example.at', '+43 676 2320023', 'Meidlinger Hauptstraße 18, 1120 Wien'],
  ['24', 'Tim Mayer', 'tim.mayer@example.at', '+43 699 2420024', 'Hietzinger Hauptstraße 7, 1130 Wien'],
  ['25', 'Sara Fuchs', 'sara.fuchs@example.at', '+43 650 2520025', 'Döblinger Hauptstraße 21, 1190 Wien'],
].map(([n, name, email, phone, address]) => ({
  customerNumber: `DEMO-CUST-${n}`,
  name,
  email,
  phone,
  address,
}));

const config = {
  baseUrl: (process.env.SEED_API_URL || 'http://localhost:5184').replace(/\/$/, ''),
  tenantSlug: (process.env.SEED_TENANT_SLUG || 'dev').trim(),
  adminEmail: process.env.SEED_ADMIN_EMAIL || 'admin@dev.regkasse.at',
  adminPassword: process.env.SEED_ADMIN_PASSWORD || 'DemoTenant1!',
  salesCount: clampInt(process.env.SEED_SALES_COUNT, 15, 0, 100),
  voucherCount: clampInt(process.env.SEED_VOUCHER_COUNT, 4, 0, 20),
  onlineOrderCount: clampInt(process.env.SEED_ONLINE_ORDER_COUNT, 3, 0, 20),
  tableCount: clampInt(process.env.SEED_TABLE_COUNT, 6, 0, 10),
  skipSales: process.env.SEED_SKIP_SALES === '1',
  skipProducts: process.env.SEED_SKIP_PRODUCTS === '1',
  dryRun: process.env.SEED_DRY_RUN === '1',
  force: process.env.SEED_FORCE === '1',
};

/** @type {{ token: string, userId: string, tenantSlug?: string }} */
let session = { token: '', userId: '', tenantSlug: '' };

const stats = {
  customersCreated: 0,
  customersUpdated: 0,
  productsImported: 0,
  productsSkipped: 0,
  tablesOpened: 0,
  salesCreated: 0,
  vouchersIssued: 0,
  onlineOrdersCreated: 0,
  skipped: 0,
  errors: 0,
};

function clampInt(raw, defaultVal, min, max) {
  const n = Number.parseInt(String(raw ?? ''), 10);
  if (!Number.isFinite(n)) return defaultVal;
  return Math.min(max, Math.max(min, n));
}

function log(msg) {
  console.log(msg);
}

function warn(msg) {
  console.warn(`WARN ${msg}`);
}

function fail(msg) {
  console.error(`ERROR ${msg}`);
  process.exitCode = 1;
  throw new Error(msg);
}

function unwrapData(body) {
  if (body && typeof body === 'object' && 'data' in body && body.data !== undefined) {
    return body.data;
  }
  return body;
}

function round2(n) {
  return Math.round(n * 100) / 100;
}

async function api(method, path, { body, token, expectStatuses, headersExtra } = {}) {
  const url = `${config.baseUrl}${path.startsWith('/') ? path : `/${path}`}`;
  const headers = {
    Accept: 'application/json',
    'Content-Type': 'application/json',
    ...headersExtra,
  };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (config.tenantSlug) headers['X-Tenant-Id'] = config.tenantSlug;

  if (config.dryRun && method !== 'GET') {
    log(`[dry-run] ${method} ${path}`);
    return { status: 200, body: {}, dryRun: true };
  }

  const res = await fetch(url, {
    method,
    headers,
    body: body !== undefined ? JSON.stringify(body) : undefined,
  });

  const text = await res.text();
  /** @type {unknown} */
  let parsed = null;
  if (text) {
    try {
      parsed = JSON.parse(text);
    } catch {
      parsed = text;
    }
  }

  const allowed = expectStatuses ?? [200, 201, 204];
  if (!allowed.includes(res.status)) {
    const detail =
      typeof parsed === 'object' && parsed !== null
        ? JSON.stringify(parsed).slice(0, 800)
        : String(parsed).slice(0, 800);
    fail(`${method} ${path} → ${res.status}: ${detail}`);
  }

  return { status: res.status, body: parsed };
}

async function assertSafeEnvironment() {
  let body;
  try {
    ({ body } = await api('GET', '/api/health/ready', { expectStatuses: [200, 503] }));
  } catch (err) {
    fail(
      `Cannot reach API at ${config.baseUrl} (${err instanceof Error ? err.message : err}). ` +
        `Start the backend first (npm run dev:backend).`,
    );
  }

  const stage = String(body?.releaseStage || body?.ReleaseStage || '')
    .trim()
    .toLowerCase();
  log(`API OK: ${config.baseUrl} (releaseStage=${stage || 'unknown'})`);

  if (config.force) {
    warn('SEED_FORCE=1 — release-stage guard bypassed');
    return;
  }

  if (!stage) {
    fail(
      'Release stage missing from /api/health/ready. Refusing to seed. Set SEED_FORCE=1 only on a local non-production API.',
    );
  }

  if (!ALLOWED_STAGES.has(stage)) {
    fail(
      `Refusing to seed: releaseStage="${stage}" is not Development/Demo (allowed: ${[...ALLOWED_STAGES].join(', ')}).`,
    );
  }
}

async function login() {
  const { body } = await api('POST', '/api/Auth/login', {
    body: {
      loginIdentifier: config.adminEmail,
      password: config.adminPassword,
      clientApp: 'admin',
    },
    expectStatuses: [200, 400, 401, 403],
  });

  if (!body || typeof body !== 'object' || !('token' in body) || !body.token) {
    fail(
      `Login failed for ${config.adminEmail}. Try SuperAdmin admin@admin.com / Admin123! with SEED_TENANT_SLUG=${config.tenantSlug}.`,
    );
  }

  session.token = body.token;
  session.userId = body.user?.id ?? '';
  session.tenantSlug = body.user?.tenantSlug ?? '';
  log(`Logged in as ${config.adminEmail} (JWT tenant: ${session.tenantSlug || 'n/a'})`);
}

async function listAllCustomers() {
  const items = [];
  let page = 1;
  for (;;) {
    const { body } = await api('GET', `/api/Customer?pageNumber=${page}&pageSize=100`, {
      token: session.token,
      expectStatuses: [200, 403],
    });
    const data = unwrapData(body);
    const pageItems = data?.items ?? (Array.isArray(data) ? data : []);
    items.push(...pageItems);
    const totalPages = data?.pagination?.totalPages ?? data?.totalPages ?? 1;
    if (page >= totalPages || pageItems.length === 0) break;
    page += 1;
  }
  return items;
}

async function ensureCustomers() {
  const existing = await listAllCustomers();
  const byNumber = new Map(
    existing
      .filter((c) => typeof c?.customerNumber === 'string')
      .map((c) => [c.customerNumber, c]),
  );

  for (const spec of RICH_CUSTOMERS) {
    const row = byNumber.get(spec.customerNumber);
    if (row?.id) {
      const needsUpdate =
        !row.email || !row.phone || !row.address || row.email !== spec.email;
      if (!needsUpdate) {
        stats.skipped += 1;
        continue;
      }
      const { status } = await api('PUT', `/api/Customer/${row.id}`, {
        token: session.token,
        body: {
          ...row,
          id: row.id,
          name: spec.name,
          customerNumber: spec.customerNumber,
          email: spec.email,
          phone: spec.phone,
          address: spec.address,
          isActive: true,
        },
        expectStatuses: [200, 204, 400],
      });
      if (status === 200 || status === 204) stats.customersUpdated += 1;
      else stats.errors += 1;
      continue;
    }

    const { status, body } = await api('POST', '/api/Customer', {
      token: session.token,
      body: {
        name: spec.name,
        customerNumber: spec.customerNumber,
        email: spec.email,
        phone: spec.phone,
        address: spec.address,
        taxNumber: '',
        notes: 'Demo customer',
        isActive: true,
      },
      expectStatuses: [200, 201, 400],
    });
    if (status === 200 || status === 201) {
      stats.customersCreated += 1;
      const created = unwrapData(body);
      if (created?.id) byNumber.set(spec.customerNumber, created);
    } else {
      stats.errors += 1;
      warn(`Customer ${spec.customerNumber} create failed (${status})`);
    }
  }

  log(
    `Customers: ${RICH_CUSTOMERS.length} catalog (created ${stats.customersCreated}, updated ${stats.customersUpdated})`,
  );
  return [...byNumber.values()];
}

async function importDemoProducts() {
  if (config.skipProducts) {
    log('Skipping demo product import (SEED_SKIP_PRODUCTS=1)');
    return listActiveProducts();
  }

  const { status, body } = await api('POST', '/api/admin/products/demo/import', {
    token: session.token,
    body: { overwriteExisting: false },
    expectStatuses: [200, 400, 403, 500],
  });

  if (status === 200 && body) {
    stats.productsImported = Number(body.created ?? body.Created ?? 0) || 0;
    stats.productsSkipped = Number(body.skipped ?? body.Skipped ?? 0) || 0;
    log(
      `Demo menu import: created=${stats.productsImported}, skipped=${stats.productsSkipped}, ` +
        `totalCatalog=${body.totalProductCount ?? body.TotalProductCount ?? '?'}`,
    );
  } else {
    warn(`Demo product import returned ${status}; continuing with existing products`);
  }

  return listActiveProducts();
}

async function listActiveProducts() {
  const items = [];
  let page = 1;
  for (;;) {
    const { body } = await api(
      'GET',
      `/api/admin/products?pageNumber=${page}&pageSize=100&isActive=true`,
      { token: session.token },
    );
    const data = unwrapData(body);
    const pageItems = data?.items ?? [];
    items.push(...pageItems);
    const totalPages = data?.pagination?.totalPages ?? 1;
    if (page >= totalPages || pageItems.length === 0) break;
    page += 1;
  }
  log(`Active products available: ${items.length}`);
  return items;
}

async function listRegisters() {
  const { body } = await api('GET', '/api/CashRegister', { token: session.token });
  const registers = body?.registers;
  return Array.isArray(registers) ? registers : [];
}

async function preparePrimaryRegister() {
  const registers = await listRegisters();
  if (registers.length === 0) fail('No cash register found for tenant. Start backend so DevTenantSeeder can create Kasse.');
  const primary = registers.find((r) => r.isDefaultForTenant) || registers[0];

  await api('POST', '/api/rksv/special-receipts/startbeleg', {
    token: session.token,
    body: {
      cashRegisterId: primary.id,
      reason: 'demo-tenant seed startbeleg',
      correlationId: `demo-tenant-start-${config.tenantSlug}`,
    },
    expectStatuses: [200, 400, 409],
  });

  await api('POST', `/api/CashRegister/${primary.id}/open`, {
    token: session.token,
    body: { openingBalance: 100 },
    expectStatuses: [200, 400, 409],
  });

  log(`Primary register ready: ${primary.registerNumber || primary.id}`);
  return primary;
}

async function ensureOpenTables() {
  if (config.tableCount <= 0) return;
  for (let table = 1; table <= config.tableCount; table++) {
    const { status } = await api('GET', `/api/pos/cart/current?tableNumber=${table}`, {
      token: session.token,
      expectStatuses: [200, 201, 400, 403],
    });
    if (status === 200 || status === 201) {
      stats.tablesOpened += 1;
    } else {
      stats.errors += 1;
      warn(`Open table ${table} failed (${status})`);
    }
  }
  log(`Tables prepared: ${stats.tablesOpened}/${config.tableCount} (POS tables 1–10 are in-memory)`);
}

async function createSale(product, registerId, index) {
  const taxType = product.taxType ?? 1;
  const paymentTax =
    { 1: 'standard', 2: 'reduced', 3: 'special', 4: 'zerorate' }[taxType] ?? 'standard';
  const qty = 1 + (index % 3);
  const unitPrice = Number(product.price);
  const totalAmount = round2(unitPrice * qty);
  const method = index % 2 === 0 ? 'cash' : 'card';
  const customer = RICH_CUSTOMERS[(index - 1) % RICH_CUSTOMERS.length];

  const payload = {
    customerId: GUEST_CUSTOMER_ID,
    items: [
      {
        productId: product.id,
        quantity: qty,
        taxType: paymentTax,
      },
    ],
    payment: {
      method,
      tseRequired: true,
    },
    tableNumber: 1 + ((index - 1) % 10),
    totalAmount,
    steuernummer: STEUERNUMMER,
    cashRegisterId: registerId,
    notes: `demo-tenant sale #${index} (${customer.name})`,
    idempotencyKey: `demo-tenant-${config.tenantSlug}-sale-${index}`,
  };

  const { status } = await api('POST', '/api/pos/payment', {
    token: session.token,
    body: payload,
    expectStatuses: [201, 202, 400, 403, 409],
    headersExtra: { 'X-Regkasse-Payment-Contract': 'v2' },
  });

  if (status === 201 || status === 202) {
    stats.salesCreated += 1;
    return;
  }
  if (status === 409) {
    stats.skipped += 1;
    return;
  }
  stats.errors += 1;
  warn(`Sale ${index} failed (${status})`);
}

async function runSales(products, registerId) {
  if (config.skipSales || config.salesCount <= 0) {
    log('Skipping sales');
    return;
  }
  if (products.length === 0) {
    warn('No products — cannot create sales');
    return;
  }

  log(`Creating up to ${config.salesCount} sales…`);
  for (let i = 1; i <= config.salesCount; i++) {
    const product = products[(i - 1) % products.length];
    await createSale(product, registerId, i);
  }
  log(`Sales: ${stats.salesCreated} created (${stats.skipped} skipped/idempotent)`);
}

async function listVouchers() {
  const { body, status } = await api('GET', '/api/admin/vouchers?page=1&pageSize=50', {
    token: session.token,
    expectStatuses: [200, 403],
  });
  if (status !== 200) return [];
  const data = unwrapData(body);
  return data?.items ?? data?.Items ?? (Array.isArray(data) ? data : []);
}

async function ensureVouchers(customers) {
  if (config.voucherCount <= 0) return;
  const existing = await listVouchers();
  const need = Math.max(0, config.voucherCount - existing.length);
  if (need === 0) {
    log(`Vouchers already present: ${existing.length}`);
    stats.skipped += existing.length;
    return;
  }

  const now = new Date();
  const until = new Date(now.getTime() + 365 * 24 * 60 * 60 * 1000);
  const amounts = [10, 25, 50, 100];

  for (let i = 0; i < need; i++) {
    const customer = customers[i % Math.max(1, customers.length)];
    const { status } = await api('POST', '/api/vouchers/issue', {
      token: session.token,
      body: {
        amount: amounts[i % amounts.length],
        currency: 'EUR',
        validFrom: now.toISOString(),
        validUntil: until.toISOString(),
        customerId: customer?.id || null,
      },
      expectStatuses: [201, 400, 403],
    });
    if (status === 201) stats.vouchersIssued += 1;
    else {
      stats.errors += 1;
      warn(`Voucher issue failed (${status})`);
    }
  }
  log(`Vouchers issued this run: ${stats.vouchersIssued}`);
}

async function listOnlineOrders() {
  const { body, status } = await api('GET', '/api/admin/online-orders?page=1&pageSize=50', {
    token: session.token,
    expectStatuses: [200, 403],
  });
  if (status !== 200) return [];
  const data = unwrapData(body);
  return data?.items ?? data?.Items ?? (Array.isArray(data) ? data : []);
}

async function ensureOnlineOrders(products) {
  if (config.onlineOrderCount <= 0) return;
  if (products.length === 0) {
    warn('No products for online orders');
    return;
  }

  const existing = await listOnlineOrders();
  const need = Math.max(0, config.onlineOrderCount - existing.length);
  if (need === 0) {
    log(`Online orders already present: ${existing.length}`);
    stats.skipped += existing.length;
    return;
  }

  for (let i = 0; i < need; i++) {
    const product = products[i % products.length];
    const guest = RICH_CUSTOMERS[i % RICH_CUSTOMERS.length];
    const { status, body } = await api('POST', '/api/public/online-orders', {
      body: {
        tenant: config.tenantSlug,
        customerName: guest.name,
        customerPhone: guest.phone.replace(/\s+/g, ''),
        customerEmail: guest.email,
        orderType: i % 2 === 0 ? 'takeaway' : 'delivery',
        deliveryAddress: i % 2 === 0 ? null : guest.address,
        notes: `demo-tenant online order #${i + 1}`,
        paymentMethod: 'cash',
        source: 'web',
        items: [{ productId: product.id, quantity: 1 + (i % 2) }],
      },
      expectStatuses: [200, 201, 400, 404, 409],
    });

    if ((status === 200 || status === 201) && (body?.succeeded || body?.Succeeded || body?.orderId || body?.OrderId)) {
      stats.onlineOrdersCreated += 1;
    } else if (status === 409) {
      warn(`Online order blocked (likely closed hours): ${body?.code || body?.Code || status}`);
      stats.errors += 1;
    } else {
      warn(`Online order failed (${status}): ${JSON.stringify(body).slice(0, 200)}`);
      stats.errors += 1;
    }
  }
  log(`Online orders created this run: ${stats.onlineOrdersCreated}`);
}

function printSummary() {
  log('');
  log('── Demo tenant seed summary ──');
  log(`  Customers created:    ${stats.customersCreated}`);
  log(`  Customers updated:    ${stats.customersUpdated}`);
  log(`  Products imported:    ${stats.productsImported}`);
  log(`  Products skipped:     ${stats.productsSkipped}`);
  log(`  Tables opened:        ${stats.tablesOpened}`);
  log(`  Sales created:        ${stats.salesCreated}`);
  log(`  Vouchers issued:      ${stats.vouchersIssued}`);
  log(`  Online orders:        ${stats.onlineOrdersCreated}`);
  log(`  Skipped (existing):   ${stats.skipped}`);
  log(`  Errors:               ${stats.errors}`);
  log('');
  log('Fiscal sales use the real payment API (receipts/QR via TSE soft-signer in Development).');
  log('Reset tip: wipe local DB or delete DEMO-CUST-* / re-import with overwrite — see docs/DEMO_TENANT_SETUP.md');
}

async function main() {
  log(`Regkasse demo-tenant seed → ${config.baseUrl} (tenant=${config.tenantSlug})`);
  if (config.dryRun) warn('SEED_DRY_RUN=1 — mutating requests are not sent');

  await assertSafeEnvironment();
  await login();

  const customers = await ensureCustomers();
  const products = await importDemoProducts();
  await ensureOpenTables();
  const register = await preparePrimaryRegister();
  await runSales(products, register.id);
  await ensureVouchers(customers.filter((c) => c?.id));
  await ensureOnlineOrders(products);

  printSummary();
  if (stats.errors > 0) process.exitCode = 1;
}

main().catch((err) => {
  if (!process.exitCode) process.exitCode = 1;
  console.error(err instanceof Error ? err.message : err);
});
