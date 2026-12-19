import { describe, expect, it } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';

import { PosLineChart } from '../components/charts/PosLineChart';
import { PosPieChart } from '../components/charts/PosPieChart';
import { PosSplitBillVisual } from '../components/charts/PosSplitBillVisual';
import { ThemeProvider } from '../contexts/ThemeContext';

describe('POS chart components', () => {
  it('renders the payment-method pie with sample slices', async () => {
    await render(
      <PosPieChart
        testID="pos-payment-method-pie"
        slices={[
          { key: 'cash', label: 'Bar', value: 40, color: '#2F6B3A' },
          { key: 'card', label: 'Karte', value: 35, color: '#1D4E89' },
          { key: 'voucher', label: 'Gutschein', value: 25, color: '#7A5420' },
        ]}
      />
    );

    expect(screen.getByTestId('pos-payment-method-pie')).toBeTruthy();
    expect(screen.getByText('Bar')).toBeTruthy();
    expect(screen.getByText('Karte')).toBeTruthy();
    expect(screen.getByText('Gutschein')).toBeTruthy();
  });

  it('renders the sales trend line with sample points', async () => {
    await render(
      <PosLineChart
        testID="pos-sales-trend-line"
        points={[
          { key: 'd1', label: '12.07', value: 100 },
          { key: 'd2', label: '13.07', value: 140 },
          { key: 'd3', label: '14.07', value: 90 },
        ]}
      />
    );

    expect(screen.getByTestId('pos-sales-trend-line')).toBeTruthy();
    expect(screen.getByText('12.07')).toBeTruthy();
    expect(screen.getByText('14.07')).toBeTruthy();
  });

  it('renders the split-bill visual with sample shares', async () => {
    await render(
      <ThemeProvider>
        <PosSplitBillVisual
          title="Aufteilung"
          items={[
            { key: 'seat-1', label: 'Gast 1', amount: '12.00 €', value: 12 },
            { key: 'seat-2', label: 'Gast 2', amount: '8.00 €', value: 8 },
          ]}
        />
      </ThemeProvider>
    );

    expect(screen.getByTestId('pos-split-bill-visual')).toBeTruthy();
    expect(screen.getByText('Aufteilung')).toBeTruthy();
    expect(screen.getByText('Gast 1')).toBeTruthy();
    expect(screen.getByText('Gast 2')).toBeTruthy();
  });
});
