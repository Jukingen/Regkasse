import { describe, expect, it } from '@jest/globals';
import fs from 'node:fs';
import path from 'node:path';

const FRONTEND_ROOT = path.join(__dirname, '..');

function readSource(relativePath: string): string {
  return fs.readFileSync(path.join(FRONTEND_ROOT, relativePath), 'utf8');
}

describe('POS mobile compatibility contract', () => {
  it('keeps settings on KeyboardAvoidingView for the license-transfer field', () => {
    const source = readSource('app/(tabs)/settings.tsx');
    expect(source).toContain('KeyboardAvoidingView');
    expect(source).toContain("Platform.OS === 'ios' ? 'padding'");
    expect(source).toContain('keyboardShouldPersistTaps="handled"');
  });

  it('keeps login keyboard avoidance off the web height path', () => {
    const source = readSource('app/(auth)/login.tsx');
    expect(source).toContain('paymentKeyboardAvoidingBehavior');
    expect(source).toContain('KeyboardAvoidingView');
  });

  it('gives the cash-register barcode scan button the 44dp floor', () => {
    const source = readSource('components/ProductBarcodeScan.tsx');
    expect(source).toContain('minHeight: SoftPosUi.touchTargetMin');
  });

  it('pads the barcode scanner with safe-area insets and 44dp controls', () => {
    const source = readSource('components/BarcodeScannerModal.tsx');
    expect(source).toContain('useSafeAreaInsets');
    expect(source).toContain('minHeight: SoftPosUi.touchTargetMin');
  });

  it('wraps manual sale entry so the iOS keyboard does not cover the paper-receipt fields', () => {
    const source = readSource('components/ManualSaleForm.tsx');
    expect(source).toContain('KeyboardAvoidingView');
    expect(source).toContain('paymentKeyboardAvoidingBehavior');
  });

  it('keeps the POS PIN modal on KeyboardAvoidingView with 44dp targets', () => {
    const source = readSource('components/PosPinModal.tsx');
    expect(source).toContain('KeyboardAvoidingView');
    expect(source).toContain('paymentKeyboardAvoidingBehavior');
    expect(source).toContain('minHeight: 44');
    expect(source).toContain('clearInterval');
  });
});
