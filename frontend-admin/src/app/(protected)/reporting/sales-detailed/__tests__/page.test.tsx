import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from 'antd';
import React from 'react';
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

import SalesDetailedPage from '@/app/(protected)/reporting/sales-detailed/page';
import { I18nProvider } from '@/i18n';

const { getReport, downloadSales, downloadAccounting, successKey, flags } = vi.hoisted(() => ({
  getReport: vi.fn(),
  downloadSales: vi.fn(),
  downloadAccounting: vi.fn(),
  successKey: vi.fn(),
  flags: { allowAccounting: true },
}));

vi.mock('@/features/reporting/api/salesDetailed', () => ({
  salesDetailedQueryKey: ['sales-detailed'],
  getSalesDetailedReport: (...args: unknown[]) => getReport(...args),
  downloadSalesDetailedExport: (...args: unknown[]) => downloadSales(...args),
  downloadAccountingExport: (...args: unknown[]) => downloadAccounting(...args),
}));

vi.mock('@/hooks/useNotify', () => ({
  useNotify: () => ({ successKey, apiError: vi.fn() }),
}));

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({
    hasPermission: (permission: string) => permission !== 'report.export' || flags.allowAccounting,
  }),
}));

beforeAll(() => {
  class ResizeObserverMock {
    observe() {}
    unobserve() {}
    disconnect() {}
  }
  vi.stubGlobal('ResizeObserver', ResizeObserverMock);
  Object.defineProperty(window, 'matchMedia', {
    writable: true,
    value: vi.fn().mockImplementation((query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addListener: vi.fn(),
      removeListener: vi.fn(),
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  });
  vi.stubGlobal('URL', {
    createObjectURL: () => 'blob:sales-detailed',
    revokeObjectURL: () => undefined,
  });
});

const report = {
  fromUtc: '2026-06-01T00:00:00.000Z',
  toUtc: '2026-06-16T00:00:00.000Z',
  groupBy: 'product' as const,
  rows: [{ name: 'Baguette', quantity: 10, gross: 75, net: 62.5, vat: 12.5, vatRate: 20 }],
  totals: { receiptCount: 1, quantity: 10, gross: 75, net: 62.5, vat: 12.5 },
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <App>
          <SalesDetailedPage />
        </App>
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('Sales detailed report page', () => {
  beforeEach(() => {
    flags.allowAccounting = true;
    getReport.mockReset();
    downloadSales.mockReset();
    downloadAccounting.mockReset();
    successKey.mockReset();
    getReport.mockResolvedValue(report);
    downloadSales.mockResolvedValue(new Blob(['csv']));
    downloadAccounting.mockResolvedValue(new Blob(['csv']));
  });

  it('shows the product row and downloads a CSV from the export menu', async () => {
    const user = userEvent.setup();
    renderPage();

    expect(await screen.findByText('Baguette')).toBeInTheDocument();
    expect(screen.getByText('Gesamt')).toBeInTheDocument();
    expect(screen.getByText('20 %')).toBeInTheDocument();

    await user.click(screen.getByTestId('sales-export-button'));
    await user.click(await screen.findByRole('menuitem', { name: 'CSV' }));

    await waitFor(() => {
      expect(downloadSales).toHaveBeenCalledWith(expect.objectContaining({ format: 'csv', groupBy: 'product' }));
    });
    expect(successKey).toHaveBeenCalledWith('reporting.salesDetailed.exportSuccess');
  });

  it('downloads an XLSX booking file when the user can export reports', async () => {
    const user = userEvent.setup();
    renderPage();
    expect(await screen.findByText('Baguette')).toBeInTheDocument();

    await user.click(screen.getByTestId('accounting-export-button'));
    await user.click(await screen.findByRole('menuitem', { name: 'XLSX' }));

    await waitFor(() => {
      expect(downloadAccounting).toHaveBeenCalledWith(expect.objectContaining({ format: 'xlsx' }));
    });
    expect(successKey).toHaveBeenCalledWith('reporting.salesDetailed.accountingExportSuccess');
  });

  it('hides the accounting export without report.export', async () => {
    flags.allowAccounting = false;
    renderPage();
    expect(await screen.findByText('Baguette')).toBeInTheDocument();
    expect(screen.queryByTestId('accounting-export-button')).not.toBeInTheDocument();
    expect(screen.getByText(/report\.export/)).toBeInTheDocument();
  });
});
