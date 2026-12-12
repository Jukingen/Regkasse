/**
 * Bar length relative to the largest positive value in the list.
 * Non-finite and non-positive values stay at 0 so they do not stretch the scale.
 */
export function shareBarFractions(values: readonly number[]): number[] {
  const safe = values.map((value) => (Number.isFinite(value) && value > 0 ? value : 0));
  let max = 0;
  for (const value of safe) {
    if (value > max) max = value;
  }
  if (max <= 0) return safe.map(() => 0);
  return safe.map((value) => value / max);
}

/** Smallest painted fraction so a positive row stays visible next to a much larger one. */
export const SHARE_BAR_MIN_FRACTION = 0.08;

export function visibleShareBarFractions(
  values: readonly number[],
  minVisible: number = SHARE_BAR_MIN_FRACTION
): number[] {
  const floor = Number.isFinite(minVisible) && minVisible > 0 && minVisible < 1 ? minVisible : 0;
  return shareBarFractions(values).map((fraction) =>
    fraction > 0 ? Math.min(1, Math.max(fraction, floor)) : 0
  );
}
