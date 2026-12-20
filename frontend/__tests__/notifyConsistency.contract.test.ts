import { describe, expect, it } from '@jest/globals';
import fs from 'fs';
import path from 'path';

const frontendRoot = path.join(__dirname, '..');

function readSource(relativePath: string): string {
  return fs.readFileSync(path.join(frontendRoot, relativePath), 'utf8');
}

describe('POS notification consistency', () => {
  it('settings info and sync messages use useNotify instead of Alert.alert', () => {
    const source = readSource('app/(tabs)/settings.tsx');
    expect(source).toContain('useNotify');
    expect(source).toContain('notify.warning');
    expect(source).toContain('notify.success');
    expect(source).not.toContain('Alert.alert');
  });

  it('keeps destructive confirmations on Alert.alert', () => {
    const favorites = readSource('components/FavoritesBar.tsx');
    expect(favorites).toContain("Alert.alert('Aus Favoriten entfernen?'");
    expect(favorites).toContain("text: 'Entfernen'");

    const offlineQueue = readSource('app/(screens)/offline-queue.tsx');
    expect(offlineQueue).toContain('Alert.alert(');
    expect(offlineQueue).toContain('deleteConfirmTitle');
    expect(offlineQueue).toContain("style: 'destructive'");

    const paymentModal = readSource('components/PaymentModal.tsx');
    expect(paymentModal).toContain('largeCashTitle');
    expect(paymentModal).toContain('Alert.alert(');
    expect(paymentModal).toContain('Zeitabweichung');
  });
});
