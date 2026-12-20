export type PosTableVisualStatus = 'empty' | 'occupied' | 'reserved' | 'cleaning';

export const POS_TABLE_STATUS_COLORS: Record<PosTableVisualStatus, string> = {
  empty: '#16a34a',
  occupied: '#dc2626',
  reserved: '#eab308',
  cleaning: '#6b7280',
};

export const POS_TABLE_STATUS_BACKGROUNDS: Record<PosTableVisualStatus, string> = {
  empty: '#dcfce7',
  occupied: '#fee2e2',
  reserved: '#fef9c3',
  cleaning: '#e5e7eb',
};

export const POS_TABLE_STATUS_ICONS: Record<
  PosTableVisualStatus,
  'checkmark-circle' | 'people' | 'calendar' | 'brush'
> = {
  empty: 'checkmark-circle',
  occupied: 'people',
  reserved: 'calendar',
  cleaning: 'brush',
};

export type ResolvePosTableStatusInput = {
  itemCount: number;
  customerName?: string | null;
  orderStatus?: string | null;
};

function normalizeStatus(value: string | null | undefined): string {
  return (value ?? '').trim().toLowerCase();
}

/** Cart recovery used to copy the waiter fallback into customerName. */
function isReservationCustomerName(customer: string): boolean {
  if (customer.length === 0) return false;
  const normalized = customer.toLowerCase();
  return normalized !== 'kasiyer' && normalized !== 'cashier';
}

/**
 * Derive the cashier-facing table status from cart / recovery order state.
 * Items win (occupied). Empty carts keep reservation or cleaning markers.
 */
export function resolvePosTableStatus(input: ResolvePosTableStatusInput): PosTableVisualStatus {
  const itemCount = Math.max(0, input.itemCount);
  const status = normalizeStatus(input.orderStatus);
  const customer = (input.customerName ?? '').trim();

  if (status === 'cleaning' || status === 'served' || status === 'completed') {
    return itemCount > 0 ? 'occupied' : 'cleaning';
  }
  if (itemCount > 0) {
    return 'occupied';
  }
  if (
    status === 'reserved' ||
    status === 'onhold' ||
    status === 'on_hold' ||
    isReservationCustomerName(customer)
  ) {
    return 'reserved';
  }
  return 'empty';
}
