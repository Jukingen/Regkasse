import { beforeEach, describe, expect, it, jest } from '@jest/globals';

const mockMem = new Map<string, string>();

jest.mock('../utils/storage', () => ({
  storage: {
    getItem: async (key: string) => mockMem.get(key) ?? null,
    setItem: async (key: string, value: string) => {
      mockMem.set(key, value);
    },
  },
}));

import {
  clearTablePendingPaid,
  isTablePendingPaid,
  markTablePendingPaid,
} from '../services/cart/offlinePendingPaidTables';

describe('offlinePendingPaidTables', () => {
  beforeEach(() => {
    mockMem.clear();
  });

  it('marks and clears a table paid into the offline queue', async () => {
    expect(await isTablePendingPaid(3)).toBe(false);
    await markTablePendingPaid(3);
    expect(await isTablePendingPaid(3)).toBe(true);
    await clearTablePendingPaid(3);
    expect(await isTablePendingPaid(3)).toBe(false);
  });
});
