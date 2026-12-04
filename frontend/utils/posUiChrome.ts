export const DEFAULT_QUICK_CASH_BUTTONS = [10, 20, 50];

const MAX_HIDDEN_CATEGORIES = 200;
const MAX_CATEGORY_ID_LENGTH = 80;
const MAX_QUICK_CASH_BUTTONS = 12;

export function normalizeHiddenCategories(value: unknown): string[] {
  if (!Array.isArray(value)) return [];
  const result: string[] = [];
  for (const item of value) {
    if (typeof item !== 'string') continue;
    const id = item.trim();
    if (id.length === 0 || id.length > MAX_CATEGORY_ID_LENGTH) continue;
    if (!result.includes(id)) result.push(id);
    if (result.length === MAX_HIDDEN_CATEGORIES) break;
  }
  return result;
}

export function normalizeQuickCashButtons(value: unknown): number[] {
  if (!Array.isArray(value)) return [...DEFAULT_QUICK_CASH_BUTTONS];
  const result: number[] = [];
  for (const item of value) {
    const amount = typeof item === 'number' ? item : Number(item);
    if (!isQuickCashAmount(amount)) continue;
    if (!result.includes(amount)) result.push(amount);
    if (result.length === MAX_QUICK_CASH_BUTTONS) break;
  }
  return result.length > 0 ? result : [...DEFAULT_QUICK_CASH_BUTTONS];
}

export function filterVisibleCategories<T extends { id: string }>(
  categories: readonly T[],
  hiddenCategories: readonly string[]
): T[] {
  if (hiddenCategories.length === 0) return [...categories];
  const hidden = new Set(hiddenCategories);
  return categories.filter((category) => !hidden.has(category.id));
}

export function quickCashPresets(buttons: readonly number[]): number[] {
  return buttons.length > 0 ? [...buttons] : [...DEFAULT_QUICK_CASH_BUTTONS];
}

function isQuickCashAmount(value: number): boolean {
  if (!Number.isFinite(value) || value <= 0 || value > 100_000) return false;
  return Math.round(value * 100) === value * 100;
}
