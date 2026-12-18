import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react-native';
import React from 'react';

import KitchenDisplayScreen from '../app/(screens)/kitchen-display';
import { consumeKitchenBill } from '../services/kitchenBillHandoff';
import { changeLanguage, i18nReady } from '../i18n';
import type { KitchenOrder } from '../services/api/kitchenOrderService';

const mockPush = jest.fn();

jest.mock('expo-router', () => ({
  useRouter: () => ({ push: mockPush }),
}));

const mockList = jest.fn<(...args: unknown[]) => Promise<KitchenOrder[]>>();
const mockUpdateOrder = jest.fn<(...args: unknown[]) => Promise<KitchenOrder>>();
const mockUpdateItem = jest.fn<(...args: unknown[]) => Promise<KitchenOrder>>();
const mockCancel = jest.fn<(...args: unknown[]) => Promise<KitchenOrder>>();
const mockClearCart = jest.fn<(tableNumber?: number) => Promise<void>>();

let hubOnCreated: ((order: KitchenOrder) => void) | undefined;

const verticalProfile = {
  current: {
    posFeatures: { kitchenDisplay: true } as Record<string, boolean>,
  },
};

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalFeatures: () => verticalProfile.current,
}));

const mockAuthUser = {
  current: {
    id: 'user-1',
    role: 'Kitchen',
    permissions: ['kitchen.view', 'kitchen.update'] as string[],
  },
};

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({ user: mockAuthUser.current }),
}));

jest.mock('../hooks/useKitchenHub', () => ({
  useKitchenHub: (options: { onCreated?: (order: KitchenOrder) => void }) => {
    hubOnCreated = options.onCreated;
    return 'connected';
  },
  KitchenHubBridge: () => null,
}));

jest.mock('../services/api/kitchenOrderService', () => ({
  listKitchenOrders: (...args: unknown[]) => mockList(...args),
  updateKitchenOrderStatus: (...args: unknown[]) => mockUpdateOrder(...args),
  updateKitchenOrderItemStatus: (...args: unknown[]) => mockUpdateItem(...args),
  cancelKitchenOrder: (...args: unknown[]) => mockCancel(...args),
}));

jest.mock('../contexts/CartContext', () => ({
  useCart: () => ({ clearCart: mockClearCart }),
}));

jest.mock('../utils/alert', () => ({
  showAlert: jest.fn(),
  showConfirm: (
    _title: string,
    _message: string | undefined,
    buttons: Array<{ style?: string; onPress?: () => void }>
  ) => {
    const confirm = [...buttons].reverse().find((button) => button.style !== 'cancel');
    confirm?.onPress?.();
  },
}));

function pendingOrder(overrides: Partial<KitchenOrder> = {}): KitchenOrder {
  return {
    id: 'ord-1',
    tableNumber: '12',
    cashRegisterId: 'reg-1',
    status: 'Pending',
    priority: 0,
    notes: 'Ohne Zwiebel',
    createdAtUtc: new Date().toISOString(),
    items: [
      {
        id: 'item-1',
        productName: 'Schnitzel',
        quantity: 1,
        status: 'Pending',
        notes: 'Paniert',
      },
    ],
    ...overrides,
  };
}

describe('kitchen display screen', () => {
  beforeEach(async () => {
    cleanup();
    jest.spyOn(global, 'setInterval').mockReturnValue(0 as unknown as ReturnType<typeof setInterval>);
    jest.spyOn(global, 'clearInterval').mockImplementation(() => undefined);
    await i18nReady;
    await changeLanguage('de');
    mockPush.mockReset();
    mockList.mockReset();
    mockUpdateOrder.mockReset();
    mockUpdateItem.mockReset();
    mockCancel.mockReset();
    mockClearCart.mockReset();
    mockClearCart.mockResolvedValue(undefined);
    hubOnCreated = undefined;
    mockAuthUser.current = {
      id: 'user-1',
      role: 'Kitchen',
      permissions: ['kitchen.view', 'kitchen.update'],
    };
    verticalProfile.current.posFeatures = { kitchenDisplay: true };
    mockList.mockResolvedValue([pendingOrder()]);
    mockUpdateItem.mockImplementation(async (_id, _itemId, status) =>
      pendingOrder({
        items: [
          {
            id: 'item-1',
            productName: 'Schnitzel',
            quantity: 1,
            status: status as 'Preparing',
          },
        ],
      })
    );
  });

  it('renders three columns', async () => {
    await render(<KitchenDisplayScreen />);

    expect(await screen.findByTestId('kds-column-Pending')).toBeTruthy();
    expect(screen.getByTestId('kds-column-InPreparation')).toBeTruthy();
    expect(screen.getByTestId('kds-column-Ready')).toBeTruthy();
    expect(screen.getByLabelText('Offen')).toBeTruthy();
    expect(screen.getByLabelText('In Zubereitung')).toBeTruthy();
    expect(screen.getByLabelText('Fertig')).toBeTruthy();
  });

  it('shows table number and order age on the card', async () => {
    await render(<KitchenDisplayScreen />);

    expect(await screen.findByLabelText('Tisch 12')).toBeTruthy();
    expect(screen.getByTestId('kds-age-Pending-ord-1')).toBeTruthy();
    expect(screen.getByText('00:00')).toBeTruthy();
    expect(screen.getByText('Ohne Zwiebel')).toBeTruthy();
  });

  it('toggles item status through the kitchen API', async () => {
    await render(<KitchenDisplayScreen />);
    await screen.findByLabelText('Tisch 12');

    await fireEvent.press(screen.getByLabelText('1 × Schnitzel'));

    await waitFor(() => {
      expect(mockUpdateItem).toHaveBeenCalledWith('ord-1', 'item-1', 'Preparing');
    });
  });

  it('inserts a new card from a SignalR created event without a full refresh', async () => {
    mockList.mockResolvedValue([]);
    await render(<KitchenDisplayScreen />);
    await screen.findByTestId('kds-columns');
    expect(screen.queryByLabelText('Tisch 7')).toBeNull();

    const listed = mockList.mock.calls.length;

    await act(async () => {
      hubOnCreated?.(
        pendingOrder({
          id: 'ord-live',
          tableNumber: '7',
          createdAtUtc: new Date().toISOString(),
        })
      );
    });

    expect(await screen.findByLabelText('Tisch 7')).toBeTruthy();
    expect(mockList.mock.calls.length).toBe(listed);
  });

  it('keeps an Offen item out of In Zubereitung when the order status differs', async () => {
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-mix',
        status: 'InPreparation',
        tableNumber: '4',
        items: [
          { id: 'open-item', productName: 'Suppe', quantity: 1, status: 'Pending' },
          { id: 'prep-item', productName: 'Schnitzel', quantity: 2, status: 'Preparing' },
          { id: 'ready-item', productName: 'Salat', quantity: 1, status: 'Ready' },
        ],
      }),
    ]);

    await render(<KitchenDisplayScreen />);
    await screen.findByTestId('kds-columns');

    const pending = within(screen.getByTestId('kds-column-Pending'));
    const preparing = within(screen.getByTestId('kds-column-InPreparation'));
    const ready = within(screen.getByTestId('kds-column-Ready'));
    const pendingCard = within(pending.getByTestId('kds-card-Pending-ord-mix'));
    const preparingCard = within(preparing.getByTestId('kds-card-InPreparation-ord-mix'));
    const readyCard = within(ready.getByTestId('kds-card-Ready-ord-mix'));

    expect(pendingCard.getByText('1 × Suppe')).toBeTruthy();
    expect(pendingCard.getByText('Offen')).toBeTruthy();
    expect(pending.queryByText(/Schnitzel/)).toBeNull();
    expect(pending.queryByText(/Salat/)).toBeNull();

    expect(preparingCard.getByText('2 × Schnitzel')).toBeTruthy();
    expect(preparingCard.getByText('In Zubereitung')).toBeTruthy();
    expect(preparing.queryByText(/Suppe/)).toBeNull();
    expect(preparing.queryByText(/Salat/)).toBeNull();

    expect(readyCard.getByText('1 × Salat')).toBeTruthy();
    expect(readyCard.getByText('Fertig')).toBeTruthy();
    expect(ready.queryByText(/Suppe/)).toBeNull();
  });

  function readySplitOrder(): KitchenOrder {
    return pendingOrder({
      id: 'ord-ready',
      status: 'InPreparation',
      items: [
        { id: 'ready-item', productName: 'Salat', quantity: 1, status: 'Ready' },
        { id: 'prep-item', productName: 'Suppe', quantity: 1, status: 'Preparing' },
      ],
    });
  }

  it('shows Serviert to a waiter and hides recall', async () => {
    mockAuthUser.current = {
      id: 'waiter-1',
      role: 'Waiter',
      permissions: ['kitchen.view', 'kitchen.serve'],
    };
    mockList.mockResolvedValue([readySplitOrder()]);
    await render(<KitchenDisplayScreen />);

    const ready = within(await screen.findByTestId('kds-card-Ready-ord-ready'));
    expect(ready.getByTestId('kds-serve-ready-item')).toBeTruthy();
    expect(ready.queryByTestId('kds-recall-ready-item')).toBeNull();
    const preparing = within(screen.getByTestId('kds-card-InPreparation-ord-ready'));
    expect(preparing.queryByTestId('kds-serve-prep-item')).toBeNull();
    expect(preparing.queryByTestId('kds-recall-prep-item')).toBeNull();
  });

  it('shows Zurück to the kitchen and recalls one step', async () => {
    mockAuthUser.current = {
      id: 'chef-1',
      role: 'Kitchen',
      permissions: ['kitchen.view', 'kitchen.update'],
    };
    mockList.mockResolvedValue([readySplitOrder()]);
    await render(<KitchenDisplayScreen />);

    const ready = within(await screen.findByTestId('kds-card-Ready-ord-ready'));
    expect(ready.getByTestId('kds-recall-ready-item')).toBeTruthy();
    expect(ready.queryByTestId('kds-serve-ready-item')).toBeNull();
    expect(screen.getByTestId('kds-recall-prep-item')).toBeTruthy();

    await fireEvent.press(ready.getByTestId('kds-recall-ready-item'));
    await waitFor(() => {
      expect(mockUpdateItem).toHaveBeenCalledWith('ord-ready', 'ready-item', 'Preparing');
    });
  });

  it('hides Serviert and Zurück from a cashier', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view'],
    };
    mockList.mockResolvedValue([readySplitOrder()]);
    await render(<KitchenDisplayScreen />);

    await screen.findByTestId('kds-card-Ready-ord-ready');
    expect(screen.queryByTestId('kds-serve-ready-item')).toBeNull();
    expect(screen.queryByTestId('kds-recall-ready-item')).toBeNull();
    expect(screen.queryByTestId('kds-recall-prep-item')).toBeNull();
  });

  it('offers Rechnung for a served table and opens payment for the cashier', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'payment.take'],
    };
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-served',
        tableNumber: '7',
        status: 'Served',
        items: [
          {
            id: 'item-served',
            productName: 'Schnitzel',
            quantity: 1,
            status: 'Served',
          },
        ],
      }),
    ]);

    await render(<KitchenDisplayScreen />);

    expect(await screen.findByTestId('kds-column-Served')).toBeTruthy();
    fireEvent.press(await screen.findByTestId('kds-bill-ord-served'));

    expect(consumeKitchenBill()).toEqual({ tableNumber: 7 });
    expect(mockPush).toHaveBeenCalledWith('/(tabs)/cash-register');
    expect(mockUpdateOrder).not.toHaveBeenCalled();
    expect(
      within(screen.getByTestId('kds-column-Served')).getByTestId('kds-card-Served-ord-served')
    ).toBeTruthy();
  });

  it('hides a Completed order from the kitchen display', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'payment.take'],
    };
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-paid',
        tableNumber: '7',
        status: 'Completed',
        items: [
          {
            id: 'item-paid',
            productName: 'Schnitzel',
            quantity: 1,
            status: 'Served',
          },
        ],
      }),
      pendingOrder({
        id: 'ord-served',
        tableNumber: '8',
        status: 'Served',
        items: [
          {
            id: 'item-served',
            productName: 'Salat',
            quantity: 1,
            status: 'Served',
          },
        ],
      }),
    ]);

    await render(<KitchenDisplayScreen />);

    expect(await screen.findByTestId('kds-card-Served-ord-served')).toBeTruthy();
    expect(screen.queryByTestId('kds-card-Served-ord-paid')).toBeNull();
    expect(screen.queryByText('Schnitzel')).toBeNull();
  });

  it('shows elapsed time from the order timestamp', async () => {
    const now = Date.parse('2026-12-17T12:00:05.000Z');
    const nowSpy = jest.spyOn(Date, 'now').mockReturnValue(now);
    mockList.mockResolvedValue([
      pendingOrder({ createdAtUtc: '2026-12-17T12:00:00.000Z' }),
    ]);

    try {
      await render(<KitchenDisplayScreen />);
      expect(await screen.findByText('00:05')).toBeTruthy();
    } finally {
      nowSpy.mockRestore();
    }
  });

  it('shows Stornieren for a cashier and removes the cancelled order', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'payment.cancel'],
    };
    mockCancel.mockResolvedValue(pendingOrder({ status: 'Cancelled' }));

    await render(<KitchenDisplayScreen />);

    await fireEvent.press(await screen.findByTestId('kds-cancel-ord-1'));
    await waitFor(() => {
      expect(mockCancel).toHaveBeenCalledWith('ord-1');
      expect(mockClearCart).toHaveBeenCalledWith(12);
      expect(screen.queryByTestId('kds-card-Pending-ord-1')).toBeNull();
    });
  });

  it('hides Stornieren from kitchen staff', async () => {
    await render(<KitchenDisplayScreen />);
    expect(await screen.findByTestId('kds-card-Pending-ord-1')).toBeTruthy();
    expect(screen.queryByTestId('kds-cancel-ord-1')).toBeNull();
  });

  it('hides Stornieren on a served order', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'payment.take', 'payment.cancel'],
    };
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-served',
        tableNumber: '7',
        status: 'Served',
        items: [
          {
            id: 'item-served',
            productName: 'Schnitzel',
            quantity: 1,
            status: 'Served',
          },
        ],
      }),
    ]);
    await render(<KitchenDisplayScreen />);
    expect(await screen.findByTestId('kds-card-Served-ord-served')).toBeTruthy();
    expect(screen.queryByTestId('kds-cancel-ord-served')).toBeNull();
  });
});
