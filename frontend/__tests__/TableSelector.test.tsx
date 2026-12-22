import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';

import { TableSelector } from '../components/TableSelector';
import { changeLanguage } from '../i18n';

const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_TABLE_OPS: 'EnableTableOps',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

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

jest.mock('react-native-gesture-handler', () => {
  const chain = () => {
    const gesture = {
      runOnJS: () => gesture,
      enabled: () => gesture,
      onEnd: () => gesture,
    };
    return gesture;
  };
  return {
    GestureDetector: ({ children }: { children: React.ReactNode }) => children,
    Gesture: { Pan: chain },
  };
});

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({ user: null }),
}));

jest.mock('../services/api/posTables', () => ({
  getEffectiveTables: jest.fn(async () => []),
  saveUserLayout: jest.fn(),
  resetUserLayout: jest.fn(),
  toUserLayoutSaveItems: (rows: readonly { id: string }[]) => rows,
  layoutWriteErrorMessage: () => undefined,
}));

const mockTableProfile = {
  profileId: 'gastronomy-tables',
  posLayout: 'tables',
  tables: true,
  tableCount: 10,
  tableNames: [] as string[],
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

jest.mock('react-native-safe-area-context', () => ({
  useSafeAreaInsets: () => ({ top: 0, right: 0, bottom: 0, left: 0 }),
}));

function renderSelector() {
  return render(
    <TableSelector
      selectedTable={1}
      onTableSelect={() => undefined}
      tableCarts={new Map()}
      recoveryData={null}
      tableSelectionLoading={null}
      onClearAllTables={() => undefined}
    />
  );
}

describe('TableSelector', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReset();
    mockUseFeatureFlag.mockReturnValue(true);
    mockTableProfile.profileId = 'gastronomy-tables';
    mockTableProfile.posLayout = 'tables';
    mockTableProfile.tables = true;
    mockTableProfile.tableCount = 10;
    mockTableProfile.tableNames = [];
  });

  it('renders the tenant table count and custom names', async () => {
    mockTableProfile.tableCount = 3;
    mockTableProfile.tableNames = ['Terrasse', 'Bar'];
    await renderSelector();
    expect(await screen.findByText('tile-1')).toBeTruthy();
    expect(screen.getByText('Terrasse')).toBeTruthy();
    expect(screen.getByText('tile-2')).toBeTruthy();
    expect(screen.getByText('Bar')).toBeTruthy();
    expect(screen.getByText('tile-3')).toBeTruthy();
    expect(screen.queryByText('tile-4')).toBeNull();
  });

  it('shows the table row when tables is on', async () => {
    await renderSelector();
    expect(await screen.findByText('Tisch wählen')).toBeTruthy();
    expect(screen.getByText('tile-1')).toBeTruthy();
    expect(screen.getByText('tile-10')).toBeTruthy();
  });

  it('keeps tables 1-10 for gastronomy-tables even when the feature flag is off', async () => {
    mockTableProfile.tables = false;
    await renderSelector();
    expect(await screen.findByText('tile-1')).toBeTruthy();
    expect(screen.getByText('tile-10')).toBeTruthy();
  });

  it('hides the table row when tables is off on a non-table profile', async () => {
    mockTableProfile.profileId = 'default';
    mockTableProfile.posLayout = 'standard';
    mockTableProfile.tables = false;
    await renderSelector();
    expect(screen.queryByText('Tisch wählen')).toBeNull();
    expect(screen.queryByText('tile-1')).toBeNull();
  });

  it('wraps tiles in the wide order column without dropping a table', async () => {
    await render(
      <TableSelector
        selectedTable={5}
        onTableSelect={() => undefined}
        tableCarts={new Map()}
        recoveryData={null}
        tableSelectionLoading={null}
        onClearAllTables={() => undefined}
        layout="wrap"
      />
    );
    expect(await screen.findByText('Tisch wählen')).toBeTruthy();
    expect(screen.getByTestId('pos-table-wrap')).toBeTruthy();
    expect(screen.getByText('tile-1')).toBeTruthy();
    expect(screen.getByText('tile-10')).toBeTruthy();
    expect(screen.queryByText('tile-11')).toBeNull();
  });

  it('uses a horizontal strip with a range label when wrap has more than 10 tables', async () => {
    mockTableProfile.tableCount = 20;
    await render(
      <TableSelector
        selectedTable={1}
        onTableSelect={() => undefined}
        tableCarts={new Map()}
        recoveryData={null}
        tableSelectionLoading={null}
        onClearAllTables={() => undefined}
        layout="wrap"
      />
    );
    expect(await screen.findByTestId('pos-table-strip')).toBeTruthy();
    expect(screen.queryByTestId('pos-table-wrap')).toBeNull();
    expect(screen.getByTestId('pos-table-range')).toBeTruthy();
    expect(screen.getByText('tile-1')).toBeTruthy();
    expect(screen.getByText('tile-20')).toBeTruthy();
  });

  it('exposes merge and move actions for table operations', async () => {
    const onMergeTables = jest.fn();
    const onMoveTable = jest.fn();
    await render(
      <TableSelector
        selectedTable={1}
        onTableSelect={() => undefined}
        tableCarts={new Map()}
        recoveryData={null}
        tableSelectionLoading={null}
        onClearAllTables={() => undefined}
        onMergeTables={onMergeTables}
        onMoveTable={onMoveTable}
      />
    );

    expect(await screen.findByText('Tische zusammenführen')).toBeTruthy();
    expect(screen.getByText('Tisch wechseln')).toBeTruthy();
    fireEvent.press(screen.getByTestId('pos-table-merge'));
    fireEvent.press(screen.getByTestId('pos-table-move'));
    expect(onMergeTables).toHaveBeenCalledTimes(1);
    expect(onMoveTable).toHaveBeenCalledTimes(1);
  });
});
