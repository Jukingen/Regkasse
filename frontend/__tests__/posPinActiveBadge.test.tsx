import { describe, expect, it, jest } from '@jest/globals';
import { act, render, screen } from '@testing-library/react-native';
import React from 'react';

import { PosPinActiveBadge } from '../components/PosPinActiveBadge';
import { PosPinActiveRibbon } from '../components/PosPinActiveRibbon';
import { PosPinProvider } from '../contexts/PosPinContext';
import { changeLanguage } from '../i18n';
import {
  clearPosPinSession,
  setPosPinSession,
} from '../services/posPin/posPinSession';

const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE: 'EnablePinOverride',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({ isAuthenticated: true }),
}));

jest.mock('../contexts/ThemeContext', () => ({
  useTheme: () => ({
    isDark: false,
    themeMode: 'light',
    setThemeMode: () => undefined,
    theme: {},
  }),
}));

jest.mock('../services/api/posPinService', () => ({
  fetchPosPinConfig: jest.fn(() => Promise.resolve({ requiredActions: [] })),
  fetchPosPinStatus: jest.fn(),
  verifyPosPin: jest.fn(),
}));

describe('PosPinActiveBadge', () => {
  it('shows PIN aktiv with countdown and hides after expiry', async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReturnValue(true);
    jest.useFakeTimers();
    const expires = new Date(Date.now() + 105_000);
    setPosPinSession('token', expires);

    await render(
      <PosPinProvider>
        <PosPinActiveBadge />
      </PosPinProvider>
    );
    expect(screen.getByTestId('pos-pin-active-badge')).toBeTruthy();
    expect(screen.getByText('PIN aktiv')).toBeTruthy();
    expect(screen.getByTestId('pos-pin-active-countdown')).toHaveTextContent(/1:4[45]/);

    await act(async () => {
      jest.advanceTimersByTime(1000);
    });
    expect(screen.getByTestId('pos-pin-active-countdown')).toHaveTextContent(/1:4/);

    await act(async () => {
      jest.advanceTimersByTime(110_000);
    });
    expect(screen.queryByTestId('pos-pin-active-badge')).toBeNull();

    clearPosPinSession();
    jest.useRealTimers();
  });

  it('hides the badge when EnablePinOverride is false', async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReturnValue(false);
    setPosPinSession('token', new Date(Date.now() + 60_000));
    await render(
      <PosPinProvider>
        <PosPinActiveBadge />
      </PosPinProvider>
    );
    expect(screen.queryByTestId('pos-pin-active-badge')).toBeNull();
    clearPosPinSession();
  });
});

describe('PosPinActiveRibbon', () => {
  it('renders while the PIN override is active and disappears on expiry', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    jest.useFakeTimers();
    const expires = new Date(Date.now() + 5_000);
    setPosPinSession('token', expires);

    await render(
      <PosPinProvider>
        <PosPinActiveRibbon />
      </PosPinProvider>
    );
    expect(
      screen.getByTestId('pos-pin-active-ribbon', { includeHiddenElements: true })
    ).toBeTruthy();

    await act(async () => {
      jest.advanceTimersByTime(6_000);
    });
    expect(
      screen.queryByTestId('pos-pin-active-ribbon', { includeHiddenElements: true })
    ).toBeNull();

    clearPosPinSession();
    jest.useRealTimers();
  });

  it('hides the ribbon when EnablePinOverride is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    setPosPinSession('token', new Date(Date.now() + 60_000));
    await render(
      <PosPinProvider>
        <PosPinActiveRibbon />
      </PosPinProvider>
    );
    expect(
      screen.queryByTestId('pos-pin-active-ribbon', { includeHiddenElements: true })
    ).toBeNull();
    clearPosPinSession();
  });
});
