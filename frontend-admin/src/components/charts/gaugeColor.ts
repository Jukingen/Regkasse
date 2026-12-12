export type GaugeColorInput = {
  value: number;
  higherIsBetter: boolean;
  goodAt: number;
  warnAt: number;
  targetMet?: boolean;
  success: string;
  warning: string;
  error: string;
};

/**
 * Threshold colors for a 0–100 gauge.
 * `targetMet` wins when the caller has an SLA pass/fail flag.
 * When `higherIsBetter` is false, values at or below `goodAt` are success
 * and values at or below `warnAt` are warning.
 */
export function resolveGaugeColor(input: GaugeColorInput): string {
  if (typeof input.targetMet === 'boolean') {
    return input.targetMet ? input.success : input.error;
  }
  if (input.higherIsBetter) {
    if (input.value >= input.goodAt) return input.success;
    if (input.value >= input.warnAt) return input.warning;
    return input.error;
  }
  if (input.value <= input.goodAt) return input.success;
  if (input.value <= input.warnAt) return input.warning;
  return input.error;
}
