import { beforeEach, describe, expect, it, jest } from '@jest/globals';

import {
  clearPendingPaymentQueue,
  enqueuePendingPayment,
  getPendingPaymentQueue,
  syncPendingPaymentQueue,
  type PendingPaymentPayload,
} from '../services/payment/pendingPaymentQueue';

const mockMem = new Map<string, string>();
const mockPost = jest.fn<(url: string, body?: unknown) => Promise<unknown>>();

jest.mock('../services/api/config', () => ({
  apiClient: {
    post: (url: string, body?: unknown) => mockPost(url, body),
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
    clear: async () => {
      mockMem.clear();
    },
    getAllKeys: async () => Array.from(mockMem.keys()),
  },
}));

jest.mock('../utils/eventEmitter', () => ({
  eventEmitter: {
    emit: jest.fn(),
    on: jest.fn(),
    off: jest.fn(),
  },
}));

jest.mock('../services/cart/offlinePendingPaidTables', () => ({
  clearTablePendingPaid: jest.fn(async () => undefined),
}));

function cashPayload(idempotencyKey: string, totalAmount: number): PendingPaymentPayload {
  return {
    customerId: '00000000-0000-0000-0000-000000000001',
    items: [{ productId: '11111111-1111-1111-1111-111111111111', quantity: 1, taxType: 'Reduced' }],
    payment: { method: 'cash', tseRequired: true, amount: totalAmount },
    tableNumber: 1,
    totalAmount,
    cashRegisterId: '22222222-2222-2222-2222-222222222222',
    idempotencyKey,
  };
}

describe('pendingPaymentQueue replay order', () => {
  beforeEach(async () => {
    mockMem.clear();
    mockPost.mockReset();
    await clearPendingPaymentQueue();
  });

  it('returns pending payments by client sequence even if storage order is reversed', async () => {
    const firstId = await enqueuePendingPayment(cashPayload('idem-1', 10));
    const secondId = await enqueuePendingPayment(cashPayload('idem-2', 12));
    const raw = JSON.parse(mockMem.get('@regkasse/offline_transactions_v1') ?? '[]') as {
      queueId: string;
    }[];
    mockMem.set('@regkasse/offline_transactions_v1', JSON.stringify([...raw].reverse()));

    const pending = await getPendingPaymentQueue();
    expect(pending.map((row) => row.queueId)).toEqual([firstId, secondId]);
    expect(pending.map((row) => row.clientSequenceNumber)).toEqual([1, 2]);
  });

  it('coalesces concurrent replay calls into a single backend batch', async () => {
    const queueId = await enqueuePendingPayment(cashPayload('idem-sync', 10));
    let release: (() => void) | undefined;
    mockPost.mockImplementation(
      () =>
        new Promise((resolve) => {
          release = () => {
            resolve({
              success: true,
              data: [
                {
                  requestedOfflineTransactionId: queueId,
                  offlineTransactionId: queueId,
                  status: 'Synced',
                  syncedPaymentId: 'pay-1',
                },
              ],
            });
          };
        })
    );

    const first = syncPendingPaymentQueue();
    const second = syncPendingPaymentQueue();
    for (let i = 0; i < 50 && mockPost.mock.calls.length === 0; i += 1) {
      await new Promise((resolve) => setTimeout(resolve, 0));
    }
    expect(mockPost).toHaveBeenCalledTimes(1);
    release?.();
    await expect(Promise.all([first, second])).resolves.toEqual([
      { processed: 1, failed: 0 },
      { processed: 1, failed: 0 },
    ]);
  });
});
