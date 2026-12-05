import { describe, expect, it } from '@jest/globals';

import { paymentKeyboardAvoidingBehavior } from '../utils/paymentKeyboard';

describe('paymentKeyboardAvoidingBehavior', () => {
  it('pads on iOS so the cash field stays above the keyboard', () => {
    expect(paymentKeyboardAvoidingBehavior('ios')).toBe('padding');
  });

  it('uses height on Android', () => {
    expect(paymentKeyboardAvoidingBehavior('android')).toBe('height');
  });

  it('skips KeyboardAvoidingView behavior on web', () => {
    expect(paymentKeyboardAvoidingBehavior('web')).toBeUndefined();
  });
});
