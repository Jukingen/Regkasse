import { describe, expect, it } from '@jest/globals';

import {
  POS_TABLE_STATUS_COLORS,
  resolvePosTableStatus,
} from '../utils/posTableStatus';

describe('resolvePosTableStatus', () => {
  it('maps empty, occupied, reserved, and cleaning from cart/order state', () => {
    expect(resolvePosTableStatus({ itemCount: 0 })).toBe('empty');
    expect(resolvePosTableStatus({ itemCount: 3 })).toBe('occupied');
    expect(resolvePosTableStatus({ itemCount: 0, customerName: 'Huber' })).toBe('reserved');
    expect(resolvePosTableStatus({ itemCount: 0, customerName: 'Kasiyer' })).toBe('empty');
    expect(resolvePosTableStatus({ itemCount: 0, customerName: 'Cashier' })).toBe('empty');
    expect(resolvePosTableStatus({ itemCount: 0, orderStatus: 'OnHold' })).toBe('reserved');
    expect(resolvePosTableStatus({ itemCount: 0, orderStatus: 'Served' })).toBe('cleaning');
    expect(resolvePosTableStatus({ itemCount: 0, orderStatus: 'Cleaning' })).toBe('cleaning');
  });

  it('uses the requested status colors', () => {
    expect(POS_TABLE_STATUS_COLORS.empty).toBe('#16a34a');
    expect(POS_TABLE_STATUS_COLORS.occupied).toBe('#dc2626');
    expect(POS_TABLE_STATUS_COLORS.reserved).toBe('#eab308');
    expect(POS_TABLE_STATUS_COLORS.cleaning).toBe('#6b7280');
  });
});
