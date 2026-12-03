import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';

import { TagesumsatzView } from '../components/tagesumsatz/TagesumsatzView';
import { changeLanguage } from '../i18n';
import type { DailySalesSummary } from '../services/api/parseDailySalesSummary';

const summary: DailySalesSummary = {
  gross: 75,
  net: 62.5,
  vat: 12.5,
  receiptCount: 4,
  payments: [
    { label: 'Bar', count: 3, amount: 50 },
    { label: 'Karte', count: 1, amount: 25 },
  ],
  topProducts: [{ name: 'Baguette', quantity: 10 }],
};

describe('TagesumsatzView', () => {
  beforeEach(async () => {
    await changeLanguage('de');
  });

  it('shows totals, Bar and Karte, and the top product', async () => {
    const onRefresh = jest.fn();
    await render(
      <TagesumsatzView
        dateLabel="03.12.2026"
        summary={summary}
        loading={false}
        error={null}
        onRefresh={onRefresh}
        dateControl={null}
      />
    );

    expect(screen.getByText('Tagesumsatz')).toBeTruthy();
    expect(screen.getByText(/03\.12\.2026/)).toBeTruthy();
    expect(screen.getByText(/75,00/)).toBeTruthy();
    expect(screen.getByText(/62,50/)).toBeTruthy();
    expect(screen.getByText(/12,50/)).toBeTruthy();
    expect(screen.getByText('4')).toBeTruthy();
    expect(screen.getByText('Bar')).toBeTruthy();
    expect(screen.getByText('Karte')).toBeTruthy();
    expect(screen.getByText('1. Baguette')).toBeTruthy();

    fireEvent.press(screen.getByTestId('tagesumsatz-refresh'));
    expect(onRefresh).toHaveBeenCalledTimes(1);
  });
});
