import { describe, expect, it } from 'vitest';

import { rankAmountBars, salesDetailedChart } from '../reportChartPoints';

describe('salesDetailedChart', () => {
  it('draws one point per day in date order', () => {
    const chart = salesDetailedChart(
      [
        { name: '2026-12-02', date: '2026-12-02', gross: 20 },
        { name: '2026-12-01', date: '2026-12-01', gross: 10 },
      ],
      'day'
    );
    expect(chart.kind).toBe('line');
    expect(chart.truncated).toBe(false);
    expect(chart.points.map((point) => point.fullLabel)).toEqual(['2026-12-01', '2026-12-02']);
    expect(chart.points.map((point) => point.value)).toEqual([10, 20]);
  });

  it('keeps the ten highest product amounts and marks the rest as truncated', () => {
    const rows = Array.from({ length: 12 }, (_, index) => ({
      name: `Produkt ${index + 1}`,
      gross: index + 1,
    }));
    const chart = salesDetailedChart(rows, 'product');
    expect(chart.kind).toBe('bar');
    expect(chart.truncated).toBe(true);
    expect(chart.points).toHaveLength(10);
    expect(chart.points[0]?.value).toBe(12);
    expect(chart.points[9]?.value).toBe(3);
    expect(chart.points.some((point) => point.fullLabel === 'Produkt 1')).toBe(false);
  });

  it('does not let a non-finite amount outrank a real sale', () => {
    const chart = salesDetailedChart(
      [
        { name: 'Kaffee', gross: Number.NaN },
        { name: 'Tee', gross: 4 },
      ],
      'category'
    );
    expect(chart.points[0]?.fullLabel).toBe('Tee');
    expect(chart.points[1]?.value).toBe(0);
  });
});

describe('rankAmountBars', () => {
  it('keeps every payment method when the cap is above the row count', () => {
    const chart = rankAmountBars(
      [
        { label: 'Karte', amount: 30 },
        { label: 'Bar', amount: 70 },
      ],
      20
    );
    expect(chart.truncated).toBe(false);
    expect(chart.points.map((point) => point.fullLabel)).toEqual(['Bar', 'Karte']);
  });

  it('limits cashiers to the top ten', () => {
    const rows = Array.from({ length: 11 }, (_, index) => ({
      label: `cashier-${index}`,
      amount: index,
    }));
    const chart = rankAmountBars(rows, 10);
    expect(chart.truncated).toBe(true);
    expect(chart.points).toHaveLength(10);
    expect(chart.points[0]?.fullLabel).toBe('cashier-10');
  });
});
