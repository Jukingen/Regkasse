import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen } from '@testing-library/react';
import { App } from 'antd';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { I18nProvider } from '@/i18n';

import AdminCashRegistersPage from '../page';

const nav = vi.hoisted(() => ({ search: '' }));
const listSpy = vi.hoisted(() => vi.fn());

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    push: vi.fn(),
    replace: vi.fn(),
    prefetch: vi.fn(),
  }),
  usePathname: () => '/admin/cash-registers',
  useSearchParams: () => new URLSearchParams(nav.search),
  useParams: () => ({}),
}));

vi.mock('@/hooks/useAntdApp', () => ({
  useAntdApp: () => ({
    message: { success: vi.fn(), error: vi.fn(), warning: vi.fn(), info: vi.fn() },
    modal: { confirm: vi.fn() },
    notification: {},
  }),
}));

vi.mock('@/features/auth/hooks/useAuth', () => ({
  useAuth: () => ({
    user: { id: 'super-1', role: 'SuperAdmin', tenantId: 'other-tenant', permissions: [] },
  }),
}));

vi.mock('@/features/tenancy/hooks/useTenantList', () => ({
  useTenantList: () => ({
    tenants: [{ id: 'dev-tenant', name: 'Development', slug: 'dev', isActive: true }],
    isLoading: false,
  }),
}));

vi.mock('@/features/cash-registers/hooks/useAdminCashRegisterList', () => ({
  useAdminCashRegisterList: (options: unknown) => {
    listSpy(options);
    return {
      registers: [
        {
          id: 'ops',
          registerNumber: 'KASSE-002',
          location: 'Hauptkasse',
          status: 1,
          tenantId: 'dev-tenant',
        },
        {
          id: 'lt',
          registerNumber: 'LT-001',
          location: 'Load test',
          status: 1,
          tenantId: 'dev-tenant',
        },
        {
          id: 'k6',
          registerNumber: 'K6-01',
          location: 'Load test',
          status: 1,
          tenantId: 'dev-tenant',
        },
      ],
      totalCount: 3,
      isLoading: false,
      isFetching: false,
      error: null,
      refetch: vi.fn(),
    };
  },
}));

vi.mock('@/features/cash-registers/hooks/useCashRegisterActionHandler', () => ({
  useCashRegisterActionHandler: () => vi.fn(),
}));

vi.mock('@/features/cash-registers/api/cashRegisters', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/features/cash-registers/api/cashRegisters')>();
  return {
    ...actual,
    getCashRegisterCapabilities: vi.fn().mockResolvedValue({
      allowHardDelete: false,
      decommissionViaSchlussbeleg: true,
    }),
  };
});

vi.mock('@/features/cash-registers/components/CashRegisterOpenRequestsPanel', () => ({
  CashRegisterOpenRequestsPanel: () => null,
}));

vi.mock('@/features/cash-registers/components/CashRegisterShiftRksvGuide', () => ({
  CashRegisterShiftRksvGuide: () => null,
}));

vi.mock('@/features/cash-registers/components/CashRegisterTable', () => ({
  CashRegisterTable: ({
    registers,
  }: {
    registers: Array<{ id?: string; registerNumber?: string }>;
  }) => (
    <ul data-testid="register-list">
      {registers.map((row) => (
        <li key={row.id}>{row.registerNumber}</li>
      ))}
    </ul>
  ),
}));

vi.mock('@/features/cash-registers/components/CashRegisterGrid', () => ({
  CashRegisterGrid: () => null,
}));

function renderPage() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <I18nProvider>
        <App>
          <AdminCashRegistersPage />
        </App>
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('AdminCashRegistersPage tenant filter', () => {
  beforeEach(() => {
    listSpy.mockClear();
    nav.search = 'tenantId=dev-tenant';
  });

  it('reads tenantId from the URL and hides load-test registers', async () => {
    renderPage();

    expect(await screen.findByText('KASSE-002')).toBeInTheDocument();
    expect(screen.queryByText('LT-001')).not.toBeInTheDocument();
    expect(screen.queryByText('K6-01')).not.toBeInTheDocument();
    expect(listSpy).toHaveBeenCalledWith(
      expect.objectContaining({
        tenantId: 'dev-tenant',
        excludeLoadTest: true,
        page: 1,
      })
    );
    expect(screen.getAllByText('Development (dev)').length).toBeGreaterThan(0);
  });

  it('shows load-test registers when the toggle is on', async () => {
    renderPage();
    expect(await screen.findByText('KASSE-002')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('switch', { name: 'Lasttest-Kassen anzeigen' }));

    expect(screen.getByText('LT-001')).toBeInTheDocument();
    expect(screen.getByText('K6-01')).toBeInTheDocument();
    expect(listSpy).toHaveBeenLastCalledWith(
      expect.objectContaining({
        tenantId: 'dev-tenant',
        excludeLoadTest: false,
      })
    );
  });
});
