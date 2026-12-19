import type { KitchenOrder, KitchenOrderItemStatus, KitchenOrderStatus } from './api/kitchenOrderService';
import { resolvePosPermissions, type PosPermissionUser } from '../utils/posPermissions';

export const KDS_ACTIVE_STATUSES: KitchenOrderStatus[] = ['Pending', 'InPreparation', 'Ready'];
export const KDS_OVERDUE_MS = 15 * 60 * 1000;

export function isKdsActiveStatus(status: KitchenOrderStatus): boolean {
  return KDS_ACTIVE_STATUSES.includes(status);
}

function parseUtcMs(value: string): number {
  const trimmed = value.trim();
  if (!trimmed) return Number.NaN;
  if (/^-?\d+(\.\d+)?$/.test(trimmed)) {
    const numeric = Number(trimmed);
    if (!Number.isFinite(numeric)) return Number.NaN;
    return Math.abs(numeric) < 1e12 ? numeric * 1000 : numeric;
  }
  const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(trimmed);
  return Date.parse(hasZone ? trimmed : `${trimmed}Z`);
}

function pad2(value: number): string {
  return String(value).padStart(2, '0');
}

export function formatKitchenOrderAge(
  createdAtUtc: string,
  nowMs = Date.now()
): { text: string; overdue: boolean; totalSeconds: number } {
  const created = parseUtcMs(createdAtUtc);
  const elapsed = Number.isFinite(created) ? Math.max(0, nowMs - created) : 0;
  const totalSeconds = Math.floor(elapsed / 1000);
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;
  let text: string;
  if (hours >= 24) {
    const days = Math.floor(hours / 24);
    const remainHours = hours % 24;
    text = `${days} Tage ${remainHours} Std.`;
  } else if (hours > 0) {
    text = `${hours}:${pad2(minutes)}:${pad2(seconds)}`;
  } else {
    text = `${pad2(minutes)}:${pad2(seconds)}`;
  }
  return {
    text,
    overdue: elapsed >= KDS_OVERDUE_MS,
    totalSeconds,
  };
}

export function nextKitchenItemStatus(
  status: KitchenOrderItemStatus
): KitchenOrderItemStatus | null {
  if (status === 'Pending') return 'Preparing';
  if (status === 'Preparing') return 'Ready';
  return null;
}

export function previousKitchenItemStatus(
  status: KitchenOrderItemStatus
): KitchenOrderItemStatus | null {
  if (status === 'Preparing') return 'Pending';
  if (status === 'Ready') return 'Preparing';
  if (status === 'Served') return 'Ready';
  return null;
}

export function kitchenTableNumber(order: KitchenOrder): number | null {
  const table = Number(order.tableNumber?.trim());
  if (!Number.isInteger(table) || table < 1) return null;
  return table;
}

/** Served table tickets can be settled. Take-away tickets have no table cart to pay. */
export function isKitchenOrderReadyToBill(order: KitchenOrder): boolean {
  if (order.status === 'Cancelled' || order.status === 'Completed') return false;
  if (kitchenTableNumber(order) == null) return false;
  if (order.status === 'Served') return order.items.length > 0;
  return order.items.length > 0 && order.items.every((item) => item.status === 'Served');
}

export function shouldShowKitchenBill(
  user: PosPermissionUser | null | undefined,
  order: KitchenOrder
): boolean {
  return resolvePosPermissions(user).canMakePayment && isKitchenOrderReadyToBill(order);
}

const KDS_VISIBLE_STATUSES: KitchenOrderStatus[] = ['Pending', 'InPreparation', 'Ready', 'Served'];

/** Offen, in preparation, ready, and unpaid served tickets. Paid and cancelled tickets stay off the board. */
export function isKitchenDisplayStatus(status: KitchenOrderStatus): boolean {
  return KDS_VISIBLE_STATUSES.includes(status);
}

export function retainKitchenOrderForDisplay(order: KitchenOrder, canBill: boolean): boolean {
  if (order.status === 'Completed' || order.status === 'Cancelled') return false;
  if (!isKitchenDisplayStatus(order.status)) return false;
  if (order.status === 'Served') {
    return canBill && isKitchenOrderReadyToBill(order);
  }
  return true;
}

export function applyKitchenOrderEvent(
  orders: KitchenOrder[],
  order: KitchenOrder,
  keepServed = false
): KitchenOrder[] {
  const without = orders.filter((row) => row.id !== order.id);
  if (!retainKitchenOrderForDisplay(order, keepServed)) {
    return without;
  }
  return [...without, order].sort((a, b) => a.createdAtUtc.localeCompare(b.createdAtUtc));
}

export function countPendingKitchenOrders(orders: Array<{ status: KitchenOrderStatus }>): number {
  return orders.filter((row) => row.status === 'Pending').length;
}

export function itemStatusForColumn(column: KitchenOrderStatus): KitchenOrderItemStatus | null {
  if (column === 'Pending') return 'Pending';
  if (column === 'InPreparation') return 'Preparing';
  if (column === 'Ready') return 'Ready';
  return null;
}

export function ordersInColumn(
  orders: KitchenOrder[],
  status: KitchenOrderStatus
): KitchenOrder[] {
  const itemStatus = itemStatusForColumn(status);
  if (!itemStatus) {
    return orders.filter((row) => row.status === status);
  }

  const placed: KitchenOrder[] = [];
  for (const order of orders) {
    const items = order.items.filter((item) => item.status === itemStatus);
    if (items.length === 0) continue;
    placed.push({ ...order, items });
  }
  return placed;
}
