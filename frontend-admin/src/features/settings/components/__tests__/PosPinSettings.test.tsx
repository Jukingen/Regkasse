import '@testing-library/jest-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

import { PosPinSettings } from '@/features/settings/components/PosPinSettings';
import { I18nProvider } from '@/i18n';

const fetchPosPinStatus = vi.fn();
const fetchPosPinAudit = vi.fn();
const fetchPosPinAttemptConfig = vi.fn();
const setPosPin = vi.fn();
const resetPosPin = vi.fn();
const updatePosPinRequiredActions = vi.fn();
const updatePosPinAttemptConfig = vi.fn();
const hasPermission = vi.fn(() => true);
const modalConfirm = vi.fn();

vi.mock('@/features/settings/api/posPinApi', async () => {
  const actual = await vi.importActual<typeof import('@/features/settings/api/posPinApi')>(
    '@/features/settings/api/posPinApi'
  );
  return {
    ...actual,
    fetchPosPinStatus: (...args: unknown[]) => fetchPosPinStatus(...args),
    fetchPosPinAudit: (...args: unknown[]) => fetchPosPinAudit(...args),
    fetchPosPinAttemptConfig: (...args: unknown[]) => fetchPosPinAttemptConfig(...args),
    setPosPin: (...args: unknown[]) => setPosPin(...args),
    resetPosPin: (...args: unknown[]) => resetPosPin(...args),
    updatePosPinRequiredActions: (...args: unknown[]) => updatePosPinRequiredActions(...args),
    updatePosPinAttemptConfig: (...args: unknown[]) => updatePosPinAttemptConfig(...args),
  };
});

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({ hasPermission: (...args: unknown[]) => hasPermission(...args) }),
}));

vi.mock('@/hooks/useAntdApp', () => ({
  useAntdApp: () => ({
    modal: {
      confirm: (config: { onOk?: () => unknown }) => {
        modalConfirm(config);
      },
    },
  }),
}));

vi.mock('@/hooks/useNotify', () => ({
  useNotify: () => ({
    successKey: vi.fn(),
    apiError: vi.fn(),
  }),
}));

beforeAll(() => {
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
});

beforeEach(() => {
  hasPermission.mockReturnValue(true);
  modalConfirm.mockClear();
  fetchPosPinStatus.mockResolvedValue({
    isSet: true,
    isDefault: true,
    requiredActions: ['storno'],
  });
  fetchPosPinAudit.mockResolvedValue({
    items: [
      {
        id: 'a1',
        timestamp: '2026-12-22T10:15:00Z',
        userId: 'u1',
        userName: 'Ada Cashier',
        action: 'storno',
        success: true,
        ip: '10.0.0.1',
        tenantId: 'tenant-1',
      },
    ],
    totalCount: 1,
    page: 1,
    pageSize: 20,
  });
  fetchPosPinAttemptConfig.mockResolvedValue({ maxAttempts: 5, lockoutMinutes: 5 });
  setPosPin.mockResolvedValue({ isSet: true, isDefault: false, requiredActions: ['storno'] });
  resetPosPin.mockResolvedValue({ isSet: true, isDefault: true, requiredActions: ['storno'] });
  updatePosPinAttemptConfig.mockResolvedValue({ maxAttempts: 7, lockoutMinutes: 12 });
});

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <PosPinSettings />
      </I18nProvider>
    </QueryClientProvider>
  );
}

async function openTab(label: string) {
  fireEvent.click(await screen.findByRole('tab', { name: label }));
}

describe('PosPinSettings', () => {
  it('renders three tabs and switches to the matching content', async () => {
    renderPage();
    expect(await screen.findByRole('tab', { name: 'PIN' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: 'Einstellungen' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Protokoll' })).toBeInTheDocument();
    expect(await screen.findByTestId('pos-pin-status')).toBeVisible();
    expect(screen.getByTestId('pos-pin-change')).toBeVisible();

    await openTab('Einstellungen');
    expect(await screen.findByText('Max. Fehlversuche')).toBeVisible();
    expect(screen.getByTestId('pos-pin-action-storno')).toBeVisible();
    expect(screen.getByTestId('pos-pin-config-save')).toBeVisible();

    await openTab('Protokoll');
    expect(await screen.findByText('Ada Cashier')).toBeVisible();
    expect(screen.getByTestId('pos-pin-audit-filters')).toBeVisible();
  });

  it('shows default status, audit log, and change/reset actions', async () => {
    renderPage();
    expect(await screen.findByTestId('pos-pin-default')).toBeInTheDocument();
    expect(screen.getByTestId('pos-pin-status')).toHaveTextContent('PIN gesetzt');

    fireEvent.change(screen.getByTestId('pos-pin-new'), { target: { value: '2468' } });
    fireEvent.click(screen.getByTestId('pos-pin-change'));
    await waitFor(() => expect(setPosPin).toHaveBeenCalledWith('2468'));

    fireEvent.click(screen.getByTestId('pos-pin-reset'));
    expect(modalConfirm).toHaveBeenCalled();
    expect(resetPosPin).not.toHaveBeenCalled();
    await modalConfirm.mock.calls[0][0].onOk();
    await waitFor(() => expect(resetPosPin).toHaveBeenCalled());

    await openTab('Protokoll');
    expect(await screen.findByText('Ada Cashier')).toBeVisible();
    expect(screen.getByText('10.0.0.1')).toBeVisible();
    expect(screen.getByTestId('pos-pin-audit-filters')).toBeVisible();
  });

  it('does not reset the PIN when the confirm dialog is cancelled', async () => {
    renderPage();
    expect(await screen.findByTestId('pos-pin-status')).toBeInTheDocument();
    fireEvent.click(screen.getByTestId('pos-pin-reset'));
    expect(modalConfirm).toHaveBeenCalled();
    expect(resetPosPin).not.toHaveBeenCalled();
  });

  it('hides PIN reset without pos.ui.manage or system.critical', async () => {
    hasPermission.mockImplementation((permission: unknown) => permission === 'settings.view');
    renderPage();
    expect(await screen.findByTestId('pos-pin-status')).toBeInTheDocument();
    expect(screen.queryByTestId('pos-pin-reset')).not.toBeInTheDocument();
  });

  it('shows PIN reset for system.critical without pos.ui.manage', async () => {
    hasPermission.mockImplementation((permission: unknown) => permission === 'system.critical');
    renderPage();
    expect(await screen.findByTestId('pos-pin-reset')).toBeInTheDocument();
  });

  it('renders lockout config inputs and saves them', async () => {
    renderPage();
    await openTab('Einstellungen');
    expect(await screen.findByText('Max. Fehlversuche')).toBeVisible();
    expect(screen.getByText('Sperrdauer (Minuten)')).toBeInTheDocument();

    const maxAttempts = await screen.findByTestId('pos-pin-max-attempts');
    const lockoutMinutes = screen.getByTestId('pos-pin-lockout-minutes');
    await waitFor(() => expect(maxAttempts).toHaveValue('5'));
    expect(lockoutMinutes).toHaveValue('5');

    fireEvent.change(maxAttempts, { target: { value: '7' } });
    fireEvent.change(lockoutMinutes, { target: { value: '12' } });
    fireEvent.click(screen.getByTestId('pos-pin-config-save'));

    await waitFor(() =>
      expect(updatePosPinAttemptConfig).toHaveBeenCalledWith({ maxAttempts: 7, lockoutMinutes: 12 })
    );
  });

  it('filters PIN audit rows by user, action, and result', async () => {
    renderPage();
    await openTab('Protokoll');
    expect(await screen.findByText('Ada Cashier')).toBeVisible();
    const table = screen.getByTestId('pos-pin-audit');
    expect(within(table).getByText('Zeit')).toBeInTheDocument();
    expect(within(table).getByText('Benutzer')).toBeInTheDocument();
    expect(within(table).getByText('Aktion')).toBeInTheDocument();
    expect(within(table).getByText('Ergebnis')).toBeInTheDocument();
    expect(within(table).getByText('IP')).toBeInTheDocument();

    fireEvent.change(screen.getByTestId('pos-pin-audit-user'), { target: { value: 'u1' } });
    await waitFor(() =>
      expect(fetchPosPinAudit).toHaveBeenCalledWith(
        expect.objectContaining({ userId: 'u1', page: 1, pageSize: 20 })
      )
    );

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Aktion' }));
    fireEvent.click(await screen.findByTitle('Storno'));
    await waitFor(() =>
      expect(fetchPosPinAudit).toHaveBeenCalledWith(expect.objectContaining({ action: 'storno', page: 1 }))
    );

    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Ergebnis' }));
    fireEvent.click(await screen.findByTitle('Fehlgeschlagen'));
    await waitFor(() =>
      expect(fetchPosPinAudit).toHaveBeenCalledWith(expect.objectContaining({ success: false, page: 1 }))
    );
  });

  it('paginates the PIN audit table', async () => {
    fetchPosPinAudit.mockImplementation(async (query?: { page?: number }) => ({
      items: [
        {
          id: `a${query?.page ?? 1}`,
          timestamp: '2026-12-22T10:15:00Z',
          userId: 'u1',
          userName: query?.page === 2 ? 'Second Page User' : 'Ada Cashier',
          action: 'storno',
          success: true,
          ip: '10.0.0.1',
          tenantId: 'tenant-1',
        },
      ],
      totalCount: 25,
      page: query?.page ?? 1,
      pageSize: 20,
    }));

    renderPage();
    await openTab('Protokoll');
    expect(await screen.findByText('Ada Cashier')).toBeVisible();
    const pageTwoItem = screen.getByTitle('2');
    fireEvent.click(pageTwoItem.querySelector('a, button') ?? pageTwoItem);
    expect(await screen.findByText('Second Page User')).toBeInTheDocument();
    await waitFor(() =>
      expect(fetchPosPinAudit).toHaveBeenCalledWith(expect.objectContaining({ page: 2, pageSize: 20 }))
    );
  });
});
