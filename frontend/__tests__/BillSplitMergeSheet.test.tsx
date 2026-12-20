import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

import { BillSplitMergeSheet } from '../components/BillSplitMergeSheet';
import { changeLanguage } from '../i18n';

describe('BillSplitMergeSheet', () => {
  beforeEach(async () => {
    await changeLanguage('de');
  });

  it('merges the selected source and target tables', async () => {
    const onMergeTables = jest.fn<(sourceTable: number, targetTable: number) => Promise<void>>(
      async () => undefined
    );
    const onClose = jest.fn();
    await render(
      <BillSplitMergeSheet
        visible
        mode="merge"
        activeTableId={1}
        cartItems={[]}
        onClose={onClose}
        onSplitItems={async () => undefined}
        onMergeTables={onMergeTables}
      />
    );

    expect(await screen.findByText('Tische zusammenführen')).toBeTruthy();
    fireEvent.press(screen.getByTestId('pos-table-op-source-2'));
    fireEvent.press(await screen.findByTestId('pos-table-op-target-3'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-table-op-target-3').props.accessibilityState?.selected).toBe(
        true
      );
    });
    fireEvent.press(screen.getByTestId('pos-table-op-confirm'));

    await waitFor(() => {
      expect(onMergeTables).toHaveBeenCalledWith(2, 3);
    });
    expect(onClose).toHaveBeenCalled();
  });

  it('moves the selected source table onto a free target', async () => {
    const onMoveTable = jest.fn<(sourceTable: number, targetTable: number) => Promise<void>>(
      async () => undefined
    );
    await render(
      <BillSplitMergeSheet
        visible
        mode="move"
        activeTableId={4}
        cartItems={[]}
        occupiedTables={[4]}
        onClose={() => undefined}
        onSplitItems={async () => undefined}
        onMergeTables={async () => undefined}
        onMoveTable={onMoveTable}
      />
    );

    expect(await screen.findByText('Tisch wechseln')).toBeTruthy();
    fireEvent.press(await screen.findByTestId('pos-table-op-target-5'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-table-op-target-5').props.accessibilityState?.selected).toBe(
        true
      );
    });
    fireEvent.press(screen.getByTestId('pos-table-op-confirm'));

    await waitFor(() => {
      expect(onMoveTable).toHaveBeenCalledWith(4, 5);
    });
  });

  it('splits selected items onto the target table', async () => {
    const onSplitItems = jest.fn<(targetTable: number, itemIds: string[]) => Promise<void>>(
      async () => undefined
    );
    await render(
      <BillSplitMergeSheet
        visible
        mode="split"
        activeTableId={1}
        cartItems={[
          { itemId: 'line-1', productId: 'p-1', productName: 'Suppe', qty: 1 },
          { itemId: 'line-2', productId: 'p-2', productName: 'Bier', qty: 2 },
        ]}
        onClose={() => undefined}
        onSplitItems={onSplitItems}
        onMergeTables={async () => undefined}
      />
    );

    fireEvent.press(await screen.findByTestId('pos-table-op-item-line-2'));
    fireEvent.press(screen.getByTestId('pos-table-op-target-7'));
    await waitFor(() => {
      expect(screen.getByTestId('pos-table-op-target-7').props.accessibilityState?.selected).toBe(
        true
      );
    });
    fireEvent.press(screen.getByTestId('pos-table-op-confirm'));

    await waitFor(() => {
      expect(onSplitItems).toHaveBeenCalledWith(7, ['line-2']);
    });
  });
});
