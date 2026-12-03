#!/usr/bin/env node
/**
 * Add a small, customer-facing layer on top of the existing `dev` demo tenant.
 *
 * Run from the repo root while the Development API is up:
 *   npm run seed:demo-polished
 *
 * Idempotent: products match by name, customers by DEMO-POLISH-nn, sales by
 * idempotency key, vouchers by internal note, online orders by notes.
 *
 * Env:
 *   SEED_API_URL         default http://localhost:5184
 *   SEED_TENANT_SLUG     must stay `dev`
 *   SEED_ADMIN_EMAIL     default admin1
 *   SEED_ADMIN_PASSWORD  default DevCashier1!
 *   SEED_CASHIER_EMAIL   default cashier1 (POS carts and payments)
 *   SEED_CASHIER_PASSWORD default DevCashier1!
 *   SEED_DRY_RUN         set 1 to log mutating calls only
 *   SEED_FORCE           set 1 to bypass the release-stage guard (never on Production)
 *
 * Safety: only slug `dev`, and only releaseStage dev or staging.
 * Sales use POST /api/pos/payment so Development soft-TSE can emit a receipt QR.
 * Marketplace webhooks are not called: local TEST credentials are not configured,
 * and public intake rejects source=marketplace. Two website orders stand in for
 * the FA inbox (notes demo-polished-online-wolt / demo-polished-online-foodora).
 */

if (process.argv.includes('--help') || process.argv.includes('-h')) {
  console.log(`Usage: npm run seed:demo-polished
       node scripts/seed-demo-polished.mjs

Adds 10 Austrian dishes, 10 customers, 5 receipt sales, 2 vouchers,
2 website orders, and open carts on tables 1–5. Tenant slug must be dev.
See docs/DEMO_GUIDE.md
`);
  process.exit(0);
}

const GUEST_CUSTOMER_ID = '00000000-0000-0000-0000-000000000001';
const STEUERNUMMER = 'ATU12345678';
const ALLOWED_STAGES = new Set(['dev', 'staging']);

const PRODUCTS = [
  ['Frittatensuppe', 'Klare Rindsuppe mit Pfannkuchenschiffchen', 5.9, 2, 10, 'Reduced', 'food'],
  ['Wiener Schnitzel', 'Kalbsschnitzel, Preiselbeeren, Erdäpfelsalat', 18.9, 2, 10, 'Reduced', 'food'],
  ['Tafelspitz', 'Rindfleisch, Apfelkren, Schnittlauchsauce, Rösti', 22.5, 2, 10, 'Reduced', 'food'],
  ['Käsespätzle', 'Bergkäse, Röstzwiebeln', 14.5, 2, 10, 'Reduced', 'food'],
  ['Kaiserschmarrn', 'Mit Zwetschkenröster', 11.9, 2, 10, 'Reduced', 'dessert'],
  ['Germknödel', 'Mohnzucker und Vanillesauce', 9.8, 2, 10, 'Reduced', 'dessert'],
  ['Sachertorte', 'Stück mit Schlagobers', 6.4, 2, 10, 'Reduced', 'dessert'],
  ['Wiener Melange', 'Kaffee mit Milchschaum', 3.8, 1, 20, 'Standard', 'drink'],
  ['Almdudler', '0,33 l Kräuterlimonade', 3.6, 1, 20, 'Standard', 'drink'],
  ['Ottakringer Radler', '0,5 l Bier-Zitronen-Mischgetränk', 4.4, 1, 20, 'Standard', 'drink'],
].map(([name, description, price, taxType, taxRate, rksvProductType, kind], index) => ({
  name,
  description,
  price,
  taxType,
  taxRate,
  rksvProductType,
  kind,
  barcode: `POLISH-${String(index + 1).padStart(3, '0')}`,
}));

const CUSTOMERS = [
  ['01', 'Greta Aigner', 'greta.aigner@example.at', '+43 664 3100101', 'Spittelberg 4, 1070 Wien'],
  ['02', 'Karl Binder', 'karl.binder@example.at', '+43 676 3100102', 'Naschmarkt 12, 1060 Wien'],
  ['03', 'Ingrid Gruber', 'ingrid.gruber@example.at', '+43 699 3100103', 'Domgasse 5, 1010 Wien'],
  ['04', 'Franz Eder', 'franz.eder@example.at', '+43 650 3100104', 'Maria-Theresien-Straße 18, 6020 Innsbruck'],
  ['05', 'Helene Pichler', 'helene.pichler@example.at', '+43 664 3100105', 'Sackstraße 9, 8010 Graz'],
  ['06', 'Otto Reiter', 'otto.reiter@example.at', '+43 676 3100106', 'Makartplatz 3, 5020 Salzburg'],
  ['07', 'Rosa Steiner', 'rosa.steiner@example.at', '+43 699 3100107', 'Landstraße 40, 4020 Linz'],
  ['08', 'Josef Winkler', 'josef.winkler@example.at', '+43 650 3100108', 'Hauptplatz 6, 2700 Wiener Neustadt'],
  ['09', 'Marlene Auer', 'marlene.auer@example.at', '+43 664 3100109', 'Wiedner Hauptstraße 27, 1040 Wien'],
  ['10', 'Hubert Moser', 'hubert.moser@example.at', '+43 676 3100110', 'Pfarrgasse 2, 7000 Eisenstadt'],
].map(([n, name, email, phone, address]) => ({
  customerNumber: `DEMO-POLISH-${n}`,
  name,
  email,
  phone,
  address,
}));

const VOUCHERS = [
  { amount: 25, note: 'demo-polished-voucher-25' },
  { amount: 50, note: 'demo-polished-voucher-50' },
];

const ONLINE_ORDERS = [
  { note: 'demo-polished-online-wolt', orderType: 'delivery', label: 'Wolt stand-in' },
  { note: 'demo-polished-online-foodora', orderType: 'takeaway', label: 'Foodora stand-in' },
];

const config = {
  baseUrl: (process.env.SEED_API_URL || 'http://localhost:5184').replace(/\/$/, ''),
  tenantSlug: (process.env.SEED_TENANT_SLUG || 'dev').trim(),
  adminEmail: process.env.SEED_ADMIN_EMAIL || 'admin1',
  adminPassword: process.env.SEED_ADMIN_PASSWORD || 'DevCashier1!',
  cashierEmail: process.env.SEED_CASHIER_EMAIL || 'cashier1',
  cashierPassword: process.env.SEED_CASHIER_PASSWORD || 'DevCashier1!',
  dryRun: process.env.SEED_DRY_RUN === '1',
  force: process.env.SEED_FORCE === '1',
};

const stats = {
  productsCreated: 0,
  customersCreated: 0,
  tablesOpened: 0,
  salesCreated: 0,
  vouchersIssued: 0,
  onlineOrdersCreated: 0,
  skipped: 0,
  errors: 0,
};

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
  if (body && typeof body === 'object' && 'data' in body && body.data !== undefined) return body.data;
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
    'X-Tenant-Id': config.tenantSlug,
    ...headersExtra,
  };
  if (token) headers.Authorization = `Bearer ${token}`;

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
    const detail = typeof parsed === 'object' && parsed !== null
      ? JSON.stringify(parsed).slice(0, 800)
      : String(parsed).slice(0, 800);
    fail(`${method} ${path} → ${res.status}: ${detail}`);
  }
  return { status: res.status, body: parsed };
}

async function assertSafeEnvironment() {
  if (config.tenantSlug !== 'dev') {
    fail(`Refusing to seed tenant "${config.tenantSlug}". This script only touches slug dev.`);
  }

  let body;
  try {
    ({ body } = await api('GET', '/api/health/ready', { expectStatuses: [200, 503] }));
  } catch (err) {
    fail(
      `Cannot reach API at ${config.baseUrl} (${err instanceof Error ? err.message : err}). Start npm run dev:backend.`,
    );
  }

  const stage = String(body?.releaseStage || body?.ReleaseStage || '').trim().toLowerCase();
  log(`API OK: ${config.baseUrl} (releaseStage=${stage || 'unknown'}, tenant=${config.tenantSlug})`);
  if (config.force) {
    warn('SEED_FORCE=1 — release-stage guard bypassed');
    return;
  }
  if (!ALLOWED_STAGES.has(stage)) {
    fail(`Refusing to seed: releaseStage="${stage || 'missing'}" is not dev or staging.`);
  }
}

async function login(identifier, password, clientApp) {
  const { body } = await api('POST', '/api/Auth/login', {
    body: { loginIdentifier: identifier, password, clientApp },
    expectStatuses: [200, 400, 401, 403],
  });
  if (!body || typeof body !== 'object' || !body.token) {
    fail(`Login failed for ${identifier}.`);
  }
  log(`Logged in as ${identifier}`);
  return body.token;
}

async function listProducts(token) {
  const items = [];
  let page = 1;
  for (;;) {
    const { body } = await api(
      'GET',
      `/api/admin/products?pageNumber=${page}&pageSize=100&isActive=true`,
      { token },
    );
    const data = unwrapData(body);
    const pageItems = data?.items ?? [];
    items.push(...pageItems);
    const totalPages = data?.pagination?.totalPages ?? 1;
    if (page >= totalPages || pageItems.length === 0) break;
    page += 1;
  }
  return items;
}

async function ensureProducts(token) {
  const existing = await listProducts(token);
  const byName = new Map(existing.filter((p) => p?.name).map((p) => [p.name, p]));
  const { body } = await api('GET', '/api/admin/categories', { token });
  const categories = Array.isArray(body) ? body : unwrapData(body) ?? [];
  if (!Array.isArray(categories) || categories.length === 0) fail('No product categories on dev.');

  const food = categories.find((c) => /imbiss|haupt|speise/i.test(`${c.name} ${c.key}`)) || categories[0];
  const dessert = categories.find((c) => /dessert|nachtisch|kuchen/i.test(`${c.name} ${c.key}`)) || food;
  const drink = categories.find((c) => /getränk|getrank|drink|bar/i.test(`${c.name} ${c.key}`)) || food;
  const { body: taxBody } = await api('GET', '/api/admin/tax-groups', { token });
  const taxGroups = Array.isArray(taxBody) ? taxBody : unwrapData(taxBody) ?? [];
  const reduced = taxGroups.find((g) => g.groupType === 'Reduced') || taxGroups.find((g) => Number(g.rate) === 10);
  const standard = taxGroups.find((g) => g.groupType === 'Standard') || taxGroups.find((g) => Number(g.rate) === 20);
  if (!reduced?.id || !standard?.id) fail('Dev tenant has no 10% and 20% tax groups.');

  for (const spec of PRODUCTS) {
    if (byName.has(spec.name)) {
      stats.skipped += 1;
      continue;
    }
    const category = spec.kind === 'drink' ? drink : spec.kind === 'dessert' ? dessert : food;
    const taxGroup = spec.taxRate === 20 ? standard : reduced;
    const { status, body: createdBody } = await api('POST', '/api/admin/products', {
      token,
      body: {
        name: spec.name,
        description: spec.description,
        price: spec.price,
        taxType: spec.taxType,
        taxRate: spec.taxRate,
        taxGroupId: taxGroup.id,
        categoryId: category.id,
        category: category.name,
        stockQuantity: 80,
        minStockLevel: 5,
        unit: 'Stk',
        cost: round2(spec.price * 0.4),
        barcode: spec.barcode,
        isFiscalCompliant: true,
        isTaxable: true,
        rksvProductType: spec.rksvProductType,
      },
      expectStatuses: [200, 201, 400],
    });
    const created = unwrapData(createdBody);
    if ((status === 200 || status === 201) && created?.id) {
      byName.set(spec.name, created);
      stats.productsCreated += 1;
    } else {
      stats.errors += 1;
      warn(`Product ${spec.name} was not created (${status}: ${createdBody?.message || 'no message'})`);
    }
  }
  log(`Products: created ${stats.productsCreated}, catalog now includes the polished names`);
  return PRODUCTS.map((spec) => byName.get(spec.name)).filter(Boolean);
}

async function listCustomers(token) {
  const items = [];
  let page = 1;
  for (;;) {
    const { body } = await api('GET', `/api/Customer?pageNumber=${page}&pageSize=100`, {
      token,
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

async function ensureCustomers(token) {
  const existing = await listCustomers(token);
  const byNumber = new Map(
    existing.filter((c) => typeof c?.customerNumber === 'string').map((c) => [c.customerNumber, c]),
  );
  for (const spec of CUSTOMERS) {
    if (byNumber.has(spec.customerNumber)) {
      stats.skipped += 1;
      continue;
    }
    const { status, body } = await api('POST', '/api/Customer', {
      token,
      body: {
        name: spec.name,
        customerNumber: spec.customerNumber,
        email: spec.email,
        phone: spec.phone,
        address: spec.address,
        taxNumber: '',
        notes: 'Polished demo customer',
        isActive: true,
      },
      expectStatuses: [200, 201, 400],
    });
    const created = unwrapData(body);
    const id = created?.id || body?.value?.data?.id;
    if (status === 200 || status === 201) {
      if (id) byNumber.set(spec.customerNumber, { ...created, id });
      stats.customersCreated += 1;
    } else {
      stats.errors += 1;
      warn(`Customer ${spec.customerNumber} was not created (${status}: ${body?.message || 'no message'})`);
    }
  }
  log(`Customers: created ${stats.customersCreated}`);
  return CUSTOMERS.map((spec) => byNumber.get(spec.customerNumber)).filter(Boolean);
}

async function prepareRegister(adminToken, cashierToken) {
  const { body: selectableBody, status: selectableStatus } = await api('GET', '/api/pos/cash-register/selectable', {
    token: cashierToken,
    expectStatuses: [200, 403],
  });
  const selectable = (selectableBody?.registers ?? []).filter((r) => r.isSelectable !== false && r.status !== 'Decommissioned');
  const { body } = await api('GET', '/api/CashRegister', { token: adminToken });
  const registers = Array.isArray(body?.registers) ? body.registers : [];
  const usable = registers.filter((r) => r.isActive && r.status !== 5 && r.status !== 3 && r.status !== 4);
  const preferredId = selectable.find((r) => r.status === 'Open')?.id || selectable[0]?.id;
  const primary = usable.find((r) => r.id === preferredId)
    || usable.find((r) => r.registerNumber === 'kasse-03-dev')
    || usable.find((r) => r.status === 2)
    || usable[0];
  if (!primary) fail('No active cash register on dev. Decommissioned registers are left untouched.');
  if (selectableStatus !== 200 || !preferredId) {
    warn('Cashier has no selectable register. Sales use the first active register and may be rejected.');
  }
  await api('POST', '/api/rksv/special-receipts/startbeleg', {
    token: adminToken,
    body: {
      cashRegisterId: primary.id,
      reason: 'demo-polished startbeleg',
      correlationId: 'demo-polished-dev-startbeleg',
    },
    expectStatuses: [200, 400, 409],
  });
  log(`Register selected: ${primary.registerNumber || primary.id} (status ${primary.status}; decommissioned registers are skipped)`);
  return primary;
}

async function openRegisterForCashier(token, registerId) {
  const { status, body } = await api('POST', `/api/CashRegister/${registerId}/open`, {
    token,
    body: { openingBalance: 150 },
    expectStatuses: [200, 400, 403, 409],
  });
  if (status === 200 || status === 409) {
    log('Cashier shift is open on the selected register');
    return true;
  }
  warn(`Cashier could not open the register (${status}: ${body?.message || body?.code || 'no message'})`);
  stats.errors += 1;
  return false;
}

async function preferRegisterForCashier(token, registerId) {
  const { status, body } = await api('POST', '/api/pos/cash-register/default', {
    token,
    body: { registerId },
    expectStatuses: [200, 400, 403],
  });
  if (status === 200) log('Cashier POS default register set to the payable register');
  else warn(`Cashier default register was not updated (${status}: ${body?.message || body?.code || 'no message'})`);
}

async function ensureTables(token) {
  for (let table = 1; table <= 5; table += 1) {
    const { status } = await api('GET', `/api/pos/cart/current?tableNumber=${table}`, {
      token,
      expectStatuses: [200, 201, 400, 403],
    });
    if (status === 200 || status === 201) stats.tablesOpened += 1;
    else {
      stats.errors += 1;
      warn(`Table ${table} cart was not opened (${status})`);
    }
  }
  log(`Tables 1–5 carts: ${stats.tablesOpened}/5`);
}

async function ensureSales(token, products, registerId) {
  if (products.length === 0) {
    warn('No polished products — sales skipped');
    return;
  }
  for (let i = 1; i <= 5; i += 1) {
    const product = products[(i - 1) % products.length];
    const taxType = product.taxType ?? PRODUCTS.find((p) => p.name === product.name)?.taxType ?? 2;
    const paymentTax = { 1: 'standard', 2: 'reduced', 3: 'special' }[taxType] ?? 'reduced';
    const qty = 1 + (i % 2);
    const unitPrice = Number(product.price);
    const guest = CUSTOMERS[i - 1];
    const { status, body } = await api('POST', '/api/pos/payment', {
      token,
      headersExtra: { 'X-Regkasse-Payment-Contract': 'v2' },
      body: {
        customerId: GUEST_CUSTOMER_ID,
        items: [{ productId: product.id, quantity: qty, taxType: paymentTax }],
        payment: { method: 'cash', tseRequired: true },
        tableNumber: ((i - 1) % 5) + 1,
        totalAmount: round2(unitPrice * qty),
        steuernummer: STEUERNUMMER,
        cashRegisterId: registerId,
        notes: `demo-polished sale #${i} (${guest.name})`,
        idempotencyKey: `demo-polished-dev-sale-${i}`,
      },
      expectStatuses: [201, 202, 400, 403, 409],
    });
    const data = unwrapData(body);
    const qr = data?.tse?.qrPayload || data?.tse?.QrPayload;
    const receipt = data?.tse?.receiptNumber || data?.tse?.ReceiptNumber;
    const replay = Boolean(
      body?.idempotency?.replay
      || body?.idempotentReplay
      || data?.idempotentReplay,
    );
    if ((status === 201 || status === 202) && replay) {
      stats.skipped += 1;
      log(`Sale ${i}: already stored (idempotent)`);
    } else if (status === 201 || status === 202) {
      stats.salesCreated += 1;
      log(`Sale ${i}: receipt ${receipt || 'n/a'}, QR ${qr ? `yes (${String(qr).length} chars)` : 'missing'}`);
    } else if (status === 409) {
      stats.skipped += 1;
      log(`Sale ${i}: already stored (idempotent)`);
    } else {
      stats.errors += 1;
      warn(`Sale ${i} failed (${status}: ${body?.message || body?.code || 'no message'})`);
    }
  }
}

async function voucherNoteExists(token, note) {
  let page = 1;
  for (;;) {
    const { body, status } = await api('GET', `/api/admin/vouchers?page=${page}&pageSize=100`, {
      token,
      expectStatuses: [200, 403],
    });
    if (status !== 200) return false;
    const data = unwrapData(body) ?? body;
    const items = data?.items ?? data?.Items ?? [];
    if (!Array.isArray(items) || items.length === 0) return false;
    for (const item of items) {
      if (!item?.id) continue;
      if (item.initialAmount !== 25 && item.initialAmount !== 50 && item.InitialAmount !== 25 && item.InitialAmount !== 50) {
        continue;
      }
      const { body: detailBody, status: detailStatus } = await api('GET', `/api/admin/vouchers/${item.id}`, {
        token,
        expectStatuses: [200, 404],
      });
      if (detailStatus !== 200) continue;
      const detail = unwrapData(detailBody) ?? detailBody;
      const stored = detail?.internalNote ?? detail?.InternalNote ?? '';
      if (stored === note) return true;
    }
    const total = data?.totalCount ?? data?.TotalCount ?? items.length;
    if (page * 100 >= total) return false;
    page += 1;
    if (page > 5) return false;
  }
}

async function ensureVouchers(token) {
  for (const spec of VOUCHERS) {
    if (await voucherNoteExists(token, spec.note)) {
      stats.skipped += 1;
      log(`Voucher ${spec.amount} EUR already present`);
      continue;
    }
    const { status, body } = await api('POST', '/api/admin/vouchers', {
      token,
      body: {
        initialAmount: spec.amount,
        currency: 'EUR',
        expiryMode: 'DefaultOneYear',
        note: spec.note,
      },
      expectStatuses: [201, 400, 403],
    });
    const created = unwrapData(body) ?? body;
    if (status === 201 && (created?.id || created?.Id)) {
      stats.vouchersIssued += 1;
      log(`Voucher ${spec.amount} EUR issued, remaining equals the initial amount`);
    } else {
      stats.errors += 1;
      warn(`Voucher ${spec.amount} EUR was not issued (${status})`);
    }
  }
}

async function listOnlineOrders(token) {
  const { body, status } = await api('GET', '/api/admin/online-orders?take=100', {
    token,
    expectStatuses: [200, 403],
  });
  if (status !== 200) return null;
  const data = unwrapData(body) ?? body;
  return data?.orders ?? data?.Orders ?? [];
}

async function ensureOnlineOrders(token, products) {
  if (products.length === 0) {
    warn('No products for online orders');
    return;
  }
  const existing = await listOnlineOrders(token);
  if (existing === null) {
    warn('Online-order inbox is not readable with this login. Skipping create so a re-run cannot duplicate rows.');
    stats.errors += 1;
    return;
  }
  const notes = new Set(existing.map((order) => order?.notes || order?.Notes).filter(Boolean));
  for (let i = 0; i < ONLINE_ORDERS.length; i += 1) {
    const spec = ONLINE_ORDERS[i];
    if (notes.has(spec.note)) {
      stats.skipped += 1;
      log(`Online order ${spec.label} already present`);
      continue;
    }
    const guest = CUSTOMERS[i];
    const product = products[i % products.length];
    const { status, body } = await api('POST', '/api/public/online-orders', {
      body: {
        tenant: config.tenantSlug,
        customerName: guest.name,
        customerPhone: guest.phone.replace(/\s+/g, ''),
        customerEmail: guest.email,
        orderType: spec.orderType,
        deliveryAddress: spec.orderType === 'delivery' ? guest.address : null,
        notes: spec.note,
        paymentMethod: 'cash',
        source: 'web',
        items: [{ productId: product.id, quantity: 1 }],
      },
      expectStatuses: [200, 201, 400, 404, 409],
    });
    if ((status === 200 || status === 201) && (body?.succeeded || body?.Succeeded || body?.orderId || body?.OrderId)) {
      stats.onlineOrdersCreated += 1;
      log(`Online order ${spec.label} created (website inbox, not a signed marketplace webhook)`);
    } else {
      stats.errors += 1;
      warn(`Online order ${spec.label} failed (${status}): ${JSON.stringify(body).slice(0, 240)}`);
    }
  }
}

function printSummary() {
  log('');
  log('── Polished demo seed ──');
  log(`  Products created:  ${stats.productsCreated}`);
  log(`  Customers created: ${stats.customersCreated}`);
  log(`  Tables opened:     ${stats.tablesOpened}`);
  log(`  Sales created:     ${stats.salesCreated}`);
  log(`  Vouchers issued:   ${stats.vouchersIssued}`);
  log(`  Online orders:     ${stats.onlineOrdersCreated}`);
  log(`  Skipped:           ${stats.skipped}`);
  log(`  Errors:            ${stats.errors}`);
}

async function main() {
  log(`Polished demo seed → ${config.baseUrl}`);
  if (config.dryRun) warn('SEED_DRY_RUN=1 — mutating requests are not sent');
  await assertSafeEnvironment();
  const adminToken = await login(config.adminEmail, config.adminPassword, 'admin');
  const cashierToken = await login(config.cashierEmail, config.cashierPassword, 'pos');
  const products = await ensureProducts(adminToken);
  await ensureCustomers(adminToken);
  const register = await prepareRegister(adminToken, cashierToken);
  const shiftOpen = register.status === 2 || await openRegisterForCashier(cashierToken, register.id);
  if (shiftOpen) await preferRegisterForCashier(cashierToken, register.id);
  await ensureTables(cashierToken);
  if (shiftOpen) await ensureSales(cashierToken, products, register.id);
  else warn('Sales skipped because the cashier has no open shift');
  await ensureVouchers(adminToken);
  await ensureOnlineOrders(adminToken, products);
  printSummary();
  if (stats.errors > 0) process.exitCode = 1;
}

main().catch((err) => {
  if (!process.exitCode) process.exitCode = 1;
  console.error(err instanceof Error ? err.message : err);
});
