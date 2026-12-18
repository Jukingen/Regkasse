import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import { TableSelector } from '../components/TableSelector';
import { changeLanguage } from '../i18n';
import type { EffectiveTableDto } from '../services/api/posTables';
import * as posTables from '../services/api/posTables';
import { recordedPans, tableLayoutTestState } from './helpers/tableLayoutTestState';

jest.mock('../components/TableSelectorTile', () => {
  const React = require('react') as typeof import('react');
  const { Text } = require('react-native') as typeof import('react-native');
  return {
    TableSelectorTile: ({ tableNumber, label }: { tableNumber: number; label?: string }) =>
      React.createElement(
        React.Fragment,
        null,
        React.createElement(Text, null, `tile-${tableNumber}`),
        label && label !== `Tisch ${tableNumber}` ? React.createElement(Text, null, label) : null,
      ),
    webTablePressableOutlineOff: {},
  };
});

jest.mock('../utils/posWindowWidth', () => {
  const state = require('./helpers/tableLayoutTestState') as typeof import('./helpers/tableLayoutTestState');
  return {
    usePosWindowWidth: () => state.tableLayoutTestState.width,
  };
});

jest.mock('react-native-gesture-handler', () => {
  const React = require('react') as typeof import('react');
  const { View } = require('react-native') as typeof import('react-native');
  const state = require('./helpers/tableLayoutTestState') as typeof import('./helpers/tableLayoutTestState');
  return {
    GestureDetector: ({ children }: { children: React.ReactNode }) =>
      React.createElement(View, null, children),
    Gesture: {
      Pan: () => {
        const gesture: {
          runOnJS: () => typeof gesture;
          enabled: () => typeof gesture;
          onEnd: (fn: (event: { translationX: number; translationY: number }) => void) => typeof gesture;
          onEndFn?: (event: { translationX: number; translationY: number }) => void;
        } = {
          runOnJS() {
            return gesture;
          },
          enabled() {
            return gesture;
          },
          onEnd(fn) {
            gesture.onEndFn = fn;
            return gesture;
          },
        };
        state.recordedPans.push(gesture);
        return gesture;
      },
    },
  };
});

jest.mock('../contexts/AuthContext', () => {
  const state = require('./helpers/tableLayoutTestState') as typeof import('./helpers/tableLayoutTestState');
  return {
    useAuth: () => ({ user: state.tableLayoutTestState.user }),
  };
});

jest.mock('../services/api/posTables', () => ({
  getEffectiveTables: jest.fn(),
  saveUserLayout: jest.fn(),
  resetUserLayout: jest.fn(),
  layoutWriteErrorMessage: (error: { response?: { data?: { message?: unknown } } }) => {
    const message = error?.response?.data?.message;
    return typeof message === 'string' && message.trim() ? message.trim() : undefined;
  },
  toUserLayoutSaveItems: (
    rows: readonly {
      id: string;
      name: string;
      nameFrom: string;
      x: number;
      y: number;
      width: number;
      height: number;
    }[]
  ) =>
    rows.map((row) => ({
      posTableId: row.id,
      name: row.nameFrom === 'user' ? row.name : null,
      x: Math.max(0, Math.round(row.x)),
      y: Math.max(0, Math.round(row.y)),
      width: Math.min(400, Math.max(44, Math.round(row.width))),
      height: Math.min(400, Math.max(44, Math.round(row.height))),
    })),
}));

jest.mock('react-native-safe-area-context', () => ({
  useSafeAreaInsets: () => ({ top: 0, right: 0, bottom: 0, left: 0 }),
}));

const getEffectiveTables = posTables.getEffectiveTables as unknown as jest.MockedFunction<
  () => Promise<EffectiveTableDto[]>
>;
const saveUserLayout = posTables.saveUserLayout as unknown as jest.MockedFunction<
  (items: unknown) => Promise<EffectiveTableDto[]>
>;
const resetUserLayout = posTables.resetUserLayout as unknown as jest.MockedFunction<() => Promise<void>>;

const mockTableProfile = {
  profileId: 'gastronomy-tables',
  posLayout: 'tables',
  tables: true,
  tableCount: 3,
  tableNames: ['Terrasse'] as string[],
};

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalFeatures: () => ({
    profileId: mockTableProfile.profileId,
    posLayout: mockTableProfile.posLayout,
    posFeatures: { tables: mockTableProfile.tables },
    posChrome: {
      cartPosition: 'left',
      hiddenCategories: [],
      quickCashButtons: [10, 20, 50],
      categoryOrder: [],
      tableCount: mockTableProfile.tableCount,
      tableNames: mockTableProfile.tableNames,
      favoriteProductIds: [],
      tipOptions: [5, 10, 15],
    },
    requiredFields: { customer: [], product: [] },
    optionalFields: { customer: [], product: [] },
  }),
}));

function sampleTable(overrides: Partial<EffectiveTableDto> = {}): EffectiveTableDto {
  return {
    id: 'table-1',
    number: 1,
    name: 'Terrasse',
    x: 10,
    y: 20,
    width: 120,
    height: 80,
    nameFrom: 'tenant',
    geometryFrom: 'tenant',
    ...overrides,
  };
}

function renderSelector(onTableSelect: (tableNumber: number) => void = () => undefined) {
  return render(
    <TableSelector
      selectedTable={1}
      onTableSelect={onTableSelect}
      tableCarts={new Map()}
      recoveryData={null}
      tableSelectionLoading={null}
      onClearAllTables={() => undefined}
    />
  );
}

describe('TableSelector effective layout', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    recordedPans.length = 0;
    tableLayoutTestState.width = 1024;
    tableLayoutTestState.user = { role: 'Cashier', permissions: ['table.manage'] };
    mockTableProfile.tableCount = 3;
    mockTableProfile.tableNames = ['Terrasse'];
    getEffectiveTables.mockReset();
    saveUserLayout.mockReset();
    resetUserLayout.mockReset();
    getEffectiveTables.mockResolvedValue([]);
    saveUserLayout.mockImplementation(async (items: unknown) => items as EffectiveTableDto[]);
    resetUserLayout.mockResolvedValue(undefined);
  });

  it('renders canvas tiles from the effective layout on a tablet', async () => {
    getEffectiveTables.mockResolvedValue([sampleTable(), sampleTable({ id: 'table-2', number: 2, name: 'Bar', x: 160, y: 20 })]);
    const onTableSelect = jest.fn();
    await renderSelector(onTableSelect);

    expect(await screen.findByTestId('pos-table-canvas')).toBeTruthy();
    const board = StyleSheet.flatten(screen.getByTestId('pos-table-canvas-board').props.style);
    expect(board.width).toBe(336);
    expect(board.height).toBe(176);
    expect(screen.getByText('Terrasse')).toBeTruthy();
    expect(screen.getByText('Bar')).toBeTruthy();
    expect(screen.getByText('Layout bearbeiten')).toBeTruthy();
    expect(screen.queryByTestId('pos-table-scroll')).toBeNull();

    fireEvent.press(await screen.findByTestId('pos-table-canvas-tile-2'));
    expect(onTableSelect).toHaveBeenCalledWith(2);
  });

  it('keeps the posChrome grid when the layout request fails', async () => {
    getEffectiveTables.mockRejectedValue({ response: { status: 404 } });
    await renderSelector();

    expect(await screen.findByText('Terrasse')).toBeTruthy();
    expect(screen.getByText('Tisch wählen')).toBeTruthy();
    expect(screen.queryByTestId('pos-table-canvas')).toBeNull();
    expect(screen.queryByText('Layout bearbeiten')).toBeNull();
  });

  it('uses a wrapping grid on a phone and hides layout editing', async () => {
    tableLayoutTestState.width = 400;
    getEffectiveTables.mockResolvedValue([sampleTable()]);
    await renderSelector();

    expect(await screen.findByTestId('pos-table-phone-grid')).toBeTruthy();
    expect(screen.getByText('Terrasse')).toBeTruthy();
    expect(screen.queryByTestId('pos-table-canvas')).toBeNull();
    expect(screen.queryByText('Layout bearbeiten')).toBeNull();
  });

  it('hides layout editing without table.manage', async () => {
    tableLayoutTestState.user = { role: 'Cashier', permissions: [] };
    getEffectiveTables.mockResolvedValue([sampleTable()]);
    await renderSelector();

    expect(await screen.findByTestId('pos-table-canvas')).toBeTruthy();
    expect(screen.queryByText('Layout bearbeiten')).toBeNull();
  });

  it('updates x/y from a drag and saves that layout', async () => {
    getEffectiveTables.mockResolvedValue([sampleTable()]);
    const onTableSelect = jest.fn();
    saveUserLayout.mockImplementation(async (items: unknown) => {
      const row = (items as { x: number; y: number; width: number; height: number }[])[0];
      return [sampleTable({ x: row.x, y: row.y, width: row.width, height: row.height, geometryFrom: 'user' })];
    });
    await renderSelector(onTableSelect);
    expect(await screen.findByTestId('pos-table-layout-edit')).toBeTruthy();

    recordedPans.length = 0;
    await fireEvent.press(screen.getByTestId('pos-table-layout-edit'));
    await waitFor(() => {
      expect(recordedPans.length).toBeGreaterThanOrEqual(2);
    });

    const move = recordedPans[recordedPans.length - 2];
    await act(async () => {
      move.onEndFn?.({ translationX: 30, translationY: 15 });
    });

    await waitFor(() => {
      const flat = StyleSheet.flatten(screen.getByTestId('pos-table-canvas-tile-1').props.style);
      expect(flat.left).toBe(40);
      expect(flat.top).toBe(35);
    });

    await fireEvent.press(screen.getByTestId('pos-table-canvas-tile-1'));
    expect(onTableSelect).not.toHaveBeenCalled();

    await fireEvent.press(screen.getByTestId('pos-table-layout-save'));
    await waitFor(() => {
      expect(saveUserLayout).toHaveBeenCalledWith([
        expect.objectContaining({
          posTableId: 'table-1',
          name: null,
          x: 40,
          y: 35,
          width: 120,
          height: 80,
        }),
      ]);
    });
    expect(await screen.findByText('Layout gespeichert.')).toBeTruthy();
  });

  it('resets the personal layout and reloads the effective tiles', async () => {
    const restored = sampleTable({ x: 0, y: 0, geometryFrom: 'tenant' });
    getEffectiveTables.mockResolvedValueOnce([sampleTable()]).mockResolvedValueOnce([restored]);
    await renderSelector();
    await fireEvent.press(await screen.findByTestId('pos-table-layout-edit'));
    await fireEvent.press(await screen.findByTestId('pos-table-layout-reset'));

    await waitFor(() => {
      expect(resetUserLayout).toHaveBeenCalledTimes(1);
    });
    expect(getEffectiveTables).toHaveBeenCalledTimes(2);
    expect(await screen.findByText('Layout zurückgesetzt.')).toBeTruthy();
    const flat = StyleSheet.flatten(screen.getByTestId('pos-table-canvas-tile-1').props.style);
    expect(flat.left).toBe(0);
    expect(flat.top).toBe(0);
  });
});
