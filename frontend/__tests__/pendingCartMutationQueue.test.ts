import { describe, it, expect, beforeEach, jest } from '@jest/globals';

import {
  enqueueCartMutation,
  getPendingCartMutations,
  getAllCartMutationEntries,
  countPendingCartMutations,
  clearCartMutationQueueForTests,
  syncPendingCartMutations,
} from '../services/cart/pendingCartMutationQueue';

const mockMem = new Map<string, string>();
const mockPost = jest.fn<(url: string, body?: unknown) => Promise<unknown>>();
const mockPut = jest.fn<(url: string, body?: unknown) => Promise<unknown>>();
const mockDelete = jest.fn<(url: string) => Promise<unknown>>();

jest.mock('../services/api/config', () => ({
  apiClient: {
    post: (url: string, body?: unknown) => mockPost(url, body),
    put: (url: string, body?: unknown) => mockPut(url, body),
    delete: (url: string) => mockDelete(url),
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

describe('pendingCartMutationQueue', () => {
  beforeEach(async () => {
    mockMem.clear();
    mockPost.mockReset();
    mockPut.mockReset();
    mockDelete.mockReset();
    await clearCartMutationQueueForTests();
  });

  it('enqueues add_item mutation with monotonic sequence per table', async () => {
    const id1 = await enqueueCartMutation(3, {
      kind: 'add_item',
      productId: 'p1',
      quantity: 1,
    });
    const id2 = await enqueueCartMutation(3, {
      kind: 'add_item',
      productId: 'p2',
      quantity: 2,
    });

    expect(id1).not.toBe(id2);
    const pending = await getPendingCartMutations();
    expect(pending).toHaveLength(2);
    expect(pending[0].clientSequenceNumber).toBe(1);
    expect(pending[1].clientSequenceNumber).toBe(2);
    expect(pending[0].tableNumber).toBe(3);
  });

  it('deduplicates by idempotencyKey for pending entries', async () => {
    const key = 'idem-add-p1-table-5';
    const id1 = await enqueueCartMutation(
      5,
      { kind: 'add_item', productId: 'p1', quantity: 1 },
      key
    );
    const id2 = await enqueueCartMutation(
      5,
      { kind: 'add_item', productId: 'p1', quantity: 1 },
      key
    );
    expect(id1).toBe(id2);
    expect(await countPendingCartMutations()).toBe(1);
  });

  it('tracks separate sequence counters per table', async () => {
    await enqueueCartMutation(1, { kind: 'clear_cart' });
    await enqueueCartMutation(2, { kind: 'clear_cart' });
    const pending = await getPendingCartMutations();
    const t1 = pending.find((e) => e.tableNumber === 1);
    const t2 = pending.find((e) => e.tableNumber === 2);
    expect(t1?.clientSequenceNumber).toBe(1);
    expect(t2?.clientSequenceNumber).toBe(1);
  });

  it('replays pending add_item mutations in sequence order', async () => {
    mockPost.mockResolvedValue({ ok: true });
    await enqueueCartMutation(3, { kind: 'add_item', productId: 'p1', quantity: 1 });
    await enqueueCartMutation(3, { kind: 'add_item', productId: 'p2', quantity: 2 });

    const result = await syncPendingCartMutations();

    expect(result).toEqual({ processed: 2, failed: 0 });
    expect(mockPost).toHaveBeenNthCalledWith(1, '/pos/cart/add-item', {
      productId: 'p1',
      quantity: 1,
      tableNumber: 3,
    });
    expect(mockPost).toHaveBeenNthCalledWith(2, '/pos/cart/add-item', {
      productId: 'p2',
      quantity: 2,
      tableNumber: 3,
    });
    expect(await countPendingCartMutations()).toBe(0);
    expect(await getAllCartMutationEntries()).toHaveLength(0);
  });
});
