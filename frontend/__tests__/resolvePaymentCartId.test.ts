import { beforeEach, describe, expect, it, jest } from '@jest/globals';

const mockGetCurrentCart = jest.fn<(tableNumber: number) => Promise<{ cartId?: string }>>();
const mockGetJson = jest.fn<(key: string) => Promise<unknown>>();

jest.mock('../services/api/cartService', () => ({
  cartService: {
    getCurrentCart: (tableNumber: number) => mockGetCurrentCart(tableNumber),
  },
}));

jest.mock('../utils/storage', () => ({
  storage: {
    getJson: (key: string) => mockGetJson(key),
  },
}));

import { resolvePaymentCartId } from '../utils/resolvePaymentCartId';

describe('resolvePaymentCartId', () => {
  beforeEach(() => {
    mockGetCurrentCart.mockReset();
    mockGetJson.mockReset();
    mockGetJson.mockResolvedValue(null);
  });

  it('returns the server cart id when the API is reachable', async () => {
    mockGetCurrentCart.mockResolvedValue({ cartId: 'server-cart' });
    await expect(resolvePaymentCartId(3, 'local-cart')).resolves.toBe('server-cart');
  });

  it('falls back to the local cart id when the cart fetch fails', async () => {
    mockGetCurrentCart.mockRejectedValue(new Error('Sepet getirilemedi'));
    await expect(resolvePaymentCartId(3, 'local-cart')).resolves.toBe('local-cart');
  });

  it('falls back to the persisted table cart id', async () => {
    mockGetCurrentCart.mockRejectedValue(new Error('Sepet getirilemedi'));
    mockGetJson.mockResolvedValue({
      state: { cartsByTable: { '3': { cartId: 'stored-cart' } } },
    });
    await expect(resolvePaymentCartId(3)).resolves.toBe('stored-cart');
  });
});
