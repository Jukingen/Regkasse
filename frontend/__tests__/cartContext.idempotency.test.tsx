import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, renderHook, waitFor } from '@testing-library/react-native';
import React from 'react';

import { CartProvider, useCart, type Cart } from '../contexts/CartContext';
import {
  createCartIdempotencyKey,
  createEmptyCart,
  retainCartIdempotencyKey,
} from '../utils/tableCartUtils';

const mockPost = jest.fn<(url: string, body?: unknown) => Promise<unknown>>();
const mockGet = jest.fn<(url: string) => Promise<unknown>>();
const mockGetJson = jest.fn<(key: string) => Promise<unknown>>();
const mockSetJson = jest.fn<(key: string, value: unknown) => Promise<void>>();

jest.mock('../services/api/config', () => ({
  apiClient: {
    post: (url: string, body?: unknown) => mockPost(url, body),
    get: (url: string) => mockGet(url),
  },
}));

jest.mock('../utils/storage', () => ({
  storage: {
    getJson: (key: string) => mockGetJson(key),
    setJson: (key: string, value: unknown) => mockSetJson(key, value),
    getItem: jest.fn(async () => null),
    setItem: jest.fn(async () => undefined),
    removeItem: jest.fn(async () => undefined),
  },
}));

type StoredCartState = {
  state?: {
    activeTableId?: number;
    cartsByTable?: Record<string, Cart>;
  };
  version?: number;
};

function serverCart(lines: { id: string; productId: string; name: string; qty: number; unit: number }[]) {
  const total = lines.reduce((sum, line) => sum + line.qty * line.unit, 0);
  return {
    message: 'ok',
    cart: {
      Id: 'cart-row-1',
      CartId: 'cart-1',
      GrandTotalGross: total,
      Items: lines.map((line) => ({
        Id: line.id,
        ProductId: line.productId,
        ProductName: line.name,
        Quantity: line.qty,
        UnitPrice: line.unit,
        TotalPrice: line.qty * line.unit,
      })),
    },
  };
}

function persistedCartKey(tableNumber: number): string | undefined {
  for (let i = mockSetJson.mock.calls.length - 1; i >= 0; i -= 1) {
    const [storageKey, value] = mockSetJson.mock.calls[i] ?? [];
    if (storageKey !== 'cart-storage') continue;
    const carts = (value as StoredCartState | undefined)?.state?.cartsByTable;
    const cart = carts?.[String(tableNumber)] ?? carts?.[tableNumber as unknown as string];
    const key = cart?.idempotencyKey?.trim();
    if (key) return key;
  }
  return undefined;
}

const wrapper = ({ children }: { children: React.ReactNode }) => <CartProvider>{children}</CartProvider>;

const sampleCart = (overrides?: Partial<Cart>): Cart => ({
  items: [{ productId: 'p-kaffee', productName: 'Kaffee', qty: 1, unitPrice: 3.5, totalPrice: 3.5 }],
  grandTotalGross: 3.5,
  ...overrides,
});

describe('createCartIdempotencyKey / createEmptyCart', () => {
  it('returns a non-empty string', () => {
    const key = createCartIdempotencyKey();
    expect(typeof key).toBe('string');
    expect(key.trim().length).toBeGreaterThan(0);
  });

  it('gives two consecutive new carts different non-empty keys', () => {
    const first = createEmptyCart();
    const second = createEmptyCart();
    expect(first.idempotencyKey?.trim().length).toBeGreaterThan(0);
    expect(second.idempotencyKey?.trim().length).toBeGreaterThan(0);
    expect(second.idempotencyKey).not.toBe(first.idempotencyKey);
  });
});

describe('retainCartIdempotencyKey', () => {
  it('keeps the previous local key when the next cart has none', () => {
    const previous = sampleCart({ idempotencyKey: 'local-cart-key' });
    const next = sampleCart();
    const retained = retainCartIdempotencyKey(next, previous);
    expect(retained.idempotencyKey).toBe('local-cart-key');
    expect(retained.items).toEqual(next.items);
  });

  it('generates a new non-empty key when neither previous nor next has one', () => {
    const retained = retainCartIdempotencyKey(sampleCart(), sampleCart());
    expect(retained.idempotencyKey?.trim().length).toBeGreaterThan(0);
  });

  it('uses the next cart key when previous is absent', () => {
    const retained = retainCartIdempotencyKey(sampleCart({ idempotencyKey: 'stored-cart-key' }));
    expect(retained.idempotencyKey).toBe('stored-cart-key');
  });
});

describe('CartContext payment idempotency lifecycle', () => {
  beforeEach(() => {
    mockPost.mockReset();
    mockGet.mockReset();
    mockGetJson.mockReset();
    mockSetJson.mockReset();
    mockGetJson.mockResolvedValue(null);
    mockSetJson.mockResolvedValue(undefined);
  });

  it('restores a persisted idempotencyKey and writes the same key back', async () => {
    const savedKey = 'persisted-cart-idempotency-key';
    mockGetJson.mockImplementation(async (key: string) => {
      if (key !== 'cart-storage') return null;
      return {
        state: {
          activeTableId: 1,
          cartsByTable: {
            '1': sampleCart({ idempotencyKey: savedKey }),
          },
        },
        version: 0,
      };
    });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await waitFor(() => {
      expect(result.current.currentCart.idempotencyKey).toBe(savedKey);
    });

    await waitFor(() => {
      expect(persistedCartKey(1)).toBe(savedKey);
    });
  });

  it('returns the same key from ensurePaymentIdempotencyKey across calls after re-render', async () => {
    const { result } = await renderHook(() => useCart(), { wrapper });

    let first = '';
    await act(async () => {
      first = await result.current.ensurePaymentIdempotencyKey(1);
    });
    expect(first.trim().length).toBeGreaterThan(0);

    await waitFor(() => {
      expect(result.current.getCartForTable(1).idempotencyKey).toBe(first);
    });

    let second = '';
    await act(async () => {
      second = await result.current.ensurePaymentIdempotencyKey(1);
    });

    expect(second).toBe(first);
  });

  it('assigns a non-empty idempotencyKey after a successful addItem and persists it', async () => {
    mockPost.mockResolvedValueOnce(
      serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }])
    );

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    const key = result.current.currentCart.idempotencyKey;
    expect(key?.trim().length).toBeGreaterThan(0);

    await waitFor(() => {
      expect(persistedCartKey(1)).toBe(key);
    });
  });

  it('assigns a non-empty idempotencyKey after a populated fetchTableCart and persists it', async () => {
    mockGet.mockResolvedValueOnce({
      Id: 'cart-row-7',
      CartId: 'cart-7',
      GrandTotalGross: 18.5,
      Items: [
        {
          Id: 'line-1',
          ProductId: 'p-schnitzel',
          ProductName: 'Schnitzel',
          Quantity: 1,
          UnitPrice: 18.5,
          TotalPrice: 18.5,
        },
      ],
    });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.fetchTableCart(7, true);
    });

    const key = result.current.getCartForTable(7).idempotencyKey;
    expect(key?.trim().length).toBeGreaterThan(0);

    await waitFor(() => {
      expect(persistedCartKey(7)).toBe(key);
    });
  });

  it('gives the cleared cart a new idempotencyKey different from the previous one', async () => {
    mockPost.mockResolvedValueOnce(
      serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }])
    );
    mockPost.mockResolvedValueOnce({ success: true, message: 'cleared' });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    const previousKey = result.current.currentCart.idempotencyKey;
    expect(previousKey?.trim().length).toBeGreaterThan(0);

    await act(async () => {
      await result.current.clearCart(1);
    });

    expect(result.current.currentCart.items).toHaveLength(0);
    const nextKey = result.current.currentCart.idempotencyKey;
    expect(nextKey?.trim().length).toBeGreaterThan(0);
    expect(nextKey).not.toBe(previousKey);
  });
});
