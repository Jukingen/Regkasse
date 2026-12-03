import { parsePosDailySales } from '../services/api/parsePosDailySales';

describe('parsePosDailySales', () => {
  test('reads totals, top products, and VAT rows', () => {
    const parsed = parsePosDailySales({
      businessDate: '2026-06-02',
      totalSales: 18,
      receiptCount: 2,
      topProducts: [{ name: 'Kaffee', quantity: 3, gross: 18, net: 15, vat: 3 }],
      vatBreakdown: [{ rateLabel: '20%', net: 15, vat: 3, gross: 18 }],
    });
    expect(parsed.totalSales).toBe(18);
    expect(parsed.topProducts[0]?.name).toBe('Kaffee');
    expect(parsed.vatBreakdown[0]?.rateLabel).toBe('20%');
  });

  test('returns zeros for an empty payload', () => {
    const parsed = parsePosDailySales(null);
    expect(parsed.receiptCount).toBe(0);
    expect(parsed.topProducts).toEqual([]);
    expect(parsed.vatBreakdown).toEqual([]);
  });
});
