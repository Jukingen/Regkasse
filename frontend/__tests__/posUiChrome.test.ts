import {
  DEFAULT_QUICK_CASH_BUTTONS,
  filterVisibleCategories,
  normalizeQuickCashButtons,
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
