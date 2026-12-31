/**
 * Unified admin user list action visibility for tenant rows.
 */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { UnifiedAdminUsersView } from '@/features/users/components/UnifiedAdminUsersView';
import { I18nProvider } from '@/i18n';

const mockListTenantUsers = vi.fn();
const mockListAllAdminUsers = vi.fn();
const mockGenerateTemporaryPassword = vi.fn();

const navTestContext = vi.hoisted(() => ({
  search: 'tenantId=tenant-1',
}));

vi.mock('next/navigation', () => ({
  useRouter: () => ({
    replace: vi.fn(),
    push: vi.fn(),
    refresh: vi.fn(),
    back: vi.fn(),
    forward: vi.fn(),
    prefetch: vi.fn(),
  }),
  usePathname: () => '/admin/users',
  useSearchParams: () => new URLSearchParams(navTestContext.search),
}));

vi.mock('@/hooks/useDebounce', () => ({
  useDebounce: <T,>(value: T) => value,
}));

vi.mock('@/features/users/components/CreateUserModal', () => ({
  CreateUserModal: () => null,
}));

vi.mock('@/features/super-admin/components/QuickUserModal', () => ({
  QuickUserModal: () => null,
}));

vi.mock('@/features/super-admin/components/QuickUserSuccessModal', () => ({
  QuickUserSuccessModal: () => null,
}));

vi.mock('@/features/super-admin/components/ResetPasswordModal', () => ({
  ResetPasswordModal: () => null,
}));

const tenantFilterProps = vi.hoisted(() => ({
  current: null as {
    scopeToTenantId?: string;
    includePlatformOption?: boolean;
  } | null,
}));

vi.mock('@/features/users/components/TenantFilter', () => ({
  TenantFilter: (props: { scopeToTenantId?: string; includePlatformOption?: boolean }) => {
    tenantFilterProps.current = props;
    return <div data-testid="tenant-filter" />;
  },
}));

vi.mock('@/features/users/components/UserRoleBadge', () => ({
  UserRoleBadge: ({ role }: { role: string }) => <span>{role}</span>,
}));

vi.mock('@/features/users/hooks/useCreateUser', () => ({
  useCreateUser: () => ({
    mutateAsync: vi.fn(),
    isPending: false,
  }),
}));

vi.mock('@/hooks/useAntdApp', () => ({
  useAntdApp: () => ({
    message: {
      success: vi.fn(),
      error: vi.fn(),
      info: vi.fn(),
      warning: vi.fn(),
    },
    notification: {
      success: vi.fn(),
      error: vi.fn(),
    },
    modal: {
      confirm: vi.fn(),
    },
  }),
}));

vi.mock('@/features/users/api/usersGateway', () => ({
  normalizeError: (error: unknown, fallbackMessage: string) => ({
    message: fallbackMessage,
    details: error,
  }),
  useGenerateTemporaryPasswordMutation: () => ({
    mutateAsync: (...args: unknown[]) => mockGenerateTemporaryPassword(...args),
    isPending: false,
  }),
}));

vi.mock('@/features/super-admin/api/quickUser', () => ({
  createQuickUser: vi.fn(),
}));

vi.mock('@/features/tenancy/hooks/useTenantList', () => ({
  useTenantList: () => ({
    tenants: [{ id: 'tenant-1', name: 'Cafe Central', slug: 'cafe-central', isActive: true }],
    isLoading: false,
  }),
}));

function adminUserPage(items: unknown[], totalCount = items.length) {
  return { items, totalCount, page: 1, pageSize: 20 };
}

vi.mock('@/features/users/api/users', () => ({
  adminUsersQueryKeys: {
    all: (
      isActive?: boolean,
      role?: string,
      search?: string,
      page?: number,
      pageSize?: number,
    ) =>
      [
        'admin',
        'users',
        'all',
        isActive ?? 'all',
        role ?? 'all',
        search ?? '',
        page ?? 1,
        pageSize ?? 20,
      ] as const,
    platform: (isActive?: boolean, search?: string) =>
      ['admin', 'users', 'platform', isActive ?? 'all', search ?? ''] as const,
    tenant: (tenantId?: string, role?: string, search?: string) =>
      ['admin', 'users', 'tenant', tenantId ?? 'all', role ?? 'all', search ?? ''] as const,
  },
  listAllAdminUsers: (...args: unknown[]) => mockListAllAdminUsers(...args),
  listPlatformUsers: vi.fn().mockResolvedValue([]),
  listTenantUsers: (...args: unknown[]) => mockListTenantUsers(...args),
  removeUserFromTenant: vi.fn(),
  adminUserToUserInfo: (dto: {
    id?: string;
    userName?: string;
    email?: string | null;
    firstName?: string | null;
    lastName?: string | null;
    role?: string | null;
    isActive?: boolean;
    lastLoginAt?: string | null;
  }) => ({
    id: dto.id,
    userName: dto.userName,
    email: dto.email ?? undefined,
    firstName: dto.firstName ?? '',
    lastName: dto.lastName ?? '',
    role: dto.role ?? undefined,
    isActive: dto.isActive ?? false,
    lastLoginAt: dto.lastLoginAt ?? undefined,
  }),
  tenantRowToTenantUser: (row: {
    userId: string;
    userName: string;
    email: string;
    name: string;
    role: string;
    isOwner: boolean;
    joinedAtUtc: string;
    tenantId: string;
    tenantSlug: string;
    tenantName: string;
    isActive: boolean;
    lastLoginAt?: string | null;
  }) => ({
    userId: row.userId,
    userName: row.userName,
    email: row.email,
    name: row.name,
    role: row.role,
    isOwner: row.isOwner,
    joinedAtUtc: row.joinedAtUtc,
    tenantId: row.tenantId,
    tenantSlug: row.tenantSlug,
    tenantName: row.tenantName,
    isActive: row.isActive,
    lastLoginAt: row.lastLoginAt ?? undefined,
  }),
}));

const defaultPolicy = {
  canView: true,
  canCreate: true,
  canEdit: true,
  canDeactivate: true,
  canReactivate: true,
  canCreateRole: false,
  canDeleteRole: false,
  canEditRolePermissions: false,
  canResetPassword: () => true,
  canProvisionTenantCredentials: true,
};

describe('UnifiedAdminUsersView', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    tenantFilterProps.current = null;
    navTestContext.search = 'tenantId=tenant-1';
    mockListAllAdminUsers.mockResolvedValue(adminUserPage([]));
    mockListTenantUsers.mockResolvedValue([]);
  });

  it('defaults status filter to all (no isActive query param)', async () => {
    navTestContext.search = '';
    mockListAllAdminUsers.mockResolvedValue(adminUserPage([
      {
        id: 'user-active',
        userName: 'active1',
        email: 'active@tenant.test',
        firstName: 'Active',
        lastName: 'User',
        role: 'Manager',
        isActive: true,
        tenantId: 'tenant-1',
        tenantName: 'Cafe Central',
        tenantSlug: 'cafe-central',
        userType: 'Tenant',
      },
      {
        id: 'user-inactive',
        userName: 'inactive1',
        email: 'inactive@tenant.test',
        firstName: 'Inactive',
        lastName: 'User',
        role: 'Cashier',
        isActive: false,
        tenantId: 'tenant-1',
        tenantName: 'Cafe Central',
        tenantSlug: 'cafe-central',
        userType: 'Tenant',
      },
    ], 2));

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={defaultPolicy}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            isSuperAdminActor
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(mockListAllAdminUsers).toHaveBeenCalled();
    });
    expect(mockListAllAdminUsers).toHaveBeenCalledWith({ page: 1, pageSize: 20 });
    expect(screen.getByText('Alle Status')).toBeInTheDocument();
    expect(await screen.findByText(/Active User/)).toBeInTheDocument();
    expect(screen.getByText(/Inactive User/)).toBeInTheDocument();
  });

  it('pages the global list and sends search to the server', async () => {
    navTestContext.search = '';
    mockListAllAdminUsers.mockResolvedValue(
      adminUserPage(
        [
          {
            id: 'lt-01',
            userName: 'lt-cashier-001',
            email: 'lt-cashier-001@load.test',
            firstName: 'Load',
            lastName: '001',
            role: 'Cashier',
            isActive: true,
            userType: 'Platform',
          },
        ],
        45,
      ),
    );

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={defaultPolicy}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            isSuperAdminActor
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>,
    );

    expect(await screen.findByText(/Load 001/)).toBeInTheDocument();
    expect(mockListAllAdminUsers).toHaveBeenCalledWith({ page: 1, pageSize: 20 });

    fireEvent.change(screen.getByRole('searchbox'), { target: { value: 'lt-cashier' } });
    await waitFor(() => {
      expect(mockListAllAdminUsers).toHaveBeenCalledWith({
        search: 'lt-cashier',
        page: 1,
        pageSize: 20,
      });
    });

    expect(await screen.findByText(/Load 001/)).toBeInTheDocument();
    const pageTwoItem = screen.getByRole('listitem', { name: '2' });
    fireEvent.click(pageTwoItem.querySelector('a, button') ?? pageTwoItem);
    await waitFor(() => {
      expect(mockListAllAdminUsers).toHaveBeenCalledWith({
        search: 'lt-cashier',
        page: 2,
        pageSize: 20,
      });
    });
  });

  it('shows +N badge when a user has additional tenant memberships', async () => {
    navTestContext.search = '';
    mockListAllAdminUsers.mockResolvedValue(adminUserPage([
      {
        id: 'multi-user',
        userName: 'multi1',
        email: 'multi@tenant.test',
        firstName: 'Multi',
        lastName: 'Tenant',
        role: 'Manager',
        isActive: true,
        tenantId: 'tenant-1',
        tenantName: 'Cafe Central',
        tenantSlug: 'cafe-central',
        userType: 'Tenant',
        otherTenants: [
          {
            tenantId: 'tenant-2',
            tenantName: 'Bistro Nord',
            tenantSlug: 'bistro-nord',
          },
          {
            tenantId: 'tenant-3',
            tenantName: 'Bar Süd',
            tenantSlug: 'bar-sued',
          },
        ],
      },
    ]));

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={defaultPolicy}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            isSuperAdminActor
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    expect(await screen.findByText(/Multi Tenant/)).toBeInTheDocument();
    expect(screen.getAllByText('Cafe Central').length).toBeGreaterThan(0);
    const badge = await screen.findByTestId('user-other-tenants-badge');
    expect(badge).toHaveTextContent('+2');
  });

  it('shows reactivate action for inactive tenant users', async () => {
    const onReactivate = vi.fn();
    mockListTenantUsers.mockResolvedValue([
      {
        userId: 'tenant-user-1',
        email: 'inactive@tenant.test',
        name: 'Inactive Tenant',
        role: 'Manager',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'cafe-central',
        tenantName: 'Cafe Central',
        isActive: false,
        lastLoginAt: null,
      },
    ]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={{
              canView: true,
              canCreate: true,
              canEdit: true,
              canDeactivate: true,
              canReactivate: true,
              canCreateRole: false,
              canDeleteRole: false,
              canEditRolePermissions: false,
              canResetPassword: () => true,
              canProvisionTenantCredentials: true,
            }}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={onReactivate}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Inactive Tenant (inactive@tenant.test)')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /Reaktivieren/i }));
    expect(onReactivate).toHaveBeenCalledWith(
      expect.objectContaining({
        id: 'tenant-user-1',
        isActive: false,
      })
    );
  }, 45_000);

  it('shows deactivate action for active tenant users', async () => {
    const onDeactivate = vi.fn();
    mockListTenantUsers.mockResolvedValue([
      {
        userId: 'tenant-user-2',
        email: 'active@tenant.test',
        name: 'Active Tenant',
        role: 'Manager',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'cafe-central',
        tenantName: 'Cafe Central',
        isActive: true,
        lastLoginAt: null,
      },
    ]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={{
              canView: true,
              canCreate: true,
              canEdit: true,
              canDeactivate: true,
              canReactivate: true,
              canCreateRole: false,
              canDeleteRole: false,
              canEditRolePermissions: false,
              canResetPassword: () => true,
              canProvisionTenantCredentials: true,
            }}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={onDeactivate}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Active Tenant (active@tenant.test)')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /Konto deaktivieren/i }));
    expect(onDeactivate).toHaveBeenCalledWith(
      expect.objectContaining({
        id: 'tenant-user-2',
        isActive: true,
      })
    );
  });

  it('opens password modal and generates a temporary password for tenant users', async () => {
    mockListTenantUsers.mockResolvedValue([
      {
        userId: 'tenant-user-3',
        email: 'password@tenant.test',
        name: 'Password Tenant',
        role: 'Manager',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'cafe-central',
        tenantName: 'Cafe Central',
        isActive: true,
        lastLoginAt: null,
      },
    ]);
    mockGenerateTemporaryPassword.mockResolvedValue({
      generatedPassword: 'Temp#Pass123',
      forcePasswordChangeOnNextLogin: true,
    });

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={{
              canView: true,
              canCreate: true,
              canEdit: true,
              canDeactivate: true,
              canReactivate: true,
              canCreateRole: false,
              canDeleteRole: false,
              canEditRolePermissions: false,
              canResetPassword: () => true,
              canProvisionTenantCredentials: true,
            }}
            roleDisplayLabel={(role) => role}
            currentUserId="current-user-id"
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Password Tenant (password@tenant.test)')).toBeInTheDocument();
    });

    expect(screen.getByText('***')).toBeInTheDocument();
    fireEvent.click(
      screen.getByRole('button', { name: /Temporäres Passwort erzeugen und anzeigen/i })
    );
    expect(await screen.findByText('Temporäres Passwort generieren')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Temporäres Passwort generieren' }));

    await waitFor(() => {
      expect(mockGenerateTemporaryPassword).toHaveBeenCalledWith({
        tenantId: 'tenant-1',
        userId: 'tenant-user-3',
      });
    });
    expect(await screen.findByDisplayValue('Temp#Pass123')).toBeInTheDocument();
  }, 30_000);

  it('scopes tenant managers to JWT mandant and hides platform filter', async () => {
    mockListTenantUsers.mockResolvedValue([
      {
        userId: 'tenant-user-4',
        userName: 'manager1',
        email: 'manager@tenant.test',
        name: 'Scoped Manager',
        role: 'Cashier',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'cafe-central',
        tenantName: 'Cafe Central',
        isActive: true,
        lastLoginAt: null,
      },
      {
        userId: 'platform-admin',
        userName: 'root',
        email: 'root@platform.test',
        name: 'Platform Admin',
        role: 'SuperAdmin',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'cafe-central',
        tenantName: 'Cafe Central',
        isActive: true,
        lastLoginAt: null,
      },
      {
        userId: 'other-tenant-user',
        userName: 'other',
        email: 'other@other.test',
        name: 'Other Tenant User',
        role: 'Cashier',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-2',
        tenantSlug: 'other',
        tenantName: 'Other Cafe',
        isActive: true,
        lastLoginAt: null,
      },
    ]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={{
              canView: true,
              canCreate: true,
              canEdit: true,
              canDeactivate: true,
              canReactivate: true,
              canCreateRole: false,
              canDeleteRole: false,
              canEditRolePermissions: false,
              canResetPassword: () => true,
              canProvisionTenantCredentials: false,
            }}
            roleDisplayLabel={(role) => role}
            tenantScopeId="tenant-1"
            isSuperAdminActor={false}
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    await waitFor(() => {
      expect(screen.getByText('Scoped Manager (manager@tenant.test)')).toBeInTheDocument();
    });

    expect(screen.getByTestId('tenant-filter')).toBeInTheDocument();
    expect(tenantFilterProps.current?.scopeToTenantId).toBe('tenant-1');
    expect(tenantFilterProps.current?.includePlatformOption).toBeUndefined();
    expect(screen.queryByText(/Platform Admin/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Other Tenant User/)).not.toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: /Plattform-Admin anlegen/i })
    ).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: /^Passwort$/i })).not.toBeInTheDocument();
    expect(
      screen.queryByRole('button', { name: /Temporäres Passwort erzeugen und anzeigen/i })
    ).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Passwort zurücksetzen/i })).toBeInTheDocument();
    expect(mockListTenantUsers).toHaveBeenCalledWith(
      expect.objectContaining({ tenantId: 'tenant-1' })
    );
  });

  it('filters the tenant group by username and shows name with email', async () => {
    mockListTenantUsers.mockResolvedValue([
      {
        userId: 'cashier-user',
        userName: 'cashier1',
        email: 'cashier1@dev.regkasse.at',
        name: 'Cashier 1',
        role: 'Cashier',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'dev',
        tenantName: 'Development',
        isActive: true,
        lastLoginAt: null,
      },
      {
        userId: 'waiter-user',
        userName: 'hs-waiter-1',
        email: 'hs-waiter-1@demo.regkasse.invalid',
        name: 'Mira Schnitt',
        role: 'Waiter',
        isOwner: false,
        joinedAtUtc: '2025-01-01T00:00:00Z',
        tenantId: 'tenant-1',
        tenantSlug: 'dev',
        tenantName: 'Development',
        isActive: true,
        lastLoginAt: null,
      },
    ]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <I18nProvider>
          <UnifiedAdminUsersView
            policy={{
              canView: true,
              canCreate: false,
              canEdit: false,
              canDeactivate: false,
              canReactivate: false,
              canCreateRole: false,
              canDeleteRole: false,
              canEditRolePermissions: false,
              canResetPassword: () => false,
              canProvisionTenantCredentials: false,
            }}
            roleDisplayLabel={(role) => (role === 'Waiter' ? 'Kellner' : role)}
            currentUserId="current-user-id"
            onView={vi.fn()}
            onEdit={vi.fn()}
            onDeactivate={vi.fn()}
            onReactivate={vi.fn()}
            onResetPassword={vi.fn()}
            onCreatePlatformUser={vi.fn()}
          />
        </I18nProvider>
      </QueryClientProvider>
    );

    expect(await screen.findByText('Cashier 1 (cashier1@dev.regkasse.at)')).toBeInTheDocument();
    expect(screen.getByText('Mira Schnitt (hs-waiter-1@demo.regkasse.invalid)')).toBeInTheDocument();

    fireEvent.change(screen.getByRole('searchbox', { name: /Benutzername oder E-Mail/i }), {
      target: { value: 'cashier1' },
    });

    await waitFor(() => {
      expect(
        screen.queryByText('Mira Schnitt (hs-waiter-1@demo.regkasse.invalid)')
      ).not.toBeInTheDocument();
    });
    expect(screen.getByText('Cashier 1 (cashier1@dev.regkasse.at)')).toBeInTheDocument();
  });
});
