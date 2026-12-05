import { describe, expect, it } from '@jest/globals';

import { visibleStripTableRange } from '../utils/posTableStrip';

describe('visibleStripTableRange', () => {
  it('returns an empty range when there are no tables', () => {
    expect(visibleStripTableRange(0, 300, 0)).toEqual({ start: 0, end: 0 });
  });

  it('shows the first columns at scroll offset 0', () => {
    // 300px viewport / 88px pitch ≈ 4 columns → 8 tables in two rows
    expect(visibleStripTableRange(0, 300, 50, 80, 8, 2)).toEqual({ start: 1, end: 8 });
  });

  it('advances the range when the strip is scrolled', () => {
    expect(visibleStripTableRange(176, 300, 50, 80, 8, 2)).toEqual({ start: 5, end: 12 });
  });

  it('clamps the end to the total table count', () => {
    expect(visibleStripTableRange(0, 900, 5, 80, 8, 2)).toEqual({ start: 1, end: 5 });
  });
});
