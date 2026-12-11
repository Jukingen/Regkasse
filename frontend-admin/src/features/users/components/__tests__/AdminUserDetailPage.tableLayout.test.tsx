import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { AdminUserDetailPage } from '@/features/users/components/AdminUserDetailPage';
import { I18nProvider } from '@/i18n';

const perms = vi.hoisted(() => ({ allowLayout: true }));
const api = vi.hoisted(() => ({
  getAdminUserById: vi.fn(),
  resetUserTableLayout: vi.fn(),
}));
const notify = vi.hoisted(() => ({
  successKey: vi.fn(),
  errorKey: vi.fn(),
  apiError: vi.fn(),
}));

vi.mock('next/navigation', () => ({
  useParams: () => ({ id: 'user-1' }),
  usePathname: () => '/admin/users/user-1',
  useSearchParams: () => new URLSearchParams(),
  useRouter: () => ({ push: vi.fn() }),
}));

vi.mock('next/link', () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));

vi.mock('@/features/auth/hooks/useAuth', () => ({
  useAuth: () => ({ user: { role: 'SuperAdmin', permissions: ['pos.ui.manage'] } }),
}));

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({
    hasPermission: (key: string) => perms.allowLayout && key === 'pos.ui.manage',
  }),
}));

vi.mock('@/hooks/useNotify', () => ({
  useNotify: () => notify,
}));

vi.mock('@/shared/auth/usersPolicy', () => ({
  useUsersPolicy: () => ({ canView: true, canEdit: false }),
}));

vi.mock('@/features/sessions/hooks/useAdminSessions', () => ({
  useAdminUserSessionActions: () => ({
    terminateAll: { isPending: false, mutateAsync: vi.fn() },
    forceLogout: { isPending: false, mutateAsync: vi.fn() },
  }),
}));

vi.mock('@/features/users/hooks/useAdminUserTenants', () => ({
  useAdminUserTenants: () => ({ data: [], isLoading: false }),
}));

vi.mock('@/features/users/components/UserActivityTimeline', () => ({
  UserActivityTimeline: () => null,
}));

vi.mock('@/features/users/components/UserTenantSummary', () => ({
  UserTenantSummary: () => null,
}));

vi.mock('@/features/users/components/EditUsernameModal', () => ({
  EditUsernameModal: () => null,
}));

vi.mock('@/features/users/api/users', () => ({
  adminUsersQueryKeys: { detail: (id: string) => ['admin-user', id] },
  getAdminUserById: (...args: unknown[]) => api.getAdminUserById(...args),
  resetUserTableLayout: (...args: unknown[]) => api.resetUserTableLayout(...args),
}));

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <I18nProvider>
        <AdminUserDetailPage />
      </I18nProvider>
    </QueryClientProvider>
  );
}

describe('AdminUserDetailPage personal table layout', () => {
  beforeEach(() => {
    perms.allowLayout = true;
    api.getAdminUserById.mockReset();
    api.resetUserTableLayout.mockReset();
    notify.successKey.mockReset();
    notify.apiError.mockReset();
    api.getAdminUserById.mockResolvedValue({
      id: 'user-1',
      userName: 'cashier1',
      firstName: 'Ada',
      lastName: 'Kasse',
      email: 'ada@example.com',
      role: 'Cashier',
      isActive: true,
    });
    api.resetUserTableLayout.mockResolvedValue(undefined);
  });

  it('confirms, resets the layout, and shows the success toast', async () => {
    renderPage();

    const open = await screen.findByRole('button', {
      name: 'Persönliches Tischlayout zurücksetzen',
    });
    fireEvent.click(open);

    const dialog = await screen.findByRole('dialog');
    expect(dialog).toHaveTextContent(
      'Alle persönlichen Tischanpassungen dieses Benutzers werden gelöscht. Das Mandanten-Standardlayout bleibt erhalten. Fortfahren?'
    );
    fireEvent.click(
      within(dialog).getByRole('button', { name: 'Persönliches Tischlayout zurücksetzen' })
    );

    await waitFor(() => {
      expect(api.resetUserTableLayout).toHaveBeenCalledWith('user-1');
    });
    expect(notify.successKey).toHaveBeenCalledWith('users.detail.resetTableLayoutSuccess');
  });

  it('hides the button without pos.ui.manage', async () => {
    perms.allowLayout = false;
    renderPage();

    const names = await screen.findAllByText('Ada Kasse');
    expect(names.length).toBeGreaterThan(0);
    expect(
      screen.queryByRole('button', { name: 'Persönliches Tischlayout zurücksetzen' })
    ).not.toBeInTheDocument();
  });
});
