import '@testing-library/jest-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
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
  usePermissions: () => ({ hasPermission: () => true }),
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
  fetchPosPinStatus.mockResolvedValue({
    isSet: true,
    isDefault: true,
    requiredActions: ['storno'],
  });
  fetchPosPinAudit.mockResolvedValue([
    {
      id: 'a1',
      userId: 'u1',
      userEmail: 'cashier@example.com',
      action: 'storno',
      success: true,
      timestampUtc: '2026-12-22T00:00:00Z',
    },
  ]);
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

describe('PosPinSettings', () => {
  it('shows default status, audit log, and change/reset actions', async () => {
    renderPage();
    expect(await screen.findByTestId('pos-pin-default')).toBeInTheDocument();
    expect(screen.getByTestId('pos-pin-status')).toHaveTextContent('PIN gesetzt');
    expect(await screen.findByText('cashier@example.com')).toBeInTheDocument();

    fireEvent.change(screen.getByTestId('pos-pin-new'), { target: { value: '2468' } });
    fireEvent.click(screen.getByTestId('pos-pin-change'));
    await waitFor(() => expect(setPosPin).toHaveBeenCalledWith('2468'));

    fireEvent.click(screen.getByTestId('pos-pin-reset'));
    await waitFor(() => expect(resetPosPin).toHaveBeenCalled());
  });

  it('renders lockout config inputs and saves them', async () => {
    renderPage();
    expect(await screen.findByText('Max. Fehlversuche')).toBeInTheDocument();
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
});
