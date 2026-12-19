import { beforeEach, describe, expect, it } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import { TableSelectorTile } from '../components/TableSelectorTile';
import { TableStatusLegend } from '../components/TableStatusLegend';
import { changeLanguage } from '../i18n';
import {
  POS_TABLE_STATUS_BACKGROUNDS,
  POS_TABLE_STATUS_COLORS,
  type PosTableVisualStatus,
} from '../utils/posTableStatus';

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

function flattenBackground(testID: string): string | undefined {
  const node = screen.getByTestId(testID);
  const flat = StyleSheet.flatten(node.props.style);
  return typeof flat?.backgroundColor === 'string' ? flat.backgroundColor : undefined;
}

describe('table status visualization', () => {
  beforeEach(async () => {
    await changeLanguage('de');
  });

  it.each([
    ['empty', 0],
    ['occupied', 2],
    ['reserved', 0],
    ['cleaning', 0],
  ] as const)('paints %s tiles with the matching status color', async (status, itemCount) => {
    await render(
      <TableSelectorTile
        tableNumber={4}
        itemCount={itemCount}
        status={status as PosTableVisualStatus}
        isSelected={false}
        isLoading={false}
        onPress={() => undefined}
      />
    );

    expect(flattenBackground('pos-table-tile-4')).toBe(
      POS_TABLE_STATUS_BACKGROUNDS[status as PosTableVisualStatus]
    );
    expect(POS_TABLE_STATUS_COLORS[status as PosTableVisualStatus]).toBeTruthy();
  });

  it('renders the four status labels in the legend', async () => {
    await render(<TableStatusLegend />);

    expect(screen.getByTestId('pos-table-status-legend')).toBeTruthy();
    expect(screen.getByText('Frei')).toBeTruthy();
    expect(screen.getByText('Besetzt')).toBeTruthy();
    expect(screen.getByText('Reserviert')).toBeTruthy();
    expect(screen.getByText('Reinigung')).toBeTruthy();
    expect(screen.getByTestId('pos-table-status-legend-empty')).toBeTruthy();
    expect(screen.getByTestId('pos-table-status-legend-occupied')).toBeTruthy();
    expect(screen.getByTestId('pos-table-status-legend-reserved')).toBeTruthy();
    expect(screen.getByTestId('pos-table-status-legend-cleaning')).toBeTruthy();
  });
});
