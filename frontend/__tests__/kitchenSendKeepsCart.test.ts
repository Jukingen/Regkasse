import { describe, expect, it } from '@jest/globals';
import fs from 'fs';
import path from 'path';

const source = fs.readFileSync(path.join(__dirname, '../app/(tabs)/cash-register.tsx'), 'utf8');

function sendToKitchenSource(): string {
  const start = source.indexOf('const handleSendToKitchen');
  const end = source.indexOf('const handleClearAllTables');
  return source.slice(start, end);
}

describe('send to kitchen keeps the table cart', () => {
  it('does not clear or complete the cart after the kitchen ticket is created', () => {
    const send = sendToKitchenSource();
    expect(send).toContain('createKitchenOrder');
    expect(send).not.toContain('clearCart');
    expect(send).not.toContain('Completed');
  });

  it('Rechnung still loads that table cart into the payment modal', () => {
    expect(source).toContain('peekKitchenBill');
    expect(source).toContain('openKitchenBillPayment');
    expect(source).toContain('consumeKitchenBill');
  });

  it('loads the table cart before send when cartRowId is missing', () => {
    const send = sendToKitchenSource();
    expect(send).toContain('currentCart?.cartRowId');
    expect(send).toContain('fetchTableCart(activeTableId, true)');
    expect(send).toContain('cartId: cartRowId');
  });

  it('shows the empty-cart and load-failed messages after Rechnung', () => {
    expect(source).toContain("t('verticalProfiles:screens.kitchen.noOpenItems')");
    expect(source).toContain("t('verticalProfiles:screens.kitchen.billLoadFailed')");
  });
});
