import { describe, expect, it } from '@jest/globals';

import {
  isPosPhoneWidth,
  paymentModalPresentation,
  posTwoColumnCount,
} from '../utils/posResponsiveLayout';

describe('posResponsiveLayout', () => {
  it('treats widths below 768 as phone', () => {
    expect(isPosPhoneWidth(390)).toBe(true);
    expect(isPosPhoneWidth(767)).toBe(true);
    expect(isPosPhoneWidth(768)).toBe(false);
  });

  it('uses a full-screen payment sheet on phone and a modal on tablet', () => {
    expect(paymentModalPresentation(390)).toBe('fullscreen');
    expect(paymentModalPresentation(768)).toBe('modal');
  });

  it('uses one list column on phone and two on tablet', () => {
    expect(posTwoColumnCount(414)).toBe(1);
    expect(posTwoColumnCount(1024)).toBe(2);
  });
});
