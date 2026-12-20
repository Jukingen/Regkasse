import { afterEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';
import { Pressable, Text } from 'react-native';

import { NotificationProvider, useNotify } from '../contexts/NotificationContext';

function NotifyProbe() {
  const notify = useNotify();
  return (
    <Pressable
      accessibilityRole="button"
      accessibilityLabel="Toast zeigen"
      onPress={() => {
        notify.success('Zahlung gespeichert');
      }}>
      <Text>Toast zeigen</Text>
    </Pressable>
  );
}

describe('useNotify', () => {
  afterEach(() => {
    jest.useRealTimers();
  });

  it('shows a toast with the unified notification host', async () => {
    jest.useFakeTimers();
    await render(
      <NotificationProvider>
        <NotifyProbe />
      </NotificationProvider>
    );

    fireEvent.press(screen.getByLabelText('Toast zeigen'));
    expect(await screen.findByLabelText('Zahlung gespeichert')).toBeTruthy();
  });
});
