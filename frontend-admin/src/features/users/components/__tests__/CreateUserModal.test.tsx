import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { beforeAll, describe, expect, it, vi } from 'vitest';

import { CreateUserModal } from '@/features/users/components/CreateUserModal';
import { I18nProvider } from '@/i18n';

vi.mock('@/features/super-admin/components/QuickUserSuccessModal', () => ({
  QuickUserSuccessModal: () => null,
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

  class ResizeObserverMock {
    observe = vi.fn();
    unobserve = vi.fn();
    disconnect = vi.fn();
  }
  vi.stubGlobal('ResizeObserver', ResizeObserverMock);
});

function renderModal(node: React.ReactNode) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <I18nProvider>{node}</I18nProvider>
    </QueryClientProvider>
  );
}

const sampleTenants = [
  {
    id: 'tenant-1',
    name: 'Cafe Central',
    slug: 'cafe-central',
    status: 'active',
    isActive: true,
    createdAt: '',
  },
  {
    id: 'tenant-2',
    name: 'Dev Bistro',
    slug: 'dev',
    status: 'active',
    isActive: true,
    createdAt: '',
  },
] as const;

describe('CreateUserModal', () => {
  it('does not render the create form when open is false', () => {
    renderModal(
      <CreateUserModal
        open={false}
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={vi.fn()}
      />
    );

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('calls onClose when cancel button is clicked', () => {
    const onClose = vi.fn();

    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={onClose}
        onSubmit={vi.fn()}
      />
    );

    fireEvent.click(screen.getByRole('button', { name: /Abbrechen/i }));

    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('hides modal mandant selector when isSuperAdmin is false (Manager tenant context)', () => {
    renderModal(
      <CreateUserModal
        open
        isSuperAdmin={false}
        tenantId="tenant-1"
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={vi.fn()}
      />
    );

    expect(screen.queryByLabelText('Mandant')).not.toBeInTheDocument();
  });

  it('shows modal mandant selector when super admin has no fixed tenant (not header switcher)', () => {
    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={vi.fn()}
      />
    );

    expect(screen.getByLabelText('Mandant')).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Mandant' })).toBeInTheDocument();
  });

  it('hides modal mandant selector when fixedTenantId is set from page filter or tenant detail', () => {
    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantId="tenant-1"
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={vi.fn()}
      />
    );

    expect(screen.queryByLabelText('Mandant')).not.toBeInTheDocument();
  });

  it('disables create button until a tenant is selected for SuperAdmin tenant-scoped roles', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      userId: 'user-1',
      email: 'alice@example.com',
      generatedPassword: 'Temp#Pass123',
      forcePasswordChangeOnNextLogin: true,
      success: true,
    });

    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={onSubmit}
      />
    );

    const createButton = screen.getByRole('button', { name: /Benutzer erstellen/i });
    expect(createButton).toBeDisabled();
    expect(
      screen.getByText(
        'Bitte wählen Sie einen Mandanten, bevor Sie einen mandantenbezogenen Benutzer anlegen.'
      )
    ).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('E-Mail'), { target: { value: 'alice@example.com' } });
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Mandant' }));
    const tenantOption = await screen.findByText('Dev Bistro (dev)');
    fireEvent.click(tenantOption);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Benutzer erstellen/i })).not.toBeDisabled();
    });

    fireEvent.click(screen.getByRole('button', { name: /Benutzer erstellen/i }));

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith(
        expect.objectContaining({
          email: 'alice@example.com',
          role: 'Manager',
          tenantId: 'tenant-2',
        })
      );
    });
  });

  it('creates with the selected tenant in onSubmit', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      userId: 'user-1',
      email: 'alice@example.com',
      generatedPassword: 'Temp#Pass123',
      forcePasswordChangeOnNextLogin: true,
      success: true,
    });

    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        initialValues={{ tenantId: 'tenant-2' }}
        onClose={vi.fn()}
        onSubmit={onSubmit}
      />
    );

    fireEvent.change(screen.getByLabelText('E-Mail'), { target: { value: 'alice@example.com' } });
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Benutzer erstellen/i })).not.toBeDisabled();
    });
    fireEvent.click(screen.getByRole('button', { name: /Benutzer erstellen/i }));

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith(
        expect.objectContaining({
          email: 'alice@example.com',
          role: 'Manager',
          tenantId: 'tenant-2',
        })
      );
    });
  });

  it('submits tenantId from form field when user selects mandant in modal', async () => {
    const onSubmit = vi.fn().mockResolvedValue({
      userId: 'user-3',
      email: 'carol@example.com',
      generatedPassword: 'Temp#Pass123',
      forcePasswordChangeOnNextLogin: true,
      success: true,
    });

    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={onSubmit}
      />
    );

    fireEvent.change(screen.getByLabelText('E-Mail'), { target: { value: 'carol@example.com' } });
    fireEvent.mouseDown(screen.getByRole('combobox', { name: 'Mandant' }));
    const devOption = await screen.findByText('Dev Bistro (dev)');
    fireEvent.click(devOption);
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Benutzer erstellen/i })).not.toBeDisabled();
    });
    fireEvent.click(screen.getByRole('button', { name: /Benutzer erstellen/i }));

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith(
        expect.objectContaining({
          email: 'carol@example.com',
          tenantId: 'tenant-2',
        })
      );
    });
  });

  it('disables quick-mode generate until a tenant is selected', () => {
    const onQuickSubmit = vi.fn();

    renderModal(
      <CreateUserModal
        open
        isSuperAdmin
        tenantRows={[...sampleTenants]}
        onClose={vi.fn()}
        onSubmit={vi.fn()}
        quickMode={{
          onSubmit: onQuickSubmit,
        }}
      />
    );

    fireEvent.click(screen.getByRole('tab', { name: /Schnell anlegen/i }));

    expect(screen.getByRole('button', { name: /Generieren/i })).toBeDisabled();
    expect(
      screen.getByText(
        'Bitte wählen Sie einen Mandanten, bevor Sie einen mandantenbezogenen Benutzer anlegen.'
      )
    ).toBeInTheDocument();
    expect(onQuickSubmit).not.toHaveBeenCalled();
  });
});
