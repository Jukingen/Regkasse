import { describe, expect, it, jest } from '@jest/globals';

import type { Cart } from '../contexts/CartContext';
import {
  beginKitchenBill,
  consumeKitchenBill,
  openKitchenBillPayment,
  peekKitchenBill,
} from '../services/kitchenBillHandoff';

function cartWithTotal(total: number): Cart {
  return {
    items: [
      {
        productId: 'p1',
        productName: 'Schnitzel',
        price: total,
        qty: 1,
        unitPrice: total,
        totalPrice: total,
      },
    ],
    grandTotalGross: total,
  };
}

describe('kitchen bill payment handoff', () => {
  it('keeps the bill pending until the cart load finishes', async () => {
    beginKitchenBill(7);
    let release: ((cart: Cart) => void) | undefined;
    const fetchTableCart = jest.fn(
      () =>
        new Promise<Cart>((resolve) => {
          release = resolve;
        })
    );
    const openModal = jest.fn();

    const pending = openKitchenBillPayment({
      tableNumber: 7,
      activeTableId: 7,
      switchTable: async () => undefined,
      fetchTableCart,
      openModal,
      onEmpty: () => undefined,
      onError: () => undefined,
    });

    expect(peekKitchenBill()).toEqual({ tableNumber: 7 });
    expect(openModal).not.toHaveBeenCalled();

    release?.(cartWithTotal(18.5));
    await expect(pending).resolves.toBe('opened');
    expect(openModal).toHaveBeenCalledTimes(1);
    expect(consumeKitchenBill()).toEqual({ tableNumber: 7 });
  });

  it('does not open the modal when the cart has no items', async () => {
    const openModal = jest.fn();
    const onEmpty = jest.fn();

    await expect(
      openKitchenBillPayment({
        tableNumber: 4,
        activeTableId: 4,
        switchTable: async () => undefined,
        fetchTableCart: async () => ({ items: [], grandTotalGross: 0 }),
        openModal,
        onEmpty,
        onError: () => undefined,
      })
    ).resolves.toBe('empty');

    expect(openModal).not.toHaveBeenCalled();
    expect(onEmpty).toHaveBeenCalledTimes(1);
  });

  it('asks the cashier that the table has no open items when Rechnung finds an empty cart', async () => {
    const onEmpty = jest.fn();
    await openKitchenBillPayment({
      tableNumber: 1,
      activeTableId: 1,
      switchTable: async () => undefined,
      fetchTableCart: async () => ({ items: [], grandTotalGross: 0 }),
      openModal: () => undefined,
      onEmpty,
      onError: () => undefined,
    });
    expect(onEmpty).toHaveBeenCalledTimes(1);
  });

  it('opens the modal with the loaded cart total after another user created the items', async () => {
    const openModal = jest.fn();
    const loaded = cartWithTotal(24.9);

    await expect(
      openKitchenBillPayment({
        tableNumber: 9,
        activeTableId: 1,
        switchTable: async () => undefined,
        fetchTableCart: async () => loaded,
        openModal,
        onEmpty: () => undefined,
        onError: () => undefined,
      })
    ).resolves.toBe('opened');

    expect(openModal).toHaveBeenCalledTimes(1);
    expect(loaded.grandTotalGross).toBe(24.9);
  });

  it('does not open the modal when the cart load fails', async () => {
    const openModal = jest.fn();
    const onError = jest.fn();

    await expect(
      openKitchenBillPayment({
        tableNumber: 3,
        activeTableId: 3,
        switchTable: async () => undefined,
        fetchTableCart: async () => null,
        openModal,
        onEmpty: () => undefined,
        onError,
      })
    ).resolves.toBe('failed');

    expect(openModal).not.toHaveBeenCalled();
    expect(onError).toHaveBeenCalledTimes(1);
  });
});
