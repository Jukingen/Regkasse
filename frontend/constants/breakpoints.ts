/**
 * POS breakpoints – layout and spacing decisions for responsive behavior.
 * Use with useWindowDimensions(); values are width/height in dp.
 */
export const Breakpoints = {
  /** Narrow phone (< 360dp) – reduce padding, ensure scroll */
  xs: 360,
  /** Small phone (< 480dp) */
  sm: 480,
  /** Medium / large phone (< 768dp) */
  md: 768,
  /** Tablet and up (>= 768dp) – ProductList uses 3 columns */
  lg: 768,
} as const;

/** Minimum window height for the cart | catalog split (blocks phone landscape). */
export const POS_SPLIT_MIN_HEIGHT = 600;

/** Split cart column: few tables stay in a short wrap pane. */
export const POS_SPLIT_TABLES_PANE_MAX_HEIGHT = 128;

/** Split cart column: many tables use a 2-row strip + range label. */
export const POS_SPLIT_TABLES_STRIP_PANE_MAX_HEIGHT = 168;

export type BreakpointKey = keyof typeof Breakpoints;

/** Tab bar height (fixed in _layout) – use for footer padding so CTA stays above tab bar */
export const TAB_BAR_HEIGHT = 60;

/**
 * Returns breakpoint name for current width.
 * xs: width < 360, sm: < 480, md: < 768, lg: >= 768
 */
export function getBreakpoint(width: number): BreakpointKey {
  if (width < Breakpoints.xs) return 'xs';
  if (width < Breakpoints.sm) return 'sm';
  if (width < Breakpoints.md) return 'md';
  return 'lg';
}

/**
 * Tablet/desktop cash register: cart column beside the product grid.
 * Requires both a wide and a tall window so phone landscape stays stacked.
 */
export function isPosSplitLayout(width: number, height: number = Number.POSITIVE_INFINITY): boolean {
  return width >= Breakpoints.lg && height >= POS_SPLIT_MIN_HEIGHT;
}

/** Max height for the tables pane inside the split cart column. */
export function posSplitTablesPaneMaxHeight(tableCount: number): number {
  return tableCount > 10 ? POS_SPLIT_TABLES_STRIP_PANE_MAX_HEIGHT : POS_SPLIT_TABLES_PANE_MAX_HEIGHT;
}

/** Responsive padding (8px base): smaller on xs/sm so content doesn’t cramp */
export function getContentPaddingHorizontal(width: number): number {
  const key = getBreakpoint(width);
  if (key === 'xs') return 8;
  if (key === 'sm') return 12;
  return 16;
}
