import { describe, expect, it } from 'vitest';

import { resolveGaugeColor } from '../gaugeColor';

const colors = { success: 'green', warning: 'gold', error: 'red' };

describe('resolveGaugeColor', () => {
  it('treats higher values as better when higherIsBetter is true', () => {
    const base = { higherIsBetter: true, goodAt: 99, warnAt: 95, ...colors };
    expect(resolveGaugeColor({ ...base, value: 99 })).toBe('green');
    expect(resolveGaugeColor({ ...base, value: 95 })).toBe('gold');
    expect(resolveGaugeColor({ ...base, value: 94.9 })).toBe('red');
  });

  it('reverses the thresholds when higherIsBetter is false', () => {
    const base = { higherIsBetter: false, goodAt: 1, warnAt: 5, ...colors };
    expect(resolveGaugeColor({ ...base, value: 0 })).toBe('green');
    expect(resolveGaugeColor({ ...base, value: 1 })).toBe('green');
    expect(resolveGaugeColor({ ...base, value: 5 })).toBe('gold');
    expect(resolveGaugeColor({ ...base, value: 5.1 })).toBe('red');
  });

  it('uses the SLA met flag instead of the numeric bands', () => {
    const base = { higherIsBetter: true, goodAt: 99, warnAt: 95, value: 99.2, ...colors };
    expect(resolveGaugeColor({ ...base, targetMet: false })).toBe('red');
    expect(resolveGaugeColor({ ...base, targetMet: true })).toBe('green');
  });
});
