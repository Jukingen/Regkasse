import { describe, expect, it } from '@jest/globals';

import { shouldLoadPosStatusOverview } from '../utils/posStatusOverviewAccess';

const cashier = {
  id: 'cashier1',
  role: 'Cashier',
  permissions: ['kitchen.view', 'cart.view'],
};

describe('shouldLoadPosStatusOverview', () => {
  it('does not call the overview endpoint while Cashier is on the kitchen display', () => {
    expect(shouldLoadPosStatusOverview(cashier, ['(tabs)', 'kitchen-display'])).toBe(false);
  });

  it('still loads the overview for Cashier on the cash register', () => {
    expect(shouldLoadPosStatusOverview(cashier, ['(tabs)', 'cash-register'])).toBe(true);
  });

  it('does not load the overview for Kitchen, which has no cart.view', () => {
    expect(
      shouldLoadPosStatusOverview(
        { id: 'chef1', role: 'Kitchen', permissions: ['kitchen.view', 'kitchen.update'] },
        ['(tabs)', 'cash-register']
      )
    ).toBe(false);
  });
});
