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

/**
 * Height of the table band above the product grid on a wide cash register.
 * A short cart-column cap (128/168) clips the floor canvas; the band keeps about 38% of the window.
 */
export function posSplitTablesPaneMaxHeight(tableCount: number, windowHeight = 0): number {
  if (windowHeight >= POS_SPLIT_MIN_HEIGHT) {
    const share = Math.round(windowHeight * 0.38);
    return Math.min(440, Math.max(280, share));
  }
  return tableCount > 10 ? POS_SPLIT_TABLES_STRIP_PANE_MAX_HEIGHT : POS_SPLIT_TABLES_PANE_MAX_HEIGHT;
}

/** Narrow tablet band where the cart column should leave more room for the catalog. */
export const POS_NARROW_TABLET_MAX_WIDTH = 900;

/** Preferred cart column width on wide tablets / desktop. */
export const POS_SPLIT_CART_WIDTH = 380;

/** Preferred cart column width on narrow tablets (768–900). */
export const POS_SPLIT_CART_WIDTH_NARROW = 280;

/** Floor width for the split cart column. */
export const POS_SPLIT_CART_MIN_WIDTH = 280;

/**
 * Cart column sizing for the cash-register split.
 * Narrow tablets use a 280dp preferred width so the catalog keeps more space.
 */
export function posSplitCartColumnSize(windowWidth: number): {
  width: number;
  minWidth: number;
  maxWidth: `${number}%`;
} {
  const narrow =
    windowWidth >= Breakpoints.lg && windowWidth <= POS_NARROW_TABLET_MAX_WIDTH;
  return {
    width: narrow ? POS_SPLIT_CART_WIDTH_NARROW : POS_SPLIT_CART_WIDTH,
    minWidth: POS_SPLIT_CART_MIN_WIDTH,
    maxWidth: '40%',
  };
}

/** Responsive padding (8px base): smaller on xs/sm so content doesn’t cramp */
export function getContentPaddingHorizontal(width: number): number {
  const key = getBreakpoint(width);
  if (key === 'xs') return 8;
  if (key === 'sm') return 12;
  return 16;
}
