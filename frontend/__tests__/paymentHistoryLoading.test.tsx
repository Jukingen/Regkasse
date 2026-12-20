import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';

import PaymentHistoryScreen from '../app/(screens)/PaymentHistoryScreen';
import { ThemeProvider } from '../contexts/ThemeContext';
import { changeLanguage } from '../i18n';

const mockHistory = {
  payments: [] as unknown[],
  isLoading: true,
  isRefetching: false,
  error: null as string | null,
  refresh: jest.fn(async () => undefined),
};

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
  usePaymentHistory: () => mockHistory,
  usePaymentHistoryLabels: () => ({ resolveLabel: (key: string) => key }),
  useStorno: () => ({ mutate: jest.fn(), isLoading: false }),
  useRefund: () => ({ mutate: jest.fn(), isLoading: false }),
}));

jest.mock('../services/receiptPrinter', () => ({ receiptPrinter: {} }));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

describe('PaymentHistoryScreen loading state', () => {
  beforeEach(async () => {
    mockHistory.payments = [];
    mockHistory.isLoading = true;
    await changeLanguage('de');
  });

  it('shows skeleton rows with German loading text while the first page loads', async () => {
    await render(
      <ThemeProvider>
        <PaymentHistoryScreen />
      </ThemeProvider>
    );

    expect(await screen.findByTestId('pos-payment-history-skeleton')).toBeTruthy();
    expect(screen.getByText('Wird geladen…')).toBeTruthy();
  });

  it('drops the skeleton once the first page has loaded', async () => {
    mockHistory.isLoading = false;

    await render(
      <ThemeProvider>
        <PaymentHistoryScreen />
      </ThemeProvider>
    );

    expect(screen.queryByTestId('pos-payment-history-skeleton')).toBeNull();
    expect(screen.queryByText('Wird geladen…')).toBeNull();
  });
});
