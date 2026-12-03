export type DailySalesProduct = {
  name: string;
  quantity: number;
};

export type DailySalesPayment = {
  label: string;
  count: number;
  amount: number;
};

export type DailySalesSummary = {
  gross: number;
  net: number;
  vat: number;
  receiptCount: number;
  topProducts: DailySalesProduct[];
  payments: DailySalesPayment[];
};

const PAYMENT_LABELS: Record<string, string> = {
  '0': 'Bar',
  '1': 'Karte',
  '2': 'Überweisung',
  '3': 'Scheck',
  '4': 'Gutschein',
  '5': 'Mobil',
};

function asRecord(value: unknown): Record<string, unknown> | null {
  if (value && typeof value === 'object' && !Array.isArray(value)) {
    return value as Record<string, unknown>;
  }
  return null;
}

function asNumber(value: unknown): number {
  const n = typeof value === 'number' ? value : typeof value === 'string' ? Number(value) : Number.NaN;
  return Number.isFinite(n) ? n : 0;
}

function round2(value: number): number {
  return Math.round((value + Number.EPSILON) * 100) / 100;
}

function paymentLabel(methodKey: string): string {
  const key = methodKey.trim();
  return PAYMENT_LABELS[key] ?? (key.length > 0 ? key : 'Sonstige');
}

function readProducts(movement: unknown): DailySalesProduct[] {
  const root = asRecord(movement);
  const raw = root?.topSellingByQuantity ?? root?.TopSellingByQuantity ?? root?.lines ?? root?.Lines;
  if (!Array.isArray(raw)) return [];

  const products = raw
    .map((item) => {
      const row = asRecord(item);
      if (!row) return null;
      const name = String(row.productName ?? row.ProductName ?? '').trim();
      const quantity = asNumber(row.quantitySold ?? row.QuantitySold ?? row.quantity ?? row.Quantity);
      if (!name || quantity <= 0) return null;
      return { name, quantity };
    })
    .filter((row): row is DailySalesProduct => row !== null);

  return products
    .sort((a, b) => b.quantity - a.quantity || a.name.localeCompare(b.name, 'de'))
    .slice(0, 5);
}

function readPayments(summary: Record<string, unknown> | null): DailySalesPayment[] {
  const raw = summary?.byPaymentMethod ?? summary?.ByPaymentMethod;
  const buckets = new Map<string, DailySalesPayment>();
  for (const label of ['Bar', 'Karte']) {
    buckets.set(label, { label, count: 0, amount: 0 });
  }

  if (Array.isArray(raw)) {
    for (const item of raw) {
      const row = asRecord(item);
      if (!row) continue;
      const label = paymentLabel(String(row.methodKey ?? row.MethodKey ?? ''));
      const current = buckets.get(label) ?? { label, count: 0, amount: 0 };
      current.count += asNumber(row.count ?? row.Count);
      current.amount = round2(current.amount + asNumber(row.totalAmount ?? row.TotalAmount));
      buckets.set(label, current);
    }
  }

  const ordered = ['Bar', 'Karte', ...Array.from(buckets.keys()).filter((label) => label !== 'Bar' && label !== 'Karte')];
  return ordered.map((label) => buckets.get(label)!).filter((row) => row.count > 0 || row.label === 'Bar' || row.label === 'Karte');
}

/** Combines the operational summary and product-movement payloads into the cashier card. */
export function parseDailySalesSummary(summary: unknown, movement: unknown): DailySalesSummary {
  const root = asRecord(summary);
  const gross = round2(asNumber(root?.grossTotalAmount ?? root?.GrossTotalAmount));
  const vat = round2(asNumber(root?.taxTotalAmount ?? root?.TaxTotalAmount));
  const payments = readPayments(root);
  const saleCount = payments.reduce((sum, row) => sum + row.count, 0);

  return {
    gross,
    net: round2(gross - vat),
    vat,
    receiptCount: saleCount,
    topProducts: readProducts(movement),
    payments,
  };
}
