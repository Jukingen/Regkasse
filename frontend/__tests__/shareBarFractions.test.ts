import { shareBarFractions, visibleShareBarFractions } from '../utils/shareBarFractions';

describe('shareBarFractions', () => {
  test('scales each positive value to the largest one', () => {
    expect(shareBarFractions([10, 5, 2.5])).toEqual([1, 0.5, 0.25]);
  });

  test('treats zero, negative, and non-finite values as empty bars', () => {
    expect(shareBarFractions([0, -4, Number.NaN, 8])).toEqual([0, 0, 0, 1]);
  });

  test('returns zeros when nothing is positive', () => {
    expect(shareBarFractions([0, -1])).toEqual([0, 0]);
    expect(shareBarFractions([])).toEqual([]);
  });

  test('keeps a small positive share visible without passing full width', () => {
    const [small, large] = visibleShareBarFractions([1, 100]);
    expect(small).toBeGreaterThanOrEqual(0.08);
    expect(small).toBeLessThan(1);
    expect(large).toBe(1);
  });
});
