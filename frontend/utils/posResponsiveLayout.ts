import { Breakpoints } from '../constants/breakpoints';

/** Phone layouts stay below the tablet split used by TableSelector. */
export function isPosPhoneWidth(width: number): boolean {
  return width < Breakpoints.md;
}

export function isPosTabletWidth(width: number): boolean {
  return width >= Breakpoints.md;
}

/** Receipt list and settings: one column on phone, two on tablet. */
export function posTwoColumnCount(width: number): 1 | 2 {
  return isPosTabletWidth(width) ? 2 : 1;
}

export type PaymentModalPresentation = 'fullscreen' | 'modal';

export function paymentModalPresentation(width: number): PaymentModalPresentation {
  return isPosPhoneWidth(width) ? 'fullscreen' : 'modal';
}
