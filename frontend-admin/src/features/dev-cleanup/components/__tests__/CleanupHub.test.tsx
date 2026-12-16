import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { CleanupHub } from '@/features/dev-cleanup/components/CleanupHub';
import { I18nProvider } from '@/i18n';
import { AXIOS_INSTANCE } from '@/lib/axios';

const perms = vi.hoisted(() => ({ isSuperAdmin: true }));
const antd = vi.hoisted(() => ({
  confirm: vi.fn(),
  success: vi.fn(),
  warning: vi.fn(),
  error: vi.fn(),
}));

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({ isSuperAdmin: perms.isSuperAdmin }),
}));

vi.mock('@/hooks/useAntdApp', () => ({
  useAntdApp: () => ({
    message: { success: antd.success, warning: antd.warning, error: antd.error },
    modal: { confirm: antd.confirm },
  }),
}));

vi.mock('@/lib/axios', () => ({
  AXIOS_INSTANCE: {
    get: vi.fn(),
    post: vi.fn(),
  },
}));

vi.mock('@/features/auth/services/devTenant', () => ({
  isDevelopment: () => true,
}));

function renderHub() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <CleanupHub />
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('CleanupHub', () => {
  beforeEach(() => {
    perms.isSuperAdmin = true;
    antd.confirm.mockReset();
    antd.success.mockReset();
    antd.warning.mockReset();
    antd.error.mockReset();
    vi.mocked(AXIOS_INSTANCE.get).mockReset();
    vi.mocked(AXIOS_INSTANCE.post).mockReset();
  });

  it('renders four cleanup cards and keeps delete disabled until preview', () => {
    renderHub();
    expect(screen.getByText('Load-Test-Benutzer')).toBeInTheDocument();
    expect(screen.getByText('Load-Test-Kassen')).toBeInTheDocument();
    expect(screen.getByText('Verwaiste TSE-Geräte')).toBeInTheDocument();
    expect(screen.getByText('Load-Test-Mandanten')).toBeInTheDocument();
    const deletes = screen.getAllByRole('button', { name: 'Löschen' });
    expect(deletes).toHaveLength(4);
    for (const button of deletes) {
      expect(button).toBeDisabled();
    }
  });

  it('previews and deletes load-test users and tenants on the matching endpoints', async () => {
    vi.mocked(AXIOS_INSTANCE.get).mockImplementation(async (url: string) => {
      if (url === '/api/dev/cleanup/load-test-users') {
        return { data: { total: 2, deletable: 1, skippedFiscal: 1, skippedCustomerLink: 0, skippedRestrict: 0, sample: [] } };
      }
      if (url === '/api/dev/cleanup/load-test-tenants') {
        return { data: { totalTenants: 3, registers: 4, users: 5, sample: [] } };
      }
      return { data: {} };
    });
    vi.mocked(AXIOS_INSTANCE.post).mockImplementation(async (url: string) => {
      if (url === '/api/dev/cleanup/load-test-users') {
        return { data: { deleted: 1, skippedFiscal: 1, skippedCustomerLink: 0, skippedRestrict: 0 } };
      }
      return { data: { deletedTenants: 3, deletedUsers: 5, deletedRegisters: 4, skippedSharedUsers: 0 } };
    });

    renderHub();
    const previews = screen.getAllByRole('button', { name: 'Vorschau' });
    fireEvent.click(previews[0]);
    await waitFor(() => expect(screen.getByText('deletable: 1')).toBeInTheDocument());
    expect(AXIOS_INSTANCE.get).toHaveBeenCalledWith('/api/dev/cleanup/load-test-users');

    const userDelete = await screen.findByTestId('cleanup-delete-users');
    await waitFor(() => expect(userDelete).toBeEnabled());
    fireEvent.click(userDelete);
    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(1));
    const userDialog = antd.confirm.mock.calls[0][0] as { onOk: () => Promise<unknown> };
    await userDialog.onOk();
    expect(AXIOS_INSTANCE.post).toHaveBeenCalledWith('/api/dev/cleanup/load-test-users', {
      confirmation: 'DELETE-LOAD-TEST-USERS',
    });

    fireEvent.click(previews[3]);
    await waitFor(() => expect(screen.getByText('totalTenants: 3')).toBeInTheDocument());
    expect(AXIOS_INSTANCE.get).toHaveBeenCalledWith('/api/dev/cleanup/load-test-tenants');
    const tenantDelete = await screen.findByTestId('cleanup-delete-tenants');
    await waitFor(() => expect(tenantDelete).toBeEnabled());
    fireEvent.click(tenantDelete);
    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(2));
    const tenantDialog = antd.confirm.mock.calls[1][0] as { onOk: () => Promise<unknown> };
    await tenantDialog.onOk();
    expect(AXIOS_INSTANCE.post).toHaveBeenCalledWith('/api/dev/cleanup/load-test-tenants', {
      confirmation: 'DELETE-LOAD-TEST-TENANTS',
    });
  });
});
