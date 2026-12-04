import { canShowPosStornoRefundButton, canShowPosVoucherEntry } from '../utils/posStornoRefundGate';

const cashier = {
  role: 'Cashier',
  permissions: ['payment.cancel', 'refund.create'],
};

describe('PaymentModal tenant flags', () => {
  it('hides Storno when the tenant flag is false even if the cashier may cancel', () => {
    expect(canShowPosStornoRefundButton(cashier, { stornoEnabled: false })).toBe(false);
  });

  it('shows Storno when the flag is on and the cashier has both permissions', () => {
    expect(canShowPosStornoRefundButton(cashier, { stornoEnabled: true })).toBe(true);
    expect(canShowPosStornoRefundButton(cashier)).toBe(true);
  });

  it('hides Storno and Gutschein together when the tenant turns both off', () => {
    expect(canShowPosStornoRefundButton(cashier, { stornoEnabled: false })).toBe(false);
    expect(canShowPosVoucherEntry(false)).toBe(false);
  });

  it('hides Gutschein only when voucher is explicitly false', () => {
    expect(canShowPosVoucherEntry(false)).toBe(false);
    expect(canShowPosVoucherEntry(true)).toBe(true);
    expect(canShowPosVoucherEntry(undefined)).toBe(true);
  });
});
