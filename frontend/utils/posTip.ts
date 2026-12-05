export const DEFAULT_TIP_OPTIONS = [5, 10, 15];

const MAX_TIP_OPTIONS = 8;

export type TipLineItem = {
  name: 'Trinkgeld';
  quantity: 1;
  unitPrice: number;
  taxType: 'zerorate';
};

export function normalizeTipOptions(value: unknown): number[] {
  if (!Array.isArray(value)) return [...DEFAULT_TIP_OPTIONS];
  const result: number[] = [];
  for (const item of value) {
    const percent = typeof item === 'number' ? item : Number(item);
    if (!isTipPercent(percent)) continue;
    if (!result.includes(percent)) result.push(percent);
    if (result.length === MAX_TIP_OPTIONS) break;
  }
  return result.length > 0 ? result : [...DEFAULT_TIP_OPTIONS];
}

export function isTipPercent(value: number): boolean {
  if (!Number.isFinite(value) || value <= 0 || value > 100) return false;
  return Math.round(value * 100) === value * 100;
}

export function tipAmountFromPercent(baseAmount: number, percent: number): number {
  if (!Number.isFinite(baseAmount) || baseAmount <= 0 || !isTipPercent(percent)) return 0;
  return Math.round(baseAmount * percent) / 100;
}

export function parseCustomTip(text: string): number | null {
  const trimmed = text.trim().replace(',', '.');
  if (!/^\d+(\.\d{1,2})?$/.test(trimmed)) return null;
  const amount = Number(trimmed);
  if (!Number.isFinite(amount) || amount <= 0 || amount > 100_000) return null;
  return amount;
}

export function resolveTipEuros(input: {
  baseAmount: number;
  selectedPercent: number | null;
  customText: string;
}): number {
  if (input.customText.trim().length > 0) return parseCustomTip(input.customText) ?? 0;
  if (input.selectedPercent == null) return 0;
  return tipAmountFromPercent(input.baseAmount, input.selectedPercent);
}

export function buildTipLine(amount: number): TipLineItem | null {
  if (!Number.isFinite(amount) || amount <= 0) return null;
  const unitPrice = Math.round(amount * 100) / 100;
  if (unitPrice <= 0) return null;
  return { name: 'Trinkgeld', quantity: 1, unitPrice, taxType: 'zerorate' };
}

export function appendTipNote(notes: string | undefined, tipAmount: number): string {
  const line = buildTipLine(tipAmount);
  const base = notes?.trim() ?? '';
  if (!line) return base;
  const tipNote = `Trinkgeld: ${line.unitPrice.toFixed(2)}`;
  return base.length > 0 ? `${base}\n${tipNote}` : tipNote;
}

/**
 * Adds the tip to the payment body. Catalog lines stay unchanged: the payment
 * pipeline prices every product line, and a product-less Trinkgeld row would be rejected.
 * `tipAmount` is the supported request field. The same amount is also written into notes,
 * which the existing payment save already stores.
 */
export function attachTipToPaymentRequest<T extends { notes?: string; tipAmount?: number }>(
  request: T,
  tipAmount: number,
): T & { tipAmount?: number } {
  const line = buildTipLine(tipAmount);
  if (!line) return request;
  return {
    ...request,
    tipAmount: line.unitPrice,
    notes: appendTipNote(request.notes, line.unitPrice),
  };
}
