/** Served table ticket handed from the kitchen display to the cash-register payment modal. */
export type PendingKitchenBill = {
  tableNumber: number;
};

let pending: PendingKitchenBill | null = null;

export function beginKitchenBill(tableNumber: number): void {
  if (!Number.isInteger(tableNumber) || tableNumber < 1) return;
  pending = { tableNumber };
}

export function consumeKitchenBill(): PendingKitchenBill | null {
  const value = pending;
  pending = null;
  return value;
}
