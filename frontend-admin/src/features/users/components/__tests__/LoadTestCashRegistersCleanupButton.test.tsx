import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { LoadTestCashRegistersCleanupButton } from '@/features/users/components/LoadTestCashRegistersCleanupButton';
import { I18nProvider } from '@/i18n';
import { AXIOS_INSTANCE } from '@/lib/axios';

const perms = vi.hoisted(() => ({ isSuperAdmin: true }));
const antd = vi.hoisted(() => ({
  confirm: vi.fn(),
  success: vi.fn(),
  error: vi.fn(),
}));

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({ isSuperAdmin: perms.isSuperAdmin }),
}));

vi.mock('@/hooks/useAntdApp', () => ({
  useAntdApp: () => ({
    message: { success: antd.success, error: antd.error },
    modal: { confirm: antd.confirm },
  }),
}));

vi.mock('@/lib/axios', () => ({
  AXIOS_INSTANCE: {
    get: vi.fn(),
    post: vi.fn(),
  },
}));

function renderButton() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <LoadTestCashRegistersCleanupButton />
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('LoadTestCashRegistersCleanupButton', () => {
  beforeEach(() => {
    perms.isSuperAdmin = true;
    antd.confirm.mockReset();
    antd.success.mockReset();
    antd.error.mockReset();
    vi.stubEnv('NODE_ENV', 'development');
    vi.mocked(AXIOS_INSTANCE.get).mockReset();
    vi.mocked(AXIOS_INSTANCE.post).mockReset();
  });

  afterEach(() => {
    vi.unstubAllEnvs();
  });

  it('stays hidden outside Development or without SuperAdmin', () => {
    vi.stubEnv('NODE_ENV', 'production');
    const { unmount } = renderButton();
    expect(screen.queryByRole('button', { name: /Load-Test-Kassen löschen/ })).toBeNull();
    unmount();

    vi.stubEnv('NODE_ENV', 'development');
    perms.isSuperAdmin = false;
    renderButton();
    expect(screen.queryByRole('button', { name: /Load-Test-Kassen löschen/ })).toBeNull();
  });

  it('shows preview counts and posts the confirmation phrase', async () => {
    vi.mocked(AXIOS_INSTANCE.get).mockResolvedValue({
      data: {
        totalRegisters: 250,
        totalDependentRows: 1200,
        sample: [],
      },
    });
    vi.mocked(AXIOS_INSTANCE.post).mockResolvedValue({
      data: { deletedRegisters: 250, deletedDependentRows: 1200 },
    });

    renderButton();
    fireEvent.click(screen.getByRole('button', { name: /Load-Test-Kassen löschen/ }));

    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(1));
    expect(AXIOS_INSTANCE.get).toHaveBeenCalledWith('/api/dev/cleanup/load-test-cash-registers');

    const dialog = antd.confirm.mock.calls[0][0] as {
      content: string;
      onOk: () => Promise<unknown>;
    };
    expect(dialog.content).toContain('250 Kassen, 1200 abhängige Zeilen werden gelöscht. Fortfahren?');

    await dialog.onOk();

    expect(AXIOS_INSTANCE.post).toHaveBeenCalledWith('/api/dev/cleanup/load-test-cash-registers', {
      confirmation: 'DELETE-LOAD-TEST-CASH-REGISTERS',
    });
    await waitFor(() =>
      expect(antd.success).toHaveBeenCalledWith('250 Kassen und 1200 abhängige Zeilen gelöscht.')
    );
  });
});
