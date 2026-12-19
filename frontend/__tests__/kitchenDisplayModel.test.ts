import { describe, expect, it } from '@jest/globals';

import type { KitchenOrder } from '../services/api/kitchenOrderService';
import {
  applyKitchenOrderEvent,
  formatKitchenOrderAge,
  ordersInColumn,
  previousKitchenItemStatus,
  retainKitchenOrderForDisplay,
  shouldShowKitchenBill,
} from '../services/kitchenDisplayModel';

const createdAt = '2026-12-17T12:00:00.000Z';
const createdMs = Date.parse(createdAt);

function order(overrides: Partial<KitchenOrder> = {}): KitchenOrder {
  return {
    id: 'ord-1',
    tableNumber: '4',
    cashRegisterId: 'reg-1',
    status: 'InPreparation',
    priority: 0,
    createdAtUtc: createdAt,
    items: [
      { id: 'open-item', productName: 'Suppe', quantity: 1, status: 'Pending' },
      { id: 'prep-item', productName: 'Schnitzel', quantity: 2, status: 'Preparing' },
      { id: 'ready-item', productName: 'Salat', quantity: 1, status: 'Ready' },
    ],
    ...overrides,
  };
}

describe('formatKitchenOrderAge', () => {
  it('renders a clock that advances every second', () => {
    expect(formatKitchenOrderAge(createdAt, createdMs).text).toBe('00:00');
    expect(formatKitchenOrderAge(createdAt, createdMs + 1000).text).toBe('00:01');
    expect(formatKitchenOrderAge(createdAt, createdMs + 5000).text).toBe('00:05');
    expect(formatKitchenOrderAge(createdAt, createdMs + 65_000).text).toBe('01:05');
  });

  it('rolls minutes into hours and days into a readable age', () => {
    const elapsedMs = 60_761 * 60 * 1000 + 58 * 1000;
    expect(formatKitchenOrderAge(createdAt, createdMs + elapsedMs).text).toBe('42 Tage 4 Std.');
    expect(formatKitchenOrderAge(createdAt, createdMs + 3_605_000).text).toBe('1:00:05');
    expect(formatKitchenOrderAge(createdAt, createdMs + 23 * 3600_000 + 59_000).text).toBe('23:00:59');
    expect(formatKitchenOrderAge(createdAt, createdMs + 24 * 3600_000).text).toBe('1 Tage 0 Std.');
  });

  it('treats a timezone-less UTC timestamp as UTC', () => {
    expect(formatKitchenOrderAge('2026-12-17T12:00:00', createdMs + 5000).text).toBe('00:05');
  });

  it('marks an order overdue after 15 minutes', () => {
    expect(formatKitchenOrderAge(createdAt, createdMs + 14 * 60 * 1000).overdue).toBe(false);
    expect(formatKitchenOrderAge(createdAt, createdMs + 15 * 60 * 1000).overdue).toBe(true);
  });
});

describe('previousKitchenItemStatus', () => {
  it('steps back one status and stops at Offen', () => {
    expect(previousKitchenItemStatus('Ready')).toBe('Preparing');
    expect(previousKitchenItemStatus('Preparing')).toBe('Pending');
    expect(previousKitchenItemStatus('Served')).toBe('Ready');
    expect(previousKitchenItemStatus('Pending')).toBeNull();
  });
});

describe('shouldShowKitchenBill', () => {
  it('lets a cashier settle a served table and hides the action from kitchen staff', () => {
    const served = order({
      status: 'Served',
      items: [{ id: 'served-item', productName: 'Schnitzel', quantity: 1, status: 'Served' }],
    });
    expect(
      shouldShowKitchenBill(
        { role: 'Cashier', permissions: ['payment.take'] },
        served
      )
    ).toBe(true);
    expect(
      shouldShowKitchenBill(
        { role: 'Kitchen', permissions: ['kitchen.view', 'kitchen.update'] },
        served
      )
    ).toBe(false);
    expect(
      shouldShowKitchenBill(
        { role: 'Cashier', permissions: ['payment.take'] },
        order({ status: 'Ready' })
      )
    ).toBe(false);
  });
});

describe('kitchen display visibility', () => {
  const served = order({
    status: 'Served',
    items: [{ id: 'served-item', productName: 'Schnitzel', quantity: 1, status: 'Served' }],
  });
  const cashier = { role: 'Cashier', permissions: ['payment.take'] };

  it('keeps an unpaid Served order in the Serviert column', () => {
    expect(retainKitchenOrderForDisplay(served, true)).toBe(true);
    expect(ordersInColumn([served], 'Served').map((row) => row.id)).toEqual(['ord-1']);
  });

  it('hides Completed and Cancelled orders', () => {
    expect(retainKitchenOrderForDisplay({ ...served, status: 'Completed' }, true)).toBe(false);
    expect(retainKitchenOrderForDisplay({ ...served, status: 'Cancelled' }, true)).toBe(false);
    expect(ordersInColumn([{ ...served, status: 'Completed' }], 'Served')).toEqual([]);
    expect(
      applyKitchenOrderEvent([served], { ...served, status: 'Completed' }, true)
    ).toEqual([]);
  });

  it('hides Served from a session that cannot take payment', () => {
    expect(retainKitchenOrderForDisplay(served, false)).toBe(false);
    expect(shouldShowKitchenBill(cashier, { ...served, status: 'Completed' })).toBe(false);
  });
});

describe('ordersInColumn', () => {
  it('places each item in the column that matches its own status', () => {
    const rows = [order()];

    const pending = ordersInColumn(rows, 'Pending');
    const preparing = ordersInColumn(rows, 'InPreparation');
    const ready = ordersInColumn(rows, 'Ready');

    expect(pending.map((row) => row.items.map((item) => item.status))).toEqual([['Pending']]);
    expect(preparing.map((row) => row.items.map((item) => item.productName))).toEqual([['Schnitzel']]);
    expect(ready.map((row) => row.items.map((item) => item.status))).toEqual([['Ready']]);
    expect(preparing[0]?.items.some((item) => item.status === 'Pending')).toBe(false);
  });

  it('omits a column when the order has no item in that status', () => {
    const rows = [
      order({
        status: 'Pending',
        items: [{ id: 'open-item', productName: 'Suppe', quantity: 1, status: 'Pending' }],
      }),
    ];

    expect(ordersInColumn(rows, 'InPreparation')).toEqual([]);
    expect(ordersInColumn(rows, 'Pending')).toHaveLength(1);
  });
});
