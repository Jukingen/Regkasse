import { readFileSync } from 'node:fs';
import path from 'node:path';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { LoadTestUsersCleanupButton } from '@/features/users/components/LoadTestUsersCleanupButton';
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

function renderButton() {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <LoadTestUsersCleanupButton />
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('LoadTestUsersCleanupButton', () => {
  beforeEach(() => {
    perms.isSuperAdmin = true;
    antd.confirm.mockReset();
    antd.success.mockReset();
    antd.warning.mockReset();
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
    expect(screen.queryByRole('button', { name: /Load-Test-Benutzer bereinigen/ })).toBeNull();
    unmount();

    vi.stubEnv('NODE_ENV', 'development');
    perms.isSuperAdmin = false;
    renderButton();
    expect(screen.queryByRole('button', { name: /Load-Test-Benutzer bereinigen/ })).toBeNull();
  });

  it('shows preview counts and posts the confirmation phrase', async () => {
    vi.mocked(AXIOS_INSTANCE.get).mockResolvedValue({
      data: {
        total: 4,
        deletable: 2,
        skippedFiscal: 1,
        skippedCustomerLink: 1,
        skippedRestrict: 0,
        sample: [],
      },
    });
    vi.mocked(AXIOS_INSTANCE.post).mockResolvedValue({
      data: { deleted: 2, skippedFiscal: 1, skippedCustomerLink: 1, skippedRestrict: 0 },
    });

    renderButton();
    fireEvent.click(screen.getByRole('button', { name: /Load-Test-Benutzer bereinigen/ }));

    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(1));
    expect(AXIOS_INSTANCE.get).toHaveBeenCalledWith('/api/dev/cleanup/load-test-users');

    const dialog = antd.confirm.mock.calls[0][0] as {
      content: string;
      onOk: () => Promise<unknown>;
    };
    expect(dialog.content).toContain('Löschbar: 2');
    expect(dialog.content).toContain('Übersprungen (Fiskalspur): 1');
    expect(dialog.content).toContain('Übersprungen (Kundenverknüpfung): 1');
    expect(dialog.content).toContain('Übersprungen (Restrict): 0');
    expect(dialog.content).toContain('nicht gelöscht');

    await dialog.onOk();

    expect(AXIOS_INSTANCE.post).toHaveBeenCalledWith('/api/dev/cleanup/load-test-users', {
      confirmation: 'DELETE-LOAD-TEST-USERS',
    });
    await waitFor(() => expect(antd.success).toHaveBeenCalled());
    expect(antd.warning).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: /Dev: Test-Benutzer bereinigen/ })).toBeNull();
  });

  it('does not show a success toast when nothing was deleted', async () => {
    vi.mocked(AXIOS_INSTANCE.get).mockResolvedValue({
      data: {
        total: 1,
        deletable: 0,
        skippedFiscal: 0,
        skippedCustomerLink: 0,
        skippedRestrict: 1,
        sample: [],
      },
    });
    vi.mocked(AXIOS_INSTANCE.post).mockResolvedValue({
      data: { deleted: 0, skippedFiscal: 0, skippedCustomerLink: 0, skippedRestrict: 1 },
    });

    renderButton();
    fireEvent.click(screen.getByRole('button', { name: /Load-Test-Benutzer bereinigen/ }));
    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(1));
    const dialog = antd.confirm.mock.calls[0][0] as { onOk: () => Promise<unknown> };
    await dialog.onOk();

    await waitFor(() =>
      expect(antd.warning).toHaveBeenCalledWith(
        'Kein Load-Test-Benutzer gelöscht (0 Fiskalspur, 0 Kundenverknüpfung, 1 Restrict übersprungen).'
      )
    );
    expect(antd.success).not.toHaveBeenCalled();
  });

  it('keeps only the load-test user cleanup button on the users page', () => {
    const source = readFileSync(
      path.join(process.cwd(), 'src/features/users/components/UsersPageContent.tsx'),
      'utf8'
    );
    expect(source).toContain('href="/admin/dev-cleanup"');
    expect(source).not.toContain('<LoadTestUsersCleanupButton');
    expect(source).not.toContain('DevOrphanedUsersCleanupButton');
    expect(source).not.toContain('Dev: Test-Benutzer bereinigen');
  });
});
