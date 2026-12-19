export type PaymentMethodBucket = 'cash' | 'card' | 'voucher' | 'other';

export type PaymentMethodSlice = {
  key: PaymentMethodBucket;
  value: number;
};

export type SalesTrendPoint = {
  key: string;
  label: string;
  value: number;
};

export type SalesTrendMode = 'daily' | 'weekly';

const CASH_KEYS = new Set(['cash', 'bar', 'barzahlung', 'bargeld']);
const CARD_KEYS = new Set(['card', 'karte', 'kartenzahlung', 'ec', 'credit', 'debit']);
const VOUCHER_KEYS = new Set(['voucher', 'gutschein']);

export function classifyPaymentMethod(method: string | null | undefined): PaymentMethodBucket {
  const key = (method ?? '').trim().toLowerCase();
  if (CASH_KEYS.has(key) || key.includes('bar')) return 'cash';
  if (CARD_KEYS.has(key) || key.includes('karte') || key.includes('card')) return 'card';
  if (VOUCHER_KEYS.has(key) || key.includes('gutschein') || key.includes('voucher')) return 'voucher';
  return 'other';
}

export function aggregatePaymentMethodSlices(
  items: { paymentMethod: string; totalAmount: number; isStorno?: boolean; isRefund?: boolean }[]
): PaymentMethodSlice[] {
  const totals: Record<PaymentMethodBucket, number> = {
    cash: 0,
    card: 0,
    voucher: 0,
    other: 0,
  };

  for (const item of items) {
    if (item.isStorno || item.isRefund) continue;
    const amount = Number.isFinite(item.totalAmount) ? Math.abs(item.totalAmount) : 0;
    totals[classifyPaymentMethod(item.paymentMethod)] += amount;
  }

  return (['cash', 'card', 'voucher', 'other'] as const)
    .map((key) => ({ key, value: totals[key] }))
    .filter((slice) => slice.value > 0);
}

function localDateKeyFromDate(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

function localDateKey(iso: string): string | null {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) return null;
  return localDateKeyFromDate(date);
}

function startOfLocalDay(date: Date): Date {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate());
}

function addDays(date: Date, days: number): Date {
  const next = new Date(date);
  next.setDate(next.getDate() + days);
  return next;
}

function isoWeekKey(date: Date): string {
  const utc = new Date(Date.UTC(date.getFullYear(), date.getMonth(), date.getDate()));
  const day = utc.getUTCDay() || 7;
  utc.setUTCDate(utc.getUTCDate() + 4 - day);
  const yearStart = new Date(Date.UTC(utc.getUTCFullYear(), 0, 1));
  const week = Math.ceil(((utc.getTime() - yearStart.getTime()) / 86400000 + 1) / 7);
  return `${utc.getUTCFullYear()}-W${String(week).padStart(2, '0')}`;
}

export function buildDailySalesTrend(
  items: { createdAt: string; totalAmount: number; isStorno?: boolean; isRefund?: boolean }[],
  now: Date = new Date(),
  dayCount = 7
): SalesTrendPoint[] {
  const totals = new Map<string, number>();
  for (const item of items) {
    if (item.isStorno || item.isRefund) continue;
    const key = localDateKey(item.createdAt);
    if (!key) continue;
    const amount = Number.isFinite(item.totalAmount) ? item.totalAmount : 0;
    totals.set(key, (totals.get(key) ?? 0) + amount);
  }

  const end = startOfLocalDay(now);
  const points: SalesTrendPoint[] = [];
  for (let offset = dayCount - 1; offset >= 0; offset -= 1) {
    const day = addDays(end, -offset);
    const key = localDateKeyFromDate(day);
    const label = `${String(day.getDate()).padStart(2, '0')}.${String(day.getMonth() + 1).padStart(2, '0')}`;
    points.push({ key, label, value: totals.get(key) ?? 0 });
  }
  return points;
}

export function buildWeeklySalesTrend(daily: SalesTrendPoint[]): SalesTrendPoint[] {
  const buckets = new Map<string, { label: string; value: number }>();
  for (const point of daily) {
    const date = new Date(`${point.key}T00:00:00`);
    if (Number.isNaN(date.getTime())) continue;
    const key = isoWeekKey(date);
    const existing = buckets.get(key);
    if (existing) {
      existing.value += point.value;
    } else {
      buckets.set(key, { label: key.slice(-3), value: point.value });
    }
  }
  return [...buckets.entries()].map(([key, bucket]) => ({
    key,
    label: bucket.label,
    value: bucket.value,
  }));
}

export function buildSalesTrend(
  items: { createdAt: string; totalAmount: number; isStorno?: boolean; isRefund?: boolean }[],
  mode: SalesTrendMode,
  now: Date = new Date()
): SalesTrendPoint[] {
  const daily = buildDailySalesTrend(items, now, 7);
  return mode === 'weekly' ? buildWeeklySalesTrend(daily) : daily;
}
