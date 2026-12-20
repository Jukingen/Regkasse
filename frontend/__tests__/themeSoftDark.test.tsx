import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import PaymentHistoryScreen from '../app/(screens)/PaymentHistoryScreen';
import { SoftColorsDark, SoftColorsLight } from '../constants/SoftTheme';
import { changeLanguage } from '../i18n';

const appearance = { isDark: true };

jest.mock('../contexts/ThemeContext', () => ({
  useTheme: () => ({
    isDark: appearance.isDark,
    themeMode: appearance.isDark ? 'dark' : 'light',
    setThemeMode: () => undefined,
    theme: {},
  }),
}));

jest.mock('expo-router', () => {
  const { useEffect } = jest.requireActual<typeof import('react')>('react');
  return {
    useRouter: () => ({ back: jest.fn(), push: jest.fn() }),
    useFocusEffect: (callback: () => void | (() => void)) => {
      useEffect(callback, [callback]);
    },
  };
});

jest.mock('../contexts/PosRegisterReadinessContext', () => ({
  usePosRegisterReadiness: () => ({
    data: { effectiveRegisterId: '3f2b8c1e-6d4a-4f7e-9b0a-1c2d3e4f5a6b' },
    loading: false,
    refresh: jest.fn(),
  }),
}));

jest.mock('../contexts/PosStatusOverviewContext', () => ({
  usePosStatusOverview: () => ({ cashRegister: null }),
}));

jest.mock('../hooks/usePaymentHistory', () => ({
  usePaymentHistory: () => ({
    payments: [],
    isLoading: true,
    isRefetching: false,
    error: null,
    refresh: jest.fn(async () => undefined),
  }),
  usePaymentHistoryLabels: () => ({ resolveLabel: (key: string) => key }),
  useStorno: () => ({ mutate: jest.fn(), isLoading: false }),
  useRefund: () => ({ mutate: jest.fn(), isLoading: false }),
}));

jest.mock('../services/receiptPrinter', () => ({ receiptPrinter: {} }));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

function rootBackground(view: { toJSON: () => unknown }): string | undefined {
  const tree = view.toJSON() as { props?: { style?: unknown } } | unknown[] | null;
  if (!tree || Array.isArray(tree)) return undefined;
  const flat = StyleSheet.flatten(
    tree.props?.style as Parameters<typeof StyleSheet.flatten>[0]
  ) as { backgroundColor?: string } | undefined;
  return flat?.backgroundColor;
}

describe('POS SoftTheme dark appearance', () => {
  beforeEach(async () => {
    appearance.isDark = true;
    await changeLanguage('de');
  });

  it('paints PaymentHistoryScreen with SoftColorsDark when isDark is true', async () => {
    const view = await render(<PaymentHistoryScreen />);
    expect(rootBackground(view)).toBe(SoftColorsDark.bgPrimary);
  });

  it('paints PaymentHistoryScreen with SoftColorsLight when isDark is false', async () => {
    appearance.isDark = false;
    const view = await render(<PaymentHistoryScreen />);
    expect(rootBackground(view)).toBe(SoftColorsLight.bgPrimary);
  });
});
