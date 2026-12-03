import dayjs from 'dayjs';
import { describe, expect, it } from 'vitest';

import { defaultSalesRange, formatVatRate } from '../salesDetailedDisplay';

describe('defaultSalesRange', () => {
  it('covers today and the previous 29 days', () => {
    const [from, to] = defaultSalesRange(dayjs('2026-12-03T15:00:00'));
    expect(from.format('YYYY-MM-DD')).toBe('2026-11-04');
    expect(to.format('YYYY-MM-DD')).toBe('2026-12-03');
    expect(to.diff(from, 'day')).toBe(29);
  });
});

describe('formatVatRate', () => {
  it('labels standard and reduced Austrian rates', () => {
    expect(formatVatRate(100, 20)).toBe('20%');
    expect(formatVatRate(100, 10)).toBe('10%');
    expect(formatVatRate(100, 0)).toBe('0%');
  });

  it('keeps a blended rate off the statutory labels', () => {
    expect(formatVatRate(100, 15)).toBe('15,0%');
  });
});
