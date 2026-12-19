import { PAYMENT_COVERAGE_TOLERANCE_EUR, parsePosLocaleDecimal } from './posPaymentCoverage';

export type SplitTenderMethod = 'cash' | 'card' | string;

export type SplitTender = {
  method: SplitTenderMethod;
  /** Amount applied to the sale (cash overpay is not included). */
  amount: number;
  /** Cash handed over. Equals `amount` when the cashier pays the cash portion exactly. */
  tendered?: number;
};

const round2 = (n: number) => Math.round(n * 100) / 100;

export function splitAppliedTotal(tenders: readonly SplitTender[]): number {
  return round2(tenders.reduce((sum, tender) => sum + Math.max(0, tender.amount), 0));
}

export function splitRemainingAmount(totalAmount: number, tenders: readonly SplitTender[]): number {
  return round2(Math.max(0, totalAmount - splitAppliedTotal(tenders)));
}

export function splitCashChange(tenders: readonly SplitTender[]): number | null {
  const cash = tenders.find((tender) => tender.method === 'cash');
  if (!cash) return null;
  const tendered = cash.tendered ?? cash.amount;
  const change = round2(tendered - cash.amount);
  return change > 0 ? change : null;
}

export function canCompleteSplitPayment(totalAmount: number, tenders: readonly SplitTender[]): boolean {
  if (tenders.length < 2) return false;
  if (tenders.some((tender) => !Number.isFinite(tender.amount) || tender.amount <= 0)) return false;
  return Math.abs(splitAppliedTotal(tenders) - totalAmount) <= PAYMENT_COVERAGE_TOLERANCE_EUR;
}

/**
 * Apply one cashier entry. Card (and other non-cash) cannot exceed Restbetrag.
 * Cash may exceed Restbetrag; the extra is change and the applied cash equals Restbetrag.
 */
export function applySplitTender(args: {
  totalAmount: number;
  tenders: readonly SplitTender[];
  method: SplitTenderMethod;
  enteredAmount: number;
}): { ok: true; tenders: SplitTender[]; change: number | null } | { ok: false; reason: 'invalid' | 'overpay' | 'duplicate' } {
  const entered = round2(args.enteredAmount);
  if (!Number.isFinite(entered) || entered <= 0) return { ok: false, reason: 'invalid' };
  if (args.tenders.some((tender) => tender.method === args.method)) {
    return { ok: false, reason: 'duplicate' };
  }

  const remaining = splitRemainingAmount(args.totalAmount, args.tenders);
  if (remaining <= PAYMENT_COVERAGE_TOLERANCE_EUR) return { ok: false, reason: 'overpay' };

  if (args.method !== 'cash' && entered - remaining > PAYMENT_COVERAGE_TOLERANCE_EUR) {
    return { ok: false, reason: 'overpay' };
  }

  const applied = args.method === 'cash' ? Math.min(entered, remaining) : entered;
  const tender: SplitTender = {
    method: args.method,
    amount: round2(applied),
    tendered: args.method === 'cash' ? entered : applied,
  };
  const next = [...args.tenders, tender];
  return { ok: true, tenders: next, change: splitCashChange(next) };
}

export function parseSplitAmountInput(raw: string): number {
  return parsePosLocaleDecimal(raw);
}

/** Display list: tenant presets, plus 100 € when missing, used by the cash tender row. */
export function cashTenderPresets(tenantPresets: readonly number[]): number[] {
  const unique: number[] = [];
  for (const amount of tenantPresets) {
    if (!unique.includes(amount)) unique.push(amount);
  }
  if (!unique.includes(100)) unique.push(100);
  return unique;
}
