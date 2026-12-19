import type { KitchenOrder, KitchenOrderItemStatus, KitchenOrderStatus } from './api/kitchenOrderService';
import { resolvePosPermissions, type PosPermissionUser } from '../utils/posPermissions';

export const KDS_ACTIVE_STATUSES: KitchenOrderStatus[] = ['Pending', 'InPreparation', 'Ready'];
export const KDS_OVERDUE_MS = 15 * 60 * 1000;
export const KDS_AUTO_CLEAR_MINUTES = 30;
export const KDS_AUTO_CLEAR_MINUTES_MIN = 1;
export const KDS_AUTO_CLEAR_MINUTES_MAX = 240;

export function resolveKitchenAutoClearMinutes(value: unknown): number {
  const minutes = typeof value === 'number' ? value : Number(value);
  if (!Number.isFinite(minutes) || minutes <= 0) return KDS_AUTO_CLEAR_MINUTES;
  return Math.min(
    KDS_AUTO_CLEAR_MINUTES_MAX,
    Math.max(KDS_AUTO_CLEAR_MINUTES_MIN, Math.trunc(minutes))
  );
}

export function isKitchenOrderWithinAutoClear(
  createdAtUtc: string,
  nowMs: number,
  autoClearMinutes = KDS_AUTO_CLEAR_MINUTES
): boolean {
  const created = parseUtcMs(createdAtUtc);
  if (!Number.isFinite(created)) return false;
  return nowMs - created < resolveKitchenAutoClearMinutes(autoClearMinutes) * 60 * 1000;
}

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

export function retainKitchenOrderForDisplay(
  order: KitchenOrder,
  canBill: boolean,
  nowMs = Date.now(),
  autoClearMinutes = KDS_AUTO_CLEAR_MINUTES
): boolean {
  if (order.status === 'Completed' || order.status === 'Cancelled') return false;
  if (!isKitchenDisplayStatus(order.status)) return false;
  if (!isKitchenOrderWithinAutoClear(order.createdAtUtc, nowMs, autoClearMinutes)) return false;
  if (order.status === 'Served') {
    return canBill && isKitchenOrderReadyToBill(order);
  }
  return true;
}

export function applyKitchenOrderEvent(
  orders: KitchenOrder[],
  order: KitchenOrder,
  keepServed = false,
  nowMs = Date.now(),
  autoClearMinutes = KDS_AUTO_CLEAR_MINUTES
): KitchenOrder[] {
  const without = orders.filter((row) => row.id !== order.id);
  if (!retainKitchenOrderForDisplay(order, keepServed, nowMs, autoClearMinutes)) {
    return without;
  }
  return [...without, order].sort((a, b) => a.createdAtUtc.localeCompare(b.createdAtUtc));
}

export function countPendingKitchenOrders(orders: Array<{ status: KitchenOrderStatus }>): number {
  return orders.filter((row) => row.status === 'Pending').length;
}

/**
 * One board column per order, from the aggregate item status:
 * all Pending → Offen; any Preparing, or mixed unfinished items → In Zubereitung;
 * all Ready (Served items ignored) → Fertig; all Served → Serviert.
 */
export function kitchenOrderColumn(order: KitchenOrder): KitchenOrderStatus | null {
  if (order.status === 'Cancelled' || order.status === 'Completed') return null;
  if (order.status === 'Served') return 'Served';
  if (order.items.length === 0) {
    return isKitchenDisplayStatus(order.status) ? order.status : null;
  }
  if (order.items.every((item) => item.status === 'Served')) return 'Served';
  if (order.items.every((item) => item.status === 'Pending')) return 'Pending';
  if (order.items.some((item) => item.status === 'Preparing')) return 'InPreparation';
  if (order.items.every((item) => item.status === 'Ready' || item.status === 'Served')) {
    return 'Ready';
  }
  return 'InPreparation';
}

export function ordersInColumn(
  orders: KitchenOrder[],
  status: KitchenOrderStatus
): KitchenOrder[] {
  return orders.filter((row) => kitchenOrderColumn(row) === status);
}
