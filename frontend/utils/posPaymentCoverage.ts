/** Cart gross tolerance for voucher + cash coverage (aligned with backend money rules). */
export const PAYMENT_COVERAGE_TOLERANCE_EUR = 0.02;

export function parsePosLocaleDecimal(input: string): number {
  const s = input.trim().replace(',', '.');
  if (!s) return NaN;
  return parseFloat(s);
}

export type OptionalCashTender = {
  fieldEmpty: boolean;
  parsed: number;
  /** Empty field → exact settlement (no change). */
  effectiveTender: number;
  isInsufficient: boolean;
};

/**
 * Change to hand back for a cash tender.
 * Returns null when the amount is missing, short, or exact (nothing to return).
 */
export function cashChangeDue(cashGiven: number, totalAmount: number): number | null {
  if (!Number.isFinite(cashGiven) || !Number.isFinite(totalAmount)) return null;
  const change = Math.round((cashGiven - totalAmount) * 100) / 100;
  return change > 0 ? change : null;
}

/**
 * Cash tendered by the customer, for the request's top-level `cashGiven`.
 * The backend stores it with the computed change (not part of the RKSV/TSE payload).
 * Sent only for a plain cash sale where the operator typed a valid, sufficient amount.
 * An empty field means exact payment, and a voucher split has no single tendered amount: send nothing.
 */
export function resolveCashGivenForRequest(args: {
  requiresCashAmount: boolean;
  voucherEnabled: boolean;
  tender: OptionalCashTender;
}): number | undefined {
  const { requiresCashAmount, voucherEnabled, tender } = args;
  if (!requiresCashAmount || voucherEnabled) return undefined;
  if (tender.fieldEmpty || tender.isInsufficient || !Number.isFinite(tender.parsed)) return undefined;
  return Math.round(tender.parsed * 100) / 100;
}

/** Optional Bar tender: empty means exact payment; a typed value must cover the rest. */
export function resolveOptionalCashTender(
  amountReceivedStr: string,
  settlementAmountDue: number
): OptionalCashTender {
  const fieldEmpty = amountReceivedStr.trim() === '';
  if (fieldEmpty) {
    return {
      fieldEmpty: true,
      parsed: Number.NaN,
      effectiveTender: Math.max(0, settlementAmountDue),
      isInsufficient: false,
    };
  }

  const parsed = parsePosLocaleDecimal(amountReceivedStr);
  const isInsufficient = !Number.isFinite(parsed) || parsed + 0.001 < settlementAmountDue;
  return {
    fieldEmpty: false,
    parsed: Number.isFinite(parsed) ? parsed : Number.NaN,
    effectiveTender: Number.isFinite(parsed) ? Math.max(0, parsed) : 0,
    isInsufficient,
  };
}

/**
 * Whether applied voucher EUR plus cash tender covers cart gross total (German decimal input).
 * When settlement Restbetrag is ~0, only the voucher portion must cover the cart total.
 * Empty cash received is treated as exact payment of the remaining amount.
 */
export function computeVoucherPlusCashCoversTotal(input: {
  voucherEnabled: boolean;
  appliedVoucherAmount: number;
  totalCartAmount: number;
  settlementAmountDue: number;
  requiresCashAmount: boolean;
  amountReceivedStr: string;
}): { sumPaid: number; coversTotal: boolean } {
  const v = input.voucherEnabled ? Math.max(0, input.appliedVoucherAmount) : 0;
  const cash = resolveOptionalCashTender(input.amountReceivedStr, input.settlementAmountDue);

  let sumPaid: number;
  if (!input.voucherEnabled) {
    sumPaid = input.requiresCashAmount ? cash.effectiveTender : input.totalCartAmount;
  } else if (input.settlementAmountDue <= PAYMENT_COVERAGE_TOLERANCE_EUR) {
    sumPaid = v;
  } else if (input.requiresCashAmount) {
    sumPaid = v + cash.effectiveTender;
  } else {
    sumPaid = v + Math.max(0, input.settlementAmountDue);
  }

  return {
    sumPaid,
    coversTotal: sumPaid >= input.totalCartAmount - PAYMENT_COVERAGE_TOLERANCE_EUR,
  };
}
