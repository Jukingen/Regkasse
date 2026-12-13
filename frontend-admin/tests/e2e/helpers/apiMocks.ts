import type { Page, Route } from '@playwright/test';

import { makeE2eJwt } from './jwt';

const DEMO_TENANT_ID = '22222222-2222-4222-8222-222222222222';

/** Mandanten-Admin login accepted by the mocked `/api/Auth/login`. */
export const E2E_TENANT_ADMIN_LOGIN = 'manager@dev.example';

const SUPER_ADMIN_ME = {
  id: '11111111-1111-4111-8111-111111111111',
  userName: 'admin@admin.com',
  email: 'admin@admin.com',
  firstName: 'Admin',
  lastName: 'User',
  role: 'SuperAdmin',
  roles: ['SuperAdmin'],
  permissions: [
    'system.critical',
    'tenant.manage',
    'user.view',
    'user.manage',
    'settings.view',
    'settings.manage',
    'backup.manage',
    'report.view',
    'report.export',
    'receipt.reprint',
    'sale.view',
    'cash_register.view',
    'cash_register.manage',
    'finanzonline.manage',
    'rksv.monatsbeleg.view',
    'rksv.monatsbeleg.create',
    'audit.view',
    'online-payments.manage',
  ],
  isActive: true,
  mustChangePasswordOnNextLogin: false,
  tenantId: DEMO_TENANT_ID,
  tenantSlug: 'dev',
  tenantDisplayName: 'Dev Tenant',
  appContext: 'admin',
};

const DEMO_TENANT = {
  id: DEMO_TENANT_ID,
  name: 'Dev Tenant',
  slug: 'dev',
  email: 'dev@example.com',
  isActive: true,
  status: 'Active',
  licenseValid: true,
  licenseValidUntilUtc: '2099-12-31T00:00:00Z',
};

async function json(route: Route, status: number, body: unknown) {
  await route.fulfill({
    status,
    contentType: 'application/json',
    body: JSON.stringify(body),
  });
}

/** Session cookies live on 127.0.0.1; /me is called on the API origin. */
async function hasAdminSession(
  page: Page,
  request: { headers: () => Record<string, string> }
): Promise<boolean> {
  const headers = request.headers();
  const cookieHeader = headers.cookie ?? '';
  const authorization = headers.authorization ?? '';
  if (authorization.trim().length > 0) {
    return true;
  }
  if (
    cookieHeader.includes('rk_admin_edge_session=1') ||
    cookieHeader.includes('access_token=') ||
    cookieHeader.includes('rk_admin_access_token=')
  ) {
    return true;
  }
  const cookies = await page.context().cookies();
  return cookies.some(
    (cookie) =>
      (cookie.name === 'rk_admin_edge_session' && cookie.value === '1') ||
      cookie.name === 'access_token' ||
      cookie.name === 'rk_admin_access_token'
  );
}

/**
 * Intercepts backend API calls so CI E2E does not need a live ASP.NET + Postgres stack.
 * Live runs should skip this helper (`E2E_LIVE=1`).
 */
const TENANT_ADMIN_ME = {
  ...SUPER_ADMIN_ME,
  id: '77777777-7777-4777-8777-777777777777',
  userName: E2E_TENANT_ADMIN_LOGIN,
  email: E2E_TENANT_ADMIN_LOGIN,
  firstName: 'Mandant',
  lastName: 'Admin',
  role: 'Manager',
  roles: ['Manager'],
  permissions: [
    'user.view',
    'user.manage',
    'settings.view',
    'report.view',
    'receipt.reprint',
    'sale.view',
    'cash_register.view',
    'cash_register.manage',
    'finanzonline.manage',
    'rksv.monatsbeleg.view',
    'rksv.monatsbeleg.create',
    'rksv.jahresbeleg.view',
    'product.view',
    'audit.view',
    'payment.view',
    'voucher.read',
    'voucher.audit.view',
  ],
};

type StoredE2EUser = {
  id: string;
  email: string;
  userName: string;
  firstName: string;
  lastName: string;
  role: string;
};

export async function installAdminApiMocks(page: Page): Promise<void> {
  const accessToken = makeE2eJwt();
  let sessionKind: 'super' | 'manager' = 'super';
  const storedUsers: StoredE2EUser[] = [];

  const rememberUser = (
    body: { email?: string; firstName?: string; lastName?: string; role?: string },
    id: string,
    userName: string
  ) => {
    storedUsers.push({
      id,
      email: body.email?.trim() || `${userName}@example.com`,
      userName,
      firstName: body.firstName?.trim() || 'E2E',
      lastName: body.lastName?.trim() || 'User',
      role: body.role?.trim() || 'Cashier',
    });
  };

  await page.route('**/api/**', async (route) => {
    const request = route.request();
    const method = request.method();
    const url = new URL(request.url());
    const path = url.pathname;

    if (method === 'OPTIONS') {
      await route.fulfill({ status: 204 });
      return;
    }

    if (path === '/api/tenants/switcher' && method === 'GET') {
      await json(route, 200, [DEMO_TENANT]);
      return;
    }

    if (path === '/api/csrf/token' && method === 'GET') {
      await json(route, 200, { token: 'e2e-csrf-token' });
      return;
    }

    if (path === '/api/Auth/login' && method === 'POST') {
      const body = request.postDataJSON() as {
        loginIdentifier?: string;
        password?: string;
      };
      const identifier = String(body.loginIdentifier ?? '')
        .trim()
        .toLowerCase();
      const password = String(body.password ?? '');

      const isSuperAdmin =
        password === 'Admin123!' &&
        (identifier === 'admin@admin.com' || identifier === 'admin');
      const isTenantAdmin = password === 'Admin123!' && identifier === E2E_TENANT_ADMIN_LOGIN;
      if (!isSuperAdmin && !isTenantAdmin) {
        await json(route, 401, {
          message: 'Invalid login credentials',
          title: 'Unauthorized',
        });
        return;
      }

      sessionKind = isTenantAdmin ? 'manager' : 'super';
      const profile = sessionKind === 'manager' ? TENANT_ADMIN_ME : SUPER_ADMIN_ME;
      await json(route, 200, {
        token: accessToken,
        refreshToken: 'e2e-refresh',
        requires2FA: false,
        user: {
          tenantId: profile.tenantId,
          tenantSlug: profile.tenantSlug,
          mustChangePasswordOnNextLogin: false,
        },
      });
      return;
    }

    if (path === '/api/Auth/me' && method === 'GET') {
      if (!(await hasAdminSession(page, request))) {
        await json(route, 401, { message: 'Unauthorized' });
        return;
      }
      await json(route, 200, sessionKind === 'manager' ? TENANT_ADMIN_ME : SUPER_ADMIN_ME);
      return;
    }

    if (path === '/api/admin/user/preferences') {
      if (method === 'GET') {
        await json(route, 200, {
          themeMode: 'system',
          densityMode: 'standard',
          defaultPage: '/dashboard',
          dateFormat: 'DD.MM.YYYY',
          timeFormat: '24h',
          reducedAnimations: false,
          updatedAtUtc: '2020-01-01T00:00:00.000Z',
        });
        return;
      }
      if (method === 'PUT' || method === 'POST') {
        const body = (request.postDataJSON() as Record<string, unknown> | null) ?? {};
        await json(route, 200, {
          themeMode: body.themeMode ?? 'system',
          densityMode: body.densityMode ?? 'standard',
          defaultPage: body.defaultPage ?? '/dashboard',
          dateFormat: body.dateFormat ?? 'DD.MM.YYYY',
          timeFormat: body.timeFormat ?? '24h',
          reducedAnimations: body.reducedAnimations === true,
          updatedAtUtc: '2020-01-01T00:00:00.000Z',
        });
        return;
      }
    }

    if (
      (path === '/api/tenants/current' || path.endsWith('/tenants/current')) &&
      method === 'GET'
    ) {
      await json(route, 200, {
        id: DEMO_TENANT.id,
        slug: DEMO_TENANT.slug,
        name: DEMO_TENANT.name,
        licenseValid: true,
        licenseValidUntilUtc: '2099-12-31T00:00:00Z',
      });
      return;
    }

    if (path === '/api/admin/countries' && method === 'GET') {
      await json(route, 200, [
        {
          code: 'AT',
          name: 'Austria',
          currency: 'EUR',
          defaultLocale: 'de-DE',
          fiscalSystem: 'RKSV_AT',
          fiscalSystemLabel: 'RKSV',
          vatIdPattern: '^ATU\\d{8}$',
          fiscalSections: [
            {
              id: 'rksv',
              titleKey: 'tenants.create.fiscal.rksv.title',
              helperKey: 'tenants.create.fiscal.rksv.helper',
              flags: [{ name: 'Fiscal.RksvAt', enabled: true, locked: true }],
            },
          ],
          eInvoicingStandards: [],
          allowedVatRegimes: ['AT_RKSV_STANDARD', 'EU_REVERSE_CHARGE', 'EU_OSS', 'NON_EU'],
        },
        {
          code: 'DE',
          name: 'Germany',
          currency: 'EUR',
          defaultLocale: 'de-DE',
          fiscalSystem: 'KASSENSICHERHEIT_DE',
          fiscalSystemLabel: 'KassenSicherheit',
          vatIdPattern: '^DE\\d{9}$',
          fiscalSections: [
            {
              id: 'kassenSicherheit',
              titleKey: 'tenants.create.fiscal.kassenSicherheit.title',
              helperKey: 'tenants.create.fiscal.kassenSicherheit.helper',
              flags: [{ name: 'Fiscal.KassenSicherheitDe', enabled: true, locked: false }],
            },
          ],
          eInvoicingStandards: ['ZUGFERD', 'XRECHNUNG'],
          allowedVatRegimes: [
            'DE_USTG_STANDARD',
            'DE_KLEINUNTERNEHMER',
            'EU_REVERSE_CHARGE',
            'EU_OSS',
            'NON_EU',
          ],
        },
        {
          code: 'CH',
          name: 'Switzerland',
          currency: 'CHF',
          defaultLocale: 'de-CH',
          fiscalSystem: 'MWST_CH',
          fiscalSystemLabel: 'MWST',
          vatIdPattern: '^CHE-\\d{3}\\.\\d{3}\\.\\d{3}( (MWST|TVA|IVA))?$',
          fiscalSections: [
            {
              id: 'qrRechnung',
              titleKey: 'tenants.create.fiscal.qrRechnung.title',
              helperKey: 'tenants.create.fiscal.qrRechnung.helper',
              flags: [{ name: 'EInvoicing.QrRechnung', enabled: true, locked: false }],
            },
          ],
          eInvoicingStandards: ['QR_RECHNUNG'],
          allowedVatRegimes: ['CH_MWST_STANDARD', 'CH_KLEINUNTERNEHMER', 'NON_EU'],
        },
      ]);
      return;
    }

    if (path === '/api/admin/tenants/slug-availability' && method === 'GET') {
      const slug = url.searchParams.get('slug') ?? 'e2e-tenant';
      await json(route, 200, {
        normalizedSlug: slug,
        isValid: true,
        available: true,
      });
      return;
    }

    if (path === '/api/admin/tenants/slug-suggestions' && method === 'GET') {
      await json(route, 200, { suggestions: ['e2e-cafe', 'e2e-cafe-1'] });
      return;
    }

    if (path === '/api/admin/tenants' && method === 'GET') {
      // listAdminTenants() expects the paged shape ({ items, totalPages, ... }).
      await json(route, 200, {
        items: [{ ...DEMO_TENANT, createdAt: '2026-01-01T00:00:00Z' }],
        totalCount: 1,
        page: 1,
        pageSize: 100,
        totalPages: 1,
      });
      return;
    }

    if (path === '/api/admin/tenants' && method === 'POST') {
      const body = request.postDataJSON() as { name?: string; slug?: string; countryCode?: string };
      await json(route, 201, {
        ...DEMO_TENANT,
        id: '33333333-3333-4333-8333-333333333333',
        name: body.name ?? 'E2E Tenant',
        slug: body.slug ?? 'e2e-tenant',
        country: body.countryCode ?? 'AT',
      });
      return;
    }

    if (path === '/api/admin/users' && method === 'GET') {
      if (url.searchParams.get('type') === 'tenant') {
        await json(
          route,
          200,
          storedUsers.map((user) => ({
            userId: user.id,
            email: user.email,
            userName: user.userName,
            name: `${user.firstName} ${user.lastName}`.trim(),
            role: user.role,
            tenantId: DEMO_TENANT_ID,
            tenantSlug: DEMO_TENANT.slug,
            tenantName: DEMO_TENANT.name,
            isActive: true,
          }))
        );
        return;
      }
      await json(route, 200, []);
      return;
    }

    if (path === '/api/admin/users/username-suggestions' && method === 'GET') {
      const role = (url.searchParams.get('role') ?? 'Cashier').toLowerCase();
      await json(route, 200, {
        suggestedUsername: `${role}1`,
        availableNumbers: [1, 2, 3],
      });
      return;
    }

    if (path === '/api/UserManagement' && method === 'GET') {
      const role = url.searchParams.get('role');
      const items = storedUsers
        .filter((user) => !role || user.role === role)
        .map((user) => ({
          id: user.id,
          email: user.email,
          userName: user.userName,
          firstName: user.firstName,
          lastName: user.lastName,
          role: user.role,
          isActive: true,
        }));
      await json(route, 200, {
        items,
        pagination: { page: 1, pageSize: 20, totalCount: items.length, totalPages: 1 },
      });
      return;
    }

    if (path === '/api/admin/users' && method === 'POST') {
      const body = (request.postDataJSON() as StoredE2EUser | null) ?? {
        id: '',
        email: '',
        userName: '',
        firstName: '',
        lastName: '',
        role: 'Cashier',
      };
      const id = '44444444-4444-4444-8444-444444444444';
      rememberUser(body, id, 'cashier1');
      await json(route, 201, {
        id,
        email: body.email || 'new.user@example.com',
        userName: 'cashier1',
        generatedPassword: 'TempPass1!',
      });
      return;
    }

    if (/\/api\/admin\/tenants\/[^/]+\/users\/quick$/.test(path) && method === 'POST') {
      await json(route, 201, {
        userId: '55555555-5555-4555-8555-555555555555',
        email: 'quick.user@example.com',
        userName: 'cashier2',
        generatedPassword: 'QuickPass1!',
        forcePasswordChangeOnNextLogin: true,
        success: true,
        role: 'Cashier',
      });
      return;
    }

    if (/\/api\/admin\/tenants\/[^/]+\/users$/.test(path) && method === 'POST') {
      const body = (request.postDataJSON() as {
        email?: string;
        firstName?: string;
        lastName?: string;
        role?: string;
      } | null) ?? {};
      const id = '66666666-6666-4666-8666-666666666666';
      rememberUser(body, id, 'cashier1');
      await json(route, 201, {
        userId: id,
        id,
        email: body.email || 'tenant.user@example.com',
        userName: 'cashier1',
        generatedPassword: 'TenantPass1!',
        temporaryPassword: 'TenantPass1!',
        forcePasswordChangeOnNextLogin: true,
        success: true,
        role: body.role || 'Cashier',
      });
      return;
    }

    if (path === '/api/rksv/monatsbeleg/status-overview' && method === 'GET') {
      await json(route, 200, []);
      return;
    }

    if (path.startsWith('/api/rksv/monatsbeleg/status/') && method === 'GET') {
      await json(route, 200, {
        cashRegisterId: path.split('/').pop(),
        missingMonths: [],
        status: { missingMonths: [] },
      });
      return;
    }

    if (path === '/api/admin/activities/unread-count' && method === 'GET') {
      await json(route, 200, { unreadCount: 0 });
      return;
    }

    if (path === '/api/admin/activities' && method === 'GET') {
      await json(route, 200, { items: [], total: 0, limit: 50, offset: 0 });
      return;
    }

    if (path === '/api/admin/activities/notification-config' && method === 'GET') {
      await json(route, 200, {
        inAppEnabled: true,
        emailEnabled: false,
        emailRecipients: [],
        webhookEnabled: false,
        enabledEvents: {},
        severityThreshold: {},
      });
      return;
    }

    if (path === '/api/admin/activities/stream' && method === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'text/event-stream',
        body: ':\n\n',
      });
      return;
    }

    // Prefer empty arrays for unknown list GETs — `{}` breaks `.filter` / `.map` callers.
    if (method === 'GET') {
      const wantsArray =
        path.endsWith('s') ||
        path.includes('/list') ||
        path.includes('/overview') ||
        path.includes('/switcher');
      await json(route, 200, wantsArray ? [] : {});
      return;
    }

    await json(route, 200, { success: true });
  });
}
