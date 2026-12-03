import type { CartPosition } from '../contexts/VerticalProfileContext';

/** Tablet split row: cart column is first unless the tenant parks it on the right. */
export function posSplitDirection(cartPosition: CartPosition): 'row' | 'row-reverse' {
  return cartPosition === 'right' ? 'row-reverse' : 'row';
}

export function posSplitTestId(split: boolean, cartPosition: CartPosition): string {
  if (!split) return 'pos-stack-layout';
  return cartPosition === 'right' ? 'pos-split-layout-cart-right' : 'pos-split-layout';
}
