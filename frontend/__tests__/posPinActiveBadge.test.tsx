import { describe, expect, it } from '@jest/globals';
import { act, render, screen } from '@testing-library/react-native';
import React from 'react';

import { PosPinActiveBadge } from '../components/PosPinActiveBadge';
import { changeLanguage } from '../i18n';
import {
  clearPosPinSession,
  setPosPinSession,
} from '../services/posPin/posPinSession';

describe('PosPinActiveBadge', () => {
  it('shows PIN aktiv with countdown and hides after expiry', async () => {
    await changeLanguage('de');
    jest.useFakeTimers();
    const expires = new Date(Date.now() + 105_000);
    setPosPinSession('token', expires);

    await render(<PosPinActiveBadge />);
    expect(screen.getByTestId('pos-pin-active-badge')).toBeTruthy();
    expect(screen.getByText(/PIN aktiv/)).toBeTruthy();

    await act(async () => {
      jest.advanceTimersByTime(1000);
    });
    expect(screen.getByText(/PIN aktiv \(1:4/)).toBeTruthy();

    await act(async () => {
      jest.advanceTimersByTime(110_000);
    });
    expect(screen.queryByTestId('pos-pin-active-badge')).toBeNull();

    clearPosPinSession();
    jest.useRealTimers();
  });
});
