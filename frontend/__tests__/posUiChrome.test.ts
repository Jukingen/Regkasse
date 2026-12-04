import {
  DEFAULT_QUICK_CASH_BUTTONS,
  filterVisibleCategories,
  normalizeQuickCashButtons,
  orderCategories,
  orderProductsByCategory,
  quickCashPresets,
} from '../utils/posUiChrome';

const categories = [
  { id: 'drinks', name: 'Getränke' },
  { id: 'food', name: 'Speisen' },
  { id: 'dessert', name: 'Dessert' },
];

describe('hidden POS categories', () => {
  it('keeps every category when none are hidden', () => {
    expect(filterVisibleCategories(categories, [])).toEqual(categories);
  });

  it('drops categories whose id is hidden for the tenant', () => {
    expect(filterVisibleCategories(categories, ['food'])).toEqual([
      { id: 'drinks', name: 'Getränke' },
      { id: 'dessert', name: 'Dessert' },
    ]);
  });
});

describe('quick cash buttons', () => {
  it('uses 10, 20, and 50 when the tenant has not chosen amounts', () => {
    expect(normalizeQuickCashButtons(undefined)).toEqual(DEFAULT_QUICK_CASH_BUTTONS);
    expect(quickCashPresets([])).toEqual([10, 20, 50]);
  });

  it('shows the tenant amounts instead of the built-in bill list', () => {
    expect(normalizeQuickCashButtons([5, 10, 20, 5])).toEqual([5, 10, 20]);
    expect(quickCashPresets([5, 10, 20])).toEqual([5, 10, 20]);
    expect(quickCashPresets([5, 10, 20])).not.toContain(100);
    expect(quickCashPresets([5, 10, 20])).not.toContain(500);
  });
});

const sortableCategories = [
  { id: 'id-drinks', key: 'drinks', name: 'Getränke' },
  { id: 'id-food', key: 'food', name: 'Speisen' },
  { id: 'id-dessert', key: 'dessert', name: 'Dessert' },
];

describe('category order', () => {
  it('keeps the catalog order when the tenant has not chosen one', () => {
    expect(orderCategories(sortableCategories, [])).toEqual(sortableCategories);
  });

  it('sorts by category key or name and leaves the rest in place', () => {
    expect(orderCategories(sortableCategories, ['dessert', 'Getränke']).map((category) => category.id)).toEqual([
      'id-dessert',
      'id-drinks',
      'id-food',
    ]);
  });

  it('orders products by the same category sequence', () => {
    const products = [
      { id: 'cola', categoryId: 'id-drinks' },
      { id: 'soup', categoryId: 'id-food' },
      { id: 'water', categoryId: 'id-drinks' },
      { id: 'cake', categoryId: 'id-dessert' },
    ];
    const ordered = orderCategories(sortableCategories, ['food', 'drinks']);
    expect(orderProductsByCategory(products, ordered).map((product) => product.id)).toEqual([
      'soup',
      'cola',
      'water',
      'cake',
    ]);
  });
});
