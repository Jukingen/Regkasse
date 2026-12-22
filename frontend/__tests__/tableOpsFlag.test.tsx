import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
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
    TableSelectorTile: ({ tableNumber }: { tableNumber: number }) =>
      React.createElement(Text, null, `tile-${tableNumber}`),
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

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalFeatures: () => ({
    profileId: 'gastronomy-tables',
    posLayout: 'tables',
    posFeatures: { tables: true },
    posChrome: {
      cartPosition: 'left',
      hiddenCategories: [],
      quickCashButtons: [10, 20, 50],
      categoryOrder: [],
      tableCount: 10,
      tableNames: [],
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

function renderOps() {
  return render(
    <TableSelector
      selectedTable={1}
      onTableSelect={() => undefined}
      tableCarts={new Map()}
      recoveryData={null}
      tableSelectionLoading={null}
      onClearAllTables={() => undefined}
      onMergeTables={jest.fn()}
      onMoveTable={jest.fn()}
    />
  );
}

describe('TableSelector table ops flag', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReset();
  });

  it('hides merge and move when EnableTableOps is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    await renderOps();
    expect(await screen.findByText('tile-1')).toBeTruthy();
    expect(screen.queryByText('Tische zusammenführen')).toBeNull();
    expect(screen.queryByText('Tisch wechseln')).toBeNull();
  });

  it('shows merge and move when EnableTableOps is true', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await renderOps();
    expect(await screen.findByText('Tische zusammenführen')).toBeTruthy();
    expect(screen.getByText('Tisch wechseln')).toBeTruthy();
    expect(mockUseFeatureFlag).toHaveBeenCalledWith('EnableTableOps');
  });
});
