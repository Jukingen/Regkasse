import { beforeEach, describe, expect, it, jest } from '@jest/globals';

import { printSyncedOfflineReceipts } from '../services/offline/printSyncedOfflineReceipts';

const mockGetAllQueueEntries = jest.fn() as jest.MockedFunction<
  () => Promise<Array<{ status: string; syncedPaymentId: string | null }>>
>;
const mockPrint = jest.fn() as jest.MockedFunction<(paymentId: string) => Promise<void>>;
const mockMem = new Map<string, string>();

jest.mock('../services/payment/pendingPaymentQueue', () => ({
  getAllQueueEntries: () => mockGetAllQueueEntries(),
}));

jest.mock('../services/receiptPrinter', () => ({
  receiptPrinter: {
    print: (paymentId: string) => mockPrint(paymentId),
  },
}));

jest.mock('../utils/storage', () => ({
  storage: {
    getItem: async (key: string) => mockMem.get(key) ?? null,
    setItem: async (key: string, value: string) => {
      mockMem.set(key, value);
    },
    removeItem: async (key: string) => {
      mockMem.delete(key);
    },
    multiRemove: async (keys: string[]) => {
      keys.forEach((k) => mockMem.delete(k));
    },
  },
}));

describe('printSyncedOfflineReceipts', () => {
  beforeEach(() => {
    mockMem.clear();
    mockGetAllQueueEntries.mockReset();
    mockPrint.mockReset();
    mockPrint.mockResolvedValue(undefined);
  });

  it('prints each newly signed payment once after replay', async () => {
    mockGetAllQueueEntries.mockResolvedValue([
      { status: 'Synced', syncedPaymentId: 'pay-1' },
      { status: 'Pending', syncedPaymentId: null },
      { status: 'Synced', syncedPaymentId: 'pay-2' },
    ]);

    await expect(printSyncedOfflineReceipts()).resolves.toEqual({ printed: 2, failed: 0 });
    expect(mockPrint).toHaveBeenCalledTimes(2);
    expect(mockPrint).toHaveBeenCalledWith('pay-1');
    expect(mockPrint).toHaveBeenCalledWith('pay-2');

    mockPrint.mockClear();
    await expect(printSyncedOfflineReceipts()).resolves.toEqual({ printed: 0, failed: 0 });
    expect(mockPrint).not.toHaveBeenCalled();
  });
});
