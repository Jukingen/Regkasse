import { describe, expect, it } from '@jest/globals';

import { parseDailySalesSummary } from '../services/api/parseDailySalesSummary';

describe('parseDailySalesSummary', () => {
  it('sums sales tenders, net, and the five highest quantities', () => {
    const summary = parseDailySalesSummary(
      {
        grossTotalAmount: 30,
        taxTotalAmount: 5,
        paymentRowCount: 9,
        byPaymentMethod: [
          { methodKey: '0', count: 2, totalAmount: 18 },
          { methodKey: '1', count: 1, totalAmount: 12 },
        ],
      },
      {
        topSellingByQuantity: [
          { productName: 'Kaffee', quantitySold: 3 },
          { productName: 'Kuchen', quantitySold: 8 },
          { productName: 'Tee', quantitySold: 1 },
          { productName: 'Saft', quantitySold: 4 },
          { productName: 'Brot', quantitySold: 2 },
          { productName: 'Suppe', quantitySold: 6 },
        ],
      }
    );

    expect(summary.gross).toBe(30);
    expect(summary.vat).toBe(5);
    expect(summary.net).toBe(25);
    expect(summary.receiptCount).toBe(3);
    expect(summary.payments.map((row) => row.label)).toEqual(['Bar', 'Karte']);
    expect(summary.payments[0]).toMatchObject({ count: 2, amount: 18 });
    expect(summary.topProducts.map((row) => row.name)).toEqual(['Kuchen', 'Suppe', 'Saft', 'Kaffee', 'Brot']);
    expect(summary.topProducts[0]?.quantity).toBe(8);
    expect(summary.topProducts.some((row) => row.name === 'Tee')).toBe(false);
  });
});
