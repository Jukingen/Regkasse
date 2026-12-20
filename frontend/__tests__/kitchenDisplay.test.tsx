import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react-native';
import React from 'react';

import KitchenDisplayScreen from '../app/(screens)/kitchen-display';
import { consumeKitchenBill } from '../services/kitchenBillHandoff';
import { changeLanguage, i18nReady } from '../i18n';
import type { KitchenOrder } from '../services/api/kitchenOrderService';
import { showAlert } from '../utils/alert';

jest.mock('../hooks/useSoftTheme', () => ({
  useSoftTheme: () => require('../constants/SoftTheme').SoftColorsLight,
}));

const mockPush = jest.fn();

jest.mock('expo-router', () => ({
  useRouter: () => ({ push: mockPush }),
}));

const mockList = jest.fn<(...args: unknown[]) => Promise<KitchenOrder[]>>();
const mockSettings = jest.fn<() => Promise<{ autoClearMinutes: number; soundEnabled: boolean }>>();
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
  getKitchenDisplaySettings: () => mockSettings(),
  updateKitchenOrderStatus: (...args: unknown[]) => mockUpdateOrder(...args),
  updateKitchenOrderItemStatus: (...args: unknown[]) => mockUpdateItem(...args),
  cancelKitchenOrder: (...args: unknown[]) => mockCancel(...args),
}));

jest.mock('../contexts/CartContext', () => ({
  useCart: () => ({ clearCart: mockClearCart }),
}));

jest.mock('../utils/alert', () => ({
  showAlert: jest.fn(),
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
    mockSettings.mockReset();
    mockSettings.mockResolvedValue({ autoClearMinutes: 30, soundEnabled: true });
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
    expect(screen.getByText('Offen (1)')).toBeTruthy();
    expect(screen.getByText('In Zubereitung (0)')).toBeTruthy();
    expect(screen.getByText('Fertig (0)')).toBeTruthy();
    expect(screen.getByTestId('kds-scroll-prev')).toBeTruthy();
    expect(screen.getByTestId('kds-scroll-next')).toBeTruthy();
    expect(screen.getByLabelText('Vorherige Spalte')).toBeTruthy();
    expect(screen.getByLabelText('Nächste Spalte')).toBeTruthy();
    expect(screen.getByText('← Spalten scrollen →')).toBeTruthy();
    expect(screen.getByText('Bestellungen älter als 30 Minuten werden ausgeblendet.')).toBeTruthy();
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

  it('keeps a mixed order on one In Zubereitung card with one Stornieren', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'kitchen.update', 'payment.cancel'],
    };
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

    expect(screen.queryByTestId('kds-card-Pending-ord-mix')).toBeNull();
    expect(screen.queryByTestId('kds-card-Ready-ord-mix')).toBeNull();
    const preparing = within(screen.getByTestId('kds-column-InPreparation'));
    const card = within(preparing.getByTestId('kds-card-InPreparation-ord-mix'));

    expect(card.getByText('1 × Suppe')).toBeTruthy();
    expect(card.getByText('2 × Schnitzel')).toBeTruthy();
    expect(card.getByText('1 × Salat')).toBeTruthy();
    expect(card.getByText('Offen')).toBeTruthy();
    expect(card.getByText('In Zubereitung')).toBeTruthy();
    expect(card.getByText('Fertig')).toBeTruthy();
    expect(screen.getAllByTestId('kds-cancel-ord-mix')).toHaveLength(1);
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

    const card = within(await screen.findByTestId('kds-card-InPreparation-ord-ready'));
    expect(screen.queryByTestId('kds-card-Ready-ord-ready')).toBeNull();
    expect(card.getByTestId('kds-serve-ready-item')).toBeTruthy();
    expect(card.queryByTestId('kds-recall-ready-item')).toBeNull();
    expect(card.queryByTestId('kds-serve-prep-item')).toBeNull();
    expect(card.queryByTestId('kds-recall-prep-item')).toBeNull();
  });

  it('shows Zurück to the kitchen and recalls one step', async () => {
    mockAuthUser.current = {
      id: 'chef-1',
      role: 'Kitchen',
      permissions: ['kitchen.view', 'kitchen.update', 'kitchen.serve'],
    };
    mockList.mockResolvedValue([readySplitOrder()]);
    await render(<KitchenDisplayScreen />);

    const card = within(await screen.findByTestId('kds-card-InPreparation-ord-ready'));
    expect(screen.queryByTestId('kds-card-Ready-ord-ready')).toBeNull();
    expect(card.getByTestId('kds-recall-ready-item')).toBeTruthy();
    expect(card.getByTestId('kds-serve-ready-item')).toBeTruthy();
    expect(card.getByTestId('kds-recall-prep-item')).toBeTruthy();

    await fireEvent.press(card.getByTestId('kds-recall-ready-item'));
    await waitFor(() => {
      expect(mockUpdateItem).toHaveBeenCalledWith('ord-ready', 'ready-item', 'Preparing');
    });
  });

  it('lets chef1 mark Ready items as Serviert', async () => {
    mockAuthUser.current = {
      id: 'chef1',
      role: 'Kitchen',
      permissions: ['kitchen.view', 'kitchen.update', 'kitchen.serve'],
    };
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-ready-only',
        status: 'Ready',
        items: [{ id: 'ready-only-item', productName: 'Salat', quantity: 1, status: 'Ready' }],
      }),
    ]);
    mockUpdateItem.mockImplementation(async () =>
      pendingOrder({
        id: 'ord-ready-only',
        status: 'Served',
        items: [{ id: 'ready-only-item', productName: 'Salat', quantity: 1, status: 'Served' }],
      })
    );

    await render(<KitchenDisplayScreen />);
    const card = within(await screen.findByTestId('kds-card-Ready-ord-ready-only'));
    expect(card.getByTestId('kds-serve-ready-only-item')).toBeTruthy();
    expect(card.getByText('Serviert')).toBeTruthy();

    await fireEvent.press(card.getByTestId('kds-serve-ready-only-item'));
    await waitFor(() => {
      expect(mockUpdateItem).toHaveBeenCalledWith('ord-ready-only', 'ready-only-item', 'Served');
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

    await screen.findByTestId('kds-card-InPreparation-ord-ready');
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

  it('lets a Manager see Rechnung and open payment', async () => {
    mockAuthUser.current = {
      id: 'manager-1',
      role: 'Manager',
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
    fireEvent.press(await screen.findByTestId('kds-bill-ord-served'));
    expect(consumeKitchenBill()).toEqual({ tableNumber: 7 });
    expect(mockPush).toHaveBeenCalledWith('/(tabs)/cash-register');
  });

  it('hides Rechnung from a Waiter even with payment.take', async () => {
    mockAuthUser.current = {
      id: 'waiter-1',
      role: 'Waiter',
      permissions: ['kitchen.view', 'kitchen.serve', 'payment.take'],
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
    await screen.findByTestId('kds-columns');
    expect(screen.queryByTestId('kds-bill-ord-served')).toBeNull();
  });

  it('hides an order older than the auto-clear threshold', async () => {
    mockList.mockResolvedValue([
      pendingOrder({
        id: 'ord-stale',
        tableNumber: '9',
        createdAtUtc: new Date(Date.now() - 31 * 60 * 1000).toISOString(),
      }),
      pendingOrder({
        id: 'ord-fresh',
        tableNumber: '12',
        createdAtUtc: new Date().toISOString(),
      }),
    ]);

    await render(<KitchenDisplayScreen />);

    expect(await screen.findByTestId('kds-card-Pending-ord-fresh')).toBeTruthy();
    expect(screen.queryByTestId('kds-card-Pending-ord-stale')).toBeNull();
    expect(screen.queryByLabelText('Tisch 9')).toBeNull();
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

  it('cancels immediately on Stornieren without a confirmation dialog', async () => {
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

  it('shows the permission error when cancel returns 403', async () => {
    mockAuthUser.current = {
      id: 'cashier-1',
      role: 'Cashier',
      permissions: ['kitchen.view', 'payment.cancel'],
    };
    mockCancel.mockRejectedValue({ status: 403 });

    await render(<KitchenDisplayScreen />);
    await fireEvent.press(await screen.findByTestId('kds-cancel-ord-1'));

    await waitFor(() => {
      expect(showAlert).toHaveBeenCalledWith(
        'Keine Berechtigung zum Stornieren dieser Bestellung.'
      );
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
