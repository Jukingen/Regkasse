import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

import InvoicesScreen from '../app/(screens)/invoices';
import { NotificationProvider } from '../contexts/NotificationContext';
import { changeLanguage } from '../i18n';

const mockGetPosInvoices = jest.fn<(page: number, size: number) => Promise<unknown[]>>();

jest.mock('expo-router', () => {
  const { useEffect } = jest.requireActual<typeof import('react')>('react');
  return {
    useFocusEffect: (callback: () => void | (() => void)) => {
      useEffect(callback, [callback]);
    },
  };
});

jest.mock('../services/api/invoiceService', () => ({
  getPosInvoices: (page: number, size: number) => mockGetPosInvoices(page, size),
  getPosInvoiceDetail: jest.fn(),
}));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

describe('InvoicesScreen loading state', () => {
  beforeEach(async () => {
    mockGetPosInvoices.mockReset();
    await changeLanguage('de');
  });

  it('shows skeleton rows with the German loading text and the title while invoices load', async () => {
    mockGetPosInvoices.mockReturnValue(new Promise(() => undefined));

    await render(
      <NotificationProvider>
        <InvoicesScreen />
      </NotificationProvider>
    );

    expect(await screen.findByTestId('pos-invoices-skeleton')).toBeTruthy();
    expect(screen.getByText('Rechnungen werden geladen...')).toBeTruthy();
    expect(screen.getByText('Rechnungen')).toBeTruthy();
  });

  it('removes the skeleton once the invoices have loaded', async () => {
    mockGetPosInvoices.mockResolvedValue([]);

    await render(
      <NotificationProvider>
        <InvoicesScreen />
      </NotificationProvider>
    );

    await waitFor(() => {
      expect(screen.queryByTestId('pos-invoices-skeleton')).toBeNull();
    });
    expect(screen.queryByText('Rechnungen werden geladen...')).toBeNull();
  });
});
