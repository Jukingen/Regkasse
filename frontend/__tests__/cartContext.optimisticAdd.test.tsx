import { afterEach, beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, renderHook } from '@testing-library/react-native';
import React from 'react';

import { CartProvider, useCart, type Cart } from '../contexts/CartContext';

// The real API client needs a base URL at import time and would hit the network.
const mockPost = jest.fn<(url: string, body?: unknown) => Promise<unknown>>();
const mockGet = jest.fn<(url: string) => Promise<unknown>>();

jest.mock('../services/api/config', () => ({
  apiClient: {
    post: (url: string, body?: unknown) => mockPost(url, body),
    get: (url: string) => mockGet(url),
  },
}));

jest.mock('../utils/storage', () => ({
  storage: {
    getJson: jest.fn(async () => null),
    setJson: jest.fn(async () => undefined),
    getItem: jest.fn(async () => null),
    setItem: jest.fn(async () => undefined),
    removeItem: jest.fn(async () => undefined),
  },
}));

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

const wrapper = ({ children }: { children: React.ReactNode }) => <CartProvider>{children}</CartProvider>;

describe('CartContext addItem: optimistic add with rollback', () => {
  let consoleError: ReturnType<typeof jest.spyOn>;

  beforeEach(() => {
    mockPost.mockReset();
    mockGet.mockReset();
    // The failure path logs on purpose; keep the test output readable.
    consoleError = jest.spyOn(console, 'error').mockImplementation(() => undefined);
  });

  afterEach(() => {
    consoleError.mockRestore();
  });

  it('shows the new line immediately, before the server has answered', async () => {
    let resolvePost: (value: unknown) => void = () => undefined;
    mockPost.mockReturnValueOnce(new Promise((resolve) => { resolvePost = resolve; }));

    const { result } = await renderHook(() => useCart(), { wrapper });

    let pending: Promise<void> = Promise.resolve();
    await act(async () => {
      pending = result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    expect(result.current.currentCart.items).toHaveLength(1);
    expect(result.current.currentCart.items[0]).toMatchObject({
      productId: 'p-kaffee',
      productName: 'Kaffee',
      qty: 1,
    });
    expect(result.current.currentCart.items[0].itemId).toBeUndefined();
    expect(result.current.currentCart.items[0].clientId).toEqual(expect.stringMatching(/^ci-/));

    await act(async () => {
      resolvePost(serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }]));
      await pending;
    });
  });

  it('replaces the optimistic line with the server cart on success', async () => {
    mockPost.mockResolvedValueOnce(
      serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }])
    );

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    expect(mockPost).toHaveBeenCalledWith('/pos/cart/add-item', {
      productId: 'p-kaffee',
      quantity: 1,
      tableNumber: 1,
    });
    expect(result.current.currentCart.items).toHaveLength(1);
    expect(result.current.currentCart.items[0].itemId).toBe('srv-1');
    expect(result.current.currentCart.grandTotalGross).toBe(3.5);
    expect(result.current.currentCart.cartRowId).toBe('cart-row-1');
    expect(result.current.error).toBeNull();
  });

  it('returns the loaded table cart from fetchTableCart instead of an empty placeholder', async () => {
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

    const box: { cart: Cart | null } = { cart: null };
    await act(async () => {
      box.cart = await result.current.fetchTableCart(7, true);
    });

    expect(box.cart?.items).toHaveLength(1);
    expect(box.cart?.items[0]?.productName).toBe('Schnitzel');
    expect(box.cart?.cartRowId).toBe('cart-row-7');
    expect(box.cart?.grandTotalGross).toBe(18.5);
  });

  it('rolls an add to an empty cart back when the request fails, sets the error and rethrows', async () => {
    mockPost.mockRejectedValueOnce(new Error('Kasse nicht erreichbar'));

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await expect(
        result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 })
      ).rejects.toThrow('Kasse nicht erreichbar');
    });

    expect(result.current.currentCart.items).toHaveLength(0);
    expect(result.current.error).toBe('Kasse nicht erreichbar');
  });

  it('restores the exact previous lines when a later add fails', async () => {
    mockPost.mockResolvedValueOnce(
      serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }])
    );
    mockPost.mockRejectedValueOnce(new Error('Server error'));

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });
    const before = result.current.currentCart;

    await act(async () => {
      await expect(
        result.current.addItem('p-kuchen', 1, { productName: 'Kuchen', unitPrice: 4.2 })
      ).rejects.toThrow('Server error');
    });

    expect(result.current.currentCart.items).toEqual(before.items);
    expect(result.current.currentCart.items.some((item) => item.productId === 'p-kuchen')).toBe(false);
    expect(result.current.currentCart.grandTotalGross).toBe(before.grandTotalGross);
  });

  it('prefers the server message over the generic error text', async () => {
    mockPost.mockRejectedValueOnce(
      Object.assign(new Error('Request failed with status 409'), {
        data: { message: 'Produkt nicht verfügbar' },
      })
    );

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await expect(result.current.addItem('p-kaffee', 1)).rejects.toThrow('Produkt nicht verfügbar');
    });

    expect(result.current.error).toBe('Produkt nicht verfügbar');
  });

  it('keeps the optimistic line and queues the add when the network is down', async () => {
    mockPost.mockRejectedValueOnce(
      Object.assign(new Error('Network Error'), { code: 'ERR_NETWORK' })
    );

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    expect(result.current.currentCart.items).toHaveLength(1);
    expect(result.current.currentCart.items[0]).toMatchObject({
      productId: 'p-kaffee',
      productName: 'Kaffee',
      qty: 1,
    });
    expect(result.current.error).toBeNull();
  });

  it('clears an earlier error when the next add starts', async () => {
    mockPost.mockRejectedValueOnce(new Error('Server error'));
    mockPost.mockResolvedValueOnce(
      serverCart([{ id: 'srv-1', productId: 'p-kaffee', name: 'Kaffee', qty: 1, unit: 3.5 }])
    );

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await expect(result.current.addItem('p-kaffee', 1)).rejects.toThrow('Server error');
    });
    expect(result.current.error).toBe('Server error');

    await act(async () => {
      await result.current.addItem('p-kaffee', 1, { productName: 'Kaffee', unitPrice: 3.5 });
    });

    expect(result.current.error).toBeNull();
    expect(result.current.currentCart.items).toHaveLength(1);
  });
});
