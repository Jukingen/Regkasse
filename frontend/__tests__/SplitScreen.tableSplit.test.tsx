import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

const mockSplitItems = jest.fn<(source: number, target: number, ids: string[]) => Promise<void>>();
const mockFetch = jest.fn<(table: number, force?: boolean) => Promise<unknown>>();
const mockStart = jest.fn<(cartRowId: string) => Promise<unknown>>();

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

const mockRouter = { back: jest.fn(), push: jest.fn() };

jest.mock('expo-router', () => ({
  useRouter: () => mockRouter,
  useLocalSearchParams: () => ({ tableNumber: '1' }),
}));

jest.mock('../services/api/splitService', () => ({
  splitService: {
    start: (cartRowId: string) => mockStart(cartRowId),
    assignItem: jest.fn(async () => undefined),
    complete: jest.fn(async () => undefined),
  },
}));

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalFeatures: () => ({
    posFeatures: { tables: true },
    posLayout: 'tables',
    profileId: 'gastronomy-tables',
    isLoading: false,
  }),
}));

jest.mock('../contexts/CartContext', () => ({
  useCart: () => ({
    fetchTableCart: (table: number, force?: boolean) => mockFetch(table, force),
    getCartForTable: () => ({
      items: [
        { itemId: 'line-keep', productId: 'p-1', productName: 'Salat', qty: 1 },
        { itemId: 'line-move', productId: 'p-2', productName: 'Bier', qty: 1 },
      ],
    }),
    splitCartItems: (source: number, target: number, ids: string[]) =>
      mockSplitItems(source, target, ids),
  }),
}));

jest.mock('../components/charts/PosSplitBillVisual', () => ({
  PosSplitBillVisual: () => null,
}));

import { SplitScreenContent } from '../app/(screens)/SplitScreen';
import { NotificationProvider } from '../contexts/NotificationContext';
import { ThemeProvider } from '../contexts/ThemeContext';
import { changeLanguage } from '../i18n';

describe('SplitScreen table split', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockSplitItems.mockReset();
    mockFetch.mockReset();
    mockStart.mockReset();
    mockSplitItems.mockResolvedValue(undefined);
    mockFetch.mockResolvedValue(null);
    mockStart.mockResolvedValue({
      id: 'session-1',
      originalCartId: 'cart-row-1',
      originalCartKey: 'cart-1',
      tableNumber: 1,
      isCompleted: false,
      createdAt: '2026-12-20T00:00:00Z',
      items: [
        {
          id: 'split-1',
          productId: 'p-1',
          productName: 'Salat',
          quantity: 1,
          price: 8,
          lineTotal: 8,
          customerName: '',
          seatNumber: 0,
        },
      ],
      grandTotal: 8,
    });
  });

  it('moves selected items to a new table', async () => {
    const view = await render(
      <ThemeProvider>
        <NotificationProvider>
          <SplitScreenContent cartRowId="cart-row-1" tableNumber={1} />
        </NotificationProvider>
      </ThemeProvider>
    );

    expect(mockStart).toHaveBeenCalledWith('cart-row-1');
    fireEvent.press(await screen.findByTestId('pos-split-tab-tables'));
    fireEvent.press(await screen.findByTestId('pos-split-item-line-move'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-split-item-line-move').props.accessibilityState?.selected).toBe(
        true
      );
    });
    fireEvent.press(screen.getByTestId('pos-split-target-2'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-split-target-2').props.accessibilityState?.selected).toBe(true);
    });
    fireEvent.press(screen.getByTestId('pos-split-table-confirm'));

    await waitFor(() => {
      expect(mockSplitItems).toHaveBeenCalledWith(1, 2, ['line-move']);
    });
    expect(await screen.findByLabelText('Positionen von Tisch 1 nach Tisch 2 verschoben')).toBeTruthy();
    view.unmount();
  });
});
