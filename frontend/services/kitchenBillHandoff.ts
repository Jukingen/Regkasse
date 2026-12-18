import type { Cart } from '../contexts/CartContext';

/** Served table ticket handed from the kitchen display to the cash-register payment modal. */
export type PendingKitchenBill = {
  tableNumber: number;
};

let pending: PendingKitchenBill | null = null;

export function beginKitchenBill(tableNumber: number): void {
  if (!Number.isInteger(tableNumber) || tableNumber < 1) return;
  pending = { tableNumber };
}

/** Read the pending bill without consuming it. The cash register consumes it after the cart load finishes. */
export function peekKitchenBill(): PendingKitchenBill | null {
  return pending;
}

export function consumeKitchenBill(): PendingKitchenBill | null {
  const value = pending;
  pending = null;
  return value;
}

export type KitchenBillOpenResult = 'opened' | 'empty' | 'failed';

/**
 * Load the table cart, then open payment only when the cart has lines.
 * The caller consumes the pending bill after this returns.
 */
export async function openKitchenBillPayment(options: {
  tableNumber: number;
  activeTableId: number;
  switchTable: (tableNumber: number) => Promise<void>;
  fetchTableCart: (tableNumber: number, forceRefresh?: boolean) => Promise<Cart | null>;
  openModal: () => void;
  onEmpty: () => void;
  onError: (error: unknown) => void;
}): Promise<KitchenBillOpenResult> {
  try {
    if (options.activeTableId !== options.tableNumber) {
      await options.switchTable(options.tableNumber);
    }
    const cart = await options.fetchTableCart(options.tableNumber, true);
    if (cart == null) {
      options.onError(new Error('Table cart load failed'));
      return 'failed';
    }
    if ((cart.items?.length ?? 0) === 0) {
      options.onEmpty();
      return 'empty';
    }
    options.openModal();
    return 'opened';
  } catch (error) {
    options.onError(error);
    return 'failed';
  }
}
