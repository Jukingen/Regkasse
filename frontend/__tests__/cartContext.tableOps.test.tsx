import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, renderHook } from '@testing-library/react-native';
import React from 'react';

import { CartProvider, useCart } from '../contexts/CartContext';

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

function cartPayload(
  cartRowId: string,
  lines: { id: string; productId: string; name: string; qty: number; unit: number }[]
) {
  const total = lines.reduce((sum, line) => sum + line.qty * line.unit, 0);
  return {
    Id: cartRowId,
    CartId: cartRowId,
    GrandTotalGross: total,
    Items: lines.map((line) => ({
      Id: line.id,
      ProductId: line.productId,
      ProductName: line.name,
      Quantity: line.qty,
      UnitPrice: line.unit,
      TotalPrice: line.qty * line.unit,
    })),
  };
}

const wrapper = ({ children }: { children: React.ReactNode }) => <CartProvider>{children}</CartProvider>;

describe('CartContext table merge, move, and split', () => {
  beforeEach(() => {
    mockPost.mockReset();
    mockGet.mockReset();
  });

  it('merges two tables and combines items on the target cart', async () => {
    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=1')) {
        return cartPayload('cart-1', [
          { id: 'a', productId: 'p-a', name: 'Suppe', qty: 1, unit: 4 },
        ]);
      }
      if (url.includes('tableNumber=2')) {
        return cartPayload('cart-2', [
          { id: 'b', productId: 'p-b', name: 'Schnitzel', qty: 1, unit: 12 },
        ]);
      }
      return { Items: [] };
    });
    mockPost.mockResolvedValueOnce({ message: 'Tables merged successfully' });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.fetchTableCart(1, true);
      await result.current.fetchTableCart(2, true);
    });

    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=2')) {
        return cartPayload('cart-2', [
          { id: 'a', productId: 'p-a', name: 'Suppe', qty: 1, unit: 4 },
          { id: 'b', productId: 'p-b', name: 'Schnitzel', qty: 1, unit: 12 },
        ]);
      }
      return { Items: [] };
    });

    await act(async () => {
      await result.current.mergeTableCarts(1, 2);
    });

    expect(mockPost).toHaveBeenCalledWith('/pos/cart/merge-tables', {
      sourceTableNumber: 1,
      targetTableNumber: 2,
    });
    expect(result.current.getCartForTable(1).items).toHaveLength(0);
    expect(result.current.getCartForTable(2).items.map((item) => item.productName)).toEqual([
      'Suppe',
      'Schnitzel',
    ]);
  });

  it('moves a table order onto an empty target table', async () => {
    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=3')) {
        return cartPayload('cart-3', [
          { id: 'c', productId: 'p-c', name: 'Kaffee', qty: 2, unit: 3.5 },
        ]);
      }
      return { Items: [] };
    });
    mockPost.mockResolvedValueOnce({ message: 'Table moved successfully' });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.fetchTableCart(3, true);
    });

    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=4')) {
        return cartPayload('cart-4', [
          { id: 'c', productId: 'p-c', name: 'Kaffee', qty: 2, unit: 3.5 },
        ]);
      }
      return { Items: [] };
    });

    await act(async () => {
      await result.current.moveTableCart(3, 4);
    });

    expect(mockPost).toHaveBeenCalledWith('/pos/cart/move-table', {
      sourceTableNumber: 3,
      targetTableNumber: 4,
    });
    expect(result.current.getCartForTable(3).items).toHaveLength(0);
    expect(result.current.getCartForTable(4).items).toHaveLength(1);
    expect(result.current.getCartForTable(4).items[0]?.productName).toBe('Kaffee');
  });

  it('splits selected items onto a new table', async () => {
    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=5')) {
        return cartPayload('cart-5', [
          { id: 'keep', productId: 'p-keep', name: 'Salat', qty: 1, unit: 8 },
          { id: 'move', productId: 'p-move', name: 'Bier', qty: 1, unit: 4.5 },
        ]);
      }
      return { Items: [] };
    });
    mockPost.mockResolvedValueOnce({ message: 'Cart items split successfully' });

    const { result } = await renderHook(() => useCart(), { wrapper });

    await act(async () => {
      await result.current.fetchTableCart(5, true);
    });

    mockGet.mockImplementation(async (url: string) => {
      if (url.includes('tableNumber=5')) {
        return cartPayload('cart-5', [
          { id: 'keep', productId: 'p-keep', name: 'Salat', qty: 1, unit: 8 },
        ]);
      }
      if (url.includes('tableNumber=6')) {
        return cartPayload('cart-6', [
          { id: 'move', productId: 'p-move', name: 'Bier', qty: 1, unit: 4.5 },
        ]);
      }
      return { Items: [] };
    });

    await act(async () => {
      await result.current.splitCartItems(5, 6, ['move']);
    });

    expect(mockPost).toHaveBeenCalledWith('/pos/cart/split-items', {
      sourceTableNumber: 5,
      targetTableNumber: 6,
      itemIds: ['move'],
    });
    expect(result.current.getCartForTable(5).items.map((item) => item.productName)).toEqual(['Salat']);
    expect(result.current.getCartForTable(6).items.map((item) => item.productName)).toEqual(['Bier']);
  });
});
