import { describe, expect, it } from '@jest/globals';

import {
  applySplitTender,
  canCompleteSplitPayment,
  splitCashChange,
  splitRemainingAmount,
} from '../utils/posSplitPayment';
import { cashChangeDue } from '../utils/posPaymentCoverage';

describe('split payment', () => {
  it('completes a sale with cash and card when the amounts equal the total', () => {
    const afterCash = applySplitTender({
      totalAmount: 70,
      tenders: [],
      method: 'cash',
      enteredAmount: 50,
    });
    expect(afterCash.ok).toBe(true);
    if (!afterCash.ok) return;
    expect(splitRemainingAmount(70, afterCash.tenders)).toBe(20);

    const afterCard = applySplitTender({
      totalAmount: 70,
      tenders: afterCash.tenders,
      method: 'card',
      enteredAmount: 20,
    });
    expect(afterCard.ok).toBe(true);
    if (!afterCard.ok) return;
    expect(splitRemainingAmount(70, afterCard.tenders)).toBe(0);
    expect(canCompleteSplitPayment(70, afterCard.tenders)).toBe(true);
  });

  it('rejects a card amount above Restbetrag and allows cash change', () => {
    const cash = applySplitTender({
      totalAmount: 70,
      tenders: [],
      method: 'cash',
      enteredAmount: 50,
    });
    expect(cash.ok).toBe(true);
    if (!cash.ok) return;

    const overCard = applySplitTender({
      totalAmount: 70,
      tenders: cash.tenders,
      method: 'card',
      enteredAmount: 25,
    });
    expect(overCard.ok).toBe(false);

    const cashOver = applySplitTender({
      totalAmount: 20,
      tenders: [],
      method: 'cash',
      enteredAmount: 50,
    });
    expect(cashOver.ok).toBe(true);
    if (!cashOver.ok) return;
    expect(cashOver.tenders[0]?.amount).toBe(20);
    expect(splitCashChange(cashOver.tenders)).toBe(30);
  });
});

describe('cash change', () => {
  it('calculates Wechselgeld as cash given minus the total', () => {
    expect(cashChangeDue(50, 32)).toBe(18);
    expect(cashChangeDue(20, 20)).toBeNull();
  });
});
