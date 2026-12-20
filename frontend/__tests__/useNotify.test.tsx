import { afterEach, describe, expect, it, jest } from '@jest/globals';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';
import { Pressable, StyleSheet, Text } from 'react-native';

import { SoftColors } from '../constants/SoftTheme';
import {
  NOTIFY_TOAST_DURATION_MS,
  NotificationProvider,
  useNotify,
} from '../contexts/NotificationContext';

function NotifyProbe({
  kind,
  message,
  duration,
}: {
  kind: 'success' | 'error' | 'warning' | 'info';
  message: string;
  duration?: number;
}) {
  const notify = useNotify();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel="Toast zeigen"
      onPress={() => {
        notify[kind](message, duration);
      }}>
      <Text>Toast zeigen</Text>
    </Pressable>
  );
}

function flattenBackground(style: unknown): string | undefined {
  const flat = StyleSheet.flatten(style as never) as { backgroundColor?: string } | undefined;
  return flat?.backgroundColor;
}

describe('useNotify', () => {
  afterEach(() => {
    cleanup();
    jest.useRealTimers();
  });

  it('returns a stable fallback API when no provider is mounted', async () => {
    const identities: unknown[] = [];

    function IdentityProbe() {
      identities.push(useNotify());
      return <Text>probe</Text>;
    }

    const view = await render(<IdentityProbe />);
    await view.rerender(<IdentityProbe />);

    expect(identities.length).toBeGreaterThanOrEqual(2);
    expect(identities[0]).toBe(identities[1]);
  });

  it('shows a toast with the unified notification host', async () => {
    await render(
      <NotificationProvider>
        <NotifyProbe kind="success" message="Zahlung gespeichert" />
      </NotificationProvider>
    );

    fireEvent.press(screen.getByLabelText('Toast zeigen'));
    expect(await screen.findByLabelText('Zahlung gespeichert')).toBeTruthy();
  });

  it.each([
    ['success', SoftColors.success, 'Zahlung gespeichert'],
    ['error', SoftColors.error, 'Zahlung fehlgeschlagen'],
    ['warning', SoftColors.warning, 'Kasse geschlossen'],
    ['info', SoftColors.info, 'Hinweistext'],
  ] as const)('renders a %s toast with the matching SoftColors token', async (kind, color, message) => {
    await render(
      <NotificationProvider>
        <NotifyProbe kind={kind} message={message} />
      </NotificationProvider>
    );

    fireEvent.press(screen.getByLabelText('Toast zeigen'));
    const toast = await screen.findByTestId(`notify-toast-${kind}`);
    expect(flattenBackground(toast.props.style)).toBe(color);
  });

  it('uses the default 3500 ms duration and accepts a per-call override', async () => {
    expect(NOTIFY_TOAST_DURATION_MS).toBe(3500);

    function DurationProbe() {
      const notify = useNotify();
      return (
        <>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel="Standarddauer"
            onPress={() => {
              notify.success('Zahlung gespeichert');
            }}>
            <Text>Standarddauer</Text>
          </Pressable>
          <Pressable
            accessibilityRole="button"
            accessibilityLabel="Eigene Dauer"
            onPress={() => {
              notify.info('Hinweistext', 1200);
            }}>
            <Text>Eigene Dauer</Text>
          </Pressable>
        </>
      );
    }

    await render(
      <NotificationProvider>
        <DurationProbe />
      </NotificationProvider>
    );

    fireEvent.press(screen.getByLabelText('Eigene Dauer'));
    expect(await screen.findByTestId('notify-toast-info')).toBeTruthy();
    await waitFor(
      () => {
        expect(screen.queryByTestId('notify-toast-info')).toBeNull();
      },
      { timeout: 2000 }
    );

    fireEvent.press(screen.getByLabelText('Standarddauer'));
    expect(await screen.findByTestId('notify-toast-success')).toBeTruthy();
    await waitFor(
      () => {
        expect(screen.queryByTestId('notify-toast-success')).toBeNull();
      },
      { timeout: 4500 }
    );
  });
});
