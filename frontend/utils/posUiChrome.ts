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

const MAX_CATEGORY_ORDER = 200;
const MAX_CATEGORY_ORDER_TOKEN_LENGTH = 100;

export type CategoryOrderItem = { id: string; name: string; key?: string | null };

export function normalizeCategoryOrder(value: unknown): string[] {
  if (!Array.isArray(value)) return [];
  const result: string[] = [];
  for (const item of value) {
    if (typeof item !== 'string') continue;
    const token = item.trim();
    if (token.length === 0 || token.length > MAX_CATEGORY_ORDER_TOKEN_LENGTH) continue;
    if (!result.includes(token)) result.push(token);
    if (result.length === MAX_CATEGORY_ORDER) break;
  }
  return result;
}

function categoryMatchesToken(category: CategoryOrderItem, token: string): boolean {
  if (category.id === token) return true;
  if (category.key && category.key === token) return true;
  return category.name.localeCompare(token, undefined, { sensitivity: 'accent' }) === 0;
}

export function orderCategories<T extends CategoryOrderItem>(
  categories: readonly T[],
  categoryOrder: readonly string[]
): T[] {
  if (categoryOrder.length === 0) return [...categories];
  return categories
    .map((category, index) => {
      const rank = categoryOrder.findIndex((token) => categoryMatchesToken(category, token));
      return { category, index, rank: rank >= 0 ? rank : Number.POSITIVE_INFINITY };
    })
    .sort((left, right) => left.rank - right.rank || left.index - right.index)
    .map((entry) => entry.category);
}

export function orderProductsByCategory<T extends { categoryId?: string | null }>(
  products: readonly T[],
  orderedCategories: readonly { id: string }[]
): T[] {
  if (orderedCategories.length === 0) return [...products];
  const rank = new Map(orderedCategories.map((category, index) => [category.id, index]));
  return products
    .map((product, index) => ({
      product,
      index,
      rank: product.categoryId && rank.has(product.categoryId) ? rank.get(product.categoryId)! : Number.POSITIVE_INFINITY,
    }))
    .sort((left, right) => left.rank - right.rank || left.index - right.index)
    .map((entry) => entry.product);
}

export function quickCashPresets(buttons: readonly number[]): number[] {
  return buttons.length > 0 ? [...buttons] : [...DEFAULT_QUICK_CASH_BUTTONS];
}

function isQuickCashAmount(value: number): boolean {
  if (!Number.isFinite(value) || value <= 0 || value > 100_000) return false;
  return Math.round(value * 100) === value * 100;
}
