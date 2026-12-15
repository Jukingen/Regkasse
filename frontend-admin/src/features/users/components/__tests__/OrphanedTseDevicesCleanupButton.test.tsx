import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { OrphanedTseDevicesCleanupButton } from '@/features/users/components/OrphanedTseDevicesCleanupButton';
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
        <OrphanedTseDevicesCleanupButton />
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('OrphanedTseDevicesCleanupButton', () => {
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
    expect(screen.queryByRole('button', { name: /Verwaiste TSE-Geräte löschen/ })).toBeNull();
    unmount();

    vi.stubEnv('NODE_ENV', 'development');
    perms.isSuperAdmin = false;
    renderButton();
    expect(screen.queryByRole('button', { name: /Verwaiste TSE-Geräte löschen/ })).toBeNull();
  });

  it('shows preview counts and posts the confirmation phrase', async () => {
    vi.mocked(AXIOS_INSTANCE.get).mockResolvedValue({
      data: {
        orphanedDevices: 250,
        orphanedHealthSamples: 47000,
        sample: [],
      },
    });
    vi.mocked(AXIOS_INSTANCE.post).mockResolvedValue({
      data: { deletedDevices: 250, deletedHealthSamples: 47000 },
    });

    renderButton();
    fireEvent.click(screen.getByRole('button', { name: /Verwaiste TSE-Geräte löschen/ }));

    await waitFor(() => expect(antd.confirm).toHaveBeenCalledTimes(1));
    expect(AXIOS_INSTANCE.get).toHaveBeenCalledWith('/api/dev/cleanup/orphaned-tse-devices');

    const dialog = antd.confirm.mock.calls[0][0] as {
      content: string;
      onOk: () => Promise<unknown>;
    };
    expect(dialog.content).toContain(
      '250 TSE-Geräte und 47000 Health-Samples werden gelöscht. Fortfahren?'
    );

    await dialog.onOk();

    expect(AXIOS_INSTANCE.post).toHaveBeenCalledWith('/api/dev/cleanup/orphaned-tse-devices', {
      confirmation: 'DELETE-ORPHANED-TSE-DEVICES',
    });
    await waitFor(() =>
      expect(antd.success).toHaveBeenCalledWith('250 TSE-Geräte und 47000 Health-Samples gelöscht.')
    );
  });
});
