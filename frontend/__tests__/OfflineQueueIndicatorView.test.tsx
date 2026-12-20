import { describe, expect, it } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';

import { OfflineQueueIndicatorView } from '../components/OfflineQueueIndicatorView';
import { changeLanguage } from '../i18n';
import { resolveOfflineQueueDot } from '../utils/offlineQueueIndicator';

describe('OfflineQueueIndicatorView', () => {
  it('shows a green dot when online', async () => {
    await changeLanguage('de');
    const color = resolveOfflineQueueDot({
      isOnline: true,
      pendingCount: 0,
      failedCount: 0,
      isSyncing: false,
    });
    await render(
      <OfflineQueueIndicatorView
        color={color}
        count={0}
        accessibilityLabel="Online"
        onPress={() => undefined}
      />
    );
    expect(color).toBe('green');
    expect(screen.getByTestId('offline-queue-dot-green')).toBeTruthy();
    expect(screen.getByLabelText('Online')).toBeTruthy();
  });

  it('shows a yellow dot when offline and the queue is empty', async () => {
    const color = resolveOfflineQueueDot({
      isOnline: false,
      pendingCount: 0,
      failedCount: 0,
      isSyncing: false,
    });
    await render(
      <OfflineQueueIndicatorView
        color={color}
        count={0}
        accessibilityLabel="Offline, Warteschlange leer"
        onPress={() => undefined}
      />
    );
    expect(color).toBe('yellow');
    expect(screen.getByTestId('offline-queue-dot-yellow')).toBeTruthy();
  });

  it('shows a red dot when offline and the queue has pending items', async () => {
    const color = resolveOfflineQueueDot({
      isOnline: false,
      pendingCount: 4,
      failedCount: 0,
      isSyncing: false,
    });
    await render(
      <OfflineQueueIndicatorView
        color={color}
        count={4}
        accessibilityLabel="Offline, 4 Einträge in der Warteschlange"
        onPress={() => undefined}
      />
    );
    expect(color).toBe('red');
    expect(screen.getByTestId('offline-queue-dot-red')).toBeTruthy();
    expect(screen.getByText('4')).toBeTruthy();
  });
});
