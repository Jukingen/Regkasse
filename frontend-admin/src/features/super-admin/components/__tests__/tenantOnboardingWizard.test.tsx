/**
 * Tenant POS onboarding wizard: steps, navigation, validation, create+redirect, skip optional.
 */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import '@testing-library/jest-dom';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import React from 'react';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

import type { CountryProfileSummaryDto } from '@/api/generated/model';
import { TenantOnboardingWizard } from '@/features/super-admin/components/TenantOnboardingWizard/TenantOnboardingWizard';
import { I18nProvider } from '@/i18n';

const TENANT_ID = '22222222-2222-2222-2222-222222222222';
const REGISTER_ID = '33333333-3333-3333-3333-333333333333';

const {
  mockPush,
  mockReplace,
  mockNotifySuccess,
  mockCreateAdminTenant,
  mockCheckSlug,
  mockGetAdminTenantById,
  mockGetStatus,
  mockUpdateCompany,
  mockPutVertical,
  mockCreateUser,
  mockAssign,
  mockStartbeleg,
  mockOpen,
  mockPutPosUi,
} = vi.hoisted(() => ({
  mockPush: vi.fn(),
  mockReplace: vi.fn(),
  mockNotifySuccess: vi.fn(),
  mockCreateAdminTenant: vi.fn(),
  mockCheckSlug: vi.fn(async (slug: string) => ({
    normalizedSlug: slug,
    isValid: true,
    available: true,
  })),
  mockGetAdminTenantById: vi.fn(),
  mockGetStatus: vi.fn(),
  mockUpdateCompany: vi.fn(),
  mockPutVertical: vi.fn(),
  mockCreateUser: vi.fn(),
  mockAssign: vi.fn(),
  mockStartbeleg: vi.fn(),
  mockOpen: vi.fn(),
  mockPutPosUi: vi.fn(),
}));

const COUNTRIES: CountryProfileSummaryDto[] = [
  {
    code: 'AT',
    name: 'Austria',
    currency: 'EUR',
    defaultLocale: 'de-DE',
    fiscalSystem: 'RKSV_AT',
    eInvoicingStandards: [],
    allowedVatRegimes: ['AT_RKSV_STANDARD'],
  },
];

const STATUS = {
  tenantId: TENANT_ID,
  name: 'Café Beispiel',
  slug: 'cafe-beispiel',
  country: 'AT',
  verticalProfileId: 'gastronomy',
  companyComplete: false,
  companyName: '',
  companyAddress: '',
  companyTaxNumber: '',
  cashRegisterId: REGISTER_ID,
  cashRegisterNumber: 'KASSE-001',
  registerStatus: 'Closed',
  rksvRequired: true,
  cashiers: [],
};

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: mockPush, replace: mockReplace }),
}));

vi.mock('@/hooks/useNotify', () => ({
  useNotify: () => ({ success: mockNotifySuccess, error: vi.fn() }),
}));

vi.mock('@/hooks/useDebounce', () => ({
  useDebounce: <T,>(value: T) => value,
}));

vi.mock('@/features/tenancy/hooks/useCountries', () => ({
  useCountries: () => ({ data: COUNTRIES, isLoading: false }),
}));

vi.mock('@/features/settings/hooks/useCountryVatIdValidation', () => ({
  useCountryVatIdValidation: () => ({
    rules: [],
    country: 'AT',
    pattern: null,
    isValid: () => true,
  }),
}));

vi.mock('@/features/super-admin/api/adminTenants', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/features/super-admin/api/adminTenants')>();
  return {
    ...actual,
    createAdminTenant: (...args: unknown[]) => mockCreateAdminTenant(...args),
    getAdminTenantById: (...args: unknown[]) => mockGetAdminTenantById(...args),
    checkAdminTenantSlugAvailability: (...args: unknown[]) => mockCheckSlug(...args),
    getAdminTenantSlugSuggestions: vi.fn(async () => []),
  };
});

vi.mock('@/features/super-admin/api/tenantOnboardingSetup', () => ({
  getTenantOnboardingSetupStatus: (...args: unknown[]) => mockGetStatus(...args),
  updateTenantOnboardingCompanySettings: (...args: unknown[]) => mockUpdateCompany(...args),
  getTenantOnboardingCompanySettings: vi.fn(async () => ({
    companyName: 'Café Beispiel',
    companyAddress: 'Teststrasse 1',
    companyTaxNumber: 'ATU12345678',
  })),
  assignTenantOnboardingRegister: (...args: unknown[]) => mockAssign(...args),
  createTenantOnboardingStartbeleg: (...args: unknown[]) => mockStartbeleg(...args),
  openTenantOnboardingRegister: (...args: unknown[]) => mockOpen(...args),
  updateTenantOnboardingPosUi: (...args: unknown[]) => mockPutPosUi(...args),
  putTenantOnboardingFiskalyCredentials: vi.fn(),
}));

vi.mock('@/features/super-admin/api/tenantUsers', () => ({
  createTenantUser: (...args: unknown[]) => mockCreateUser(...args),
}));

vi.mock('@/api/generated/admin/admin', () => ({
  putApiAdminTenantsTenantIdVerticalProfile: (...args: unknown[]) => mockPutVertical(...args),
}));

function renderWizard(tenantId?: string) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false, refetchOnWindowFocus: false },
      mutations: { retry: false },
    },
  });
  render(
    <QueryClientProvider client={queryClient}>
      <I18nProvider>
        <TenantOnboardingWizard tenantId={tenantId} />
      </I18nProvider>
    </QueryClientProvider>
  );
}

async function clickNext(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByTestId('onboarding-next'));
}

beforeAll(() => {
  class ResizeObserverMock {
    observe() {}
    unobserve() {}
    disconnect() {}
  }
  vi.stubGlobal('ResizeObserver', ResizeObserverMock);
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

describe('TenantOnboardingWizard', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockGetStatus.mockResolvedValue(STATUS);
    mockGetAdminTenantById.mockResolvedValue({
      id: TENANT_ID,
      name: 'Café Beispiel',
      slug: 'cafe-beispiel',
      email: 'chef@cafe-beispiel.at',
      country: 'AT',
      address: 'Teststrasse 1',
      status: 'active',
      isActive: true,
      createdAt: '2026-12-23T00:00:00.000Z',
    });
    mockCreateAdminTenant.mockResolvedValue({
      id: TENANT_ID,
      name: 'Café Beispiel',
      slug: 'cafe-beispiel',
      email: 'chef@cafe-beispiel.at',
      address: 'Teststrasse 1',
      status: 'active',
      isActive: true,
      createdAt: '2026-12-23T00:00:00.000Z',
      provisioning: {
        cashRegisterId: REGISTER_ID,
        cashRegisterNumber: 'KASSE-001',
        adminUserId: 'admin-1',
        adminEmail: 'chef@cafe-beispiel.at',
        generatedPassword: 'Once-Secret-1',
        categoryId: 'cat-1',
        productIds: [],
      },
    });
    mockUpdateCompany.mockResolvedValue({});
    mockPutVertical.mockResolvedValue({});
    mockCreateUser.mockResolvedValue({
      userId: 'cashier-1',
      email: 'kasse@cafe-beispiel.at',
      userName: 'kasse',
      generatedPassword: 'Cashier-Secret-1',
      forcePasswordChangeOnNextLogin: true,
      success: true,
    });
    mockAssign.mockResolvedValue({});
    mockStartbeleg.mockResolvedValue({});
    mockOpen.mockResolvedValue({});
    mockPutPosUi.mockResolvedValue({});
    mockCheckSlug.mockImplementation(async (slug: string) => ({
      normalizedSlug: slug,
      isValid: true,
      available: true,
    }));
  });

  afterEach(() => {
    sessionStorage.clear();
  });

  it('renders all mandatory and optional step titles', async () => {
    renderWizard();
    expect(await screen.findByTestId('tenant-onboarding-wizard')).toBeInTheDocument();
    expect(screen.getByText('Land / Fiskalregime')).toBeInTheDocument();
    expect(screen.getByText('Mandant + Manager')).toBeInTheDocument();
    expect(screen.getByText('Firma / Beleg')).toBeInTheDocument();
    expect(screen.getByText('Branchenprofil')).toBeInTheDocument();
    expect(screen.getByText('Kassierer + Kasse')).toBeInTheDocument();
    expect(screen.getByText('Startbeleg + Öffnung')).toBeInTheDocument();
    expect(screen.getByText('Optional')).toBeInTheDocument();
    expect(screen.getByTestId('onboarding-step-country')).toBeInTheDocument();
  });

  it('navigates forward and back between country and tenant steps', async () => {
    const user = userEvent.setup();
    renderWizard();
    await waitFor(() => expect(screen.getAllByRole('combobox').length).toBeGreaterThan(0));
    await clickNext(user);
    expect(await screen.findByTestId('onboarding-step-tenant')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Zurück' }));
    expect(await screen.findByTestId('onboarding-step-country')).toBeInTheDocument();
  });

  it('blocks the company step until required fields are filled', async () => {
    const user = userEvent.setup();
    renderWizard(TENANT_ID);
    expect(await screen.findByTestId('onboarding-step-company')).toBeInTheDocument();
    await waitFor(() => expect(mockGetStatus).toHaveBeenCalled());
    await user.clear(await screen.findByLabelText('Firmenname'));
    await user.clear(screen.getByLabelText('Firmenadresse'));
    await user.clear(screen.getByLabelText('Steuernummer / UID'));
    await clickNext(user);
    expect(await screen.findByText('Firmenname ist erforderlich.')).toBeInTheDocument();
    expect(mockUpdateCompany).not.toHaveBeenCalled();
  });

  it('creates the tenant, completes mandatory steps, skips optional, and redirects', async () => {
    const user = userEvent.setup({ delay: null });
    renderWizard();
    await waitFor(() => expect(screen.getAllByRole('combobox').length).toBeGreaterThan(0));
    await clickNext(user);

    await user.type(screen.getByPlaceholderText('Café Beispiel'), 'Café Beispiel');
    await user.type(
      screen.getByPlaceholderText('geschaeftsfuehrer@cafe-beispiel.at'),
      'chef@cafe-beispiel.at'
    );
    const slug = screen.getByPlaceholderText('cafe-beispiel');
    await user.clear(slug);
    await user.type(slug, 'cafe-beispiel');
    await waitFor(() => expect(mockCheckSlug).toHaveBeenCalled());
    await screen.findByText('Verfügbar');
    await clickNext(user);

    await waitFor(() => expect(mockCreateAdminTenant).toHaveBeenCalled());
    expect(mockReplace).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/onboarding`);
    expect(await screen.findByTestId('onboarding-step-company')).toBeInTheDocument();
    await waitFor(() => expect(mockGetStatus).toHaveBeenCalled());

    const companyName = await screen.findByLabelText('Firmenname');
    await user.clear(companyName);
    await user.type(companyName, 'Café Beispiel');
    await user.type(screen.getByLabelText('Firmenadresse'), 'Teststrasse 1');
    await user.type(screen.getByLabelText('Steuernummer / UID'), 'ATU12345678');
    await clickNext(user);
    await waitFor(() => expect(mockUpdateCompany).toHaveBeenCalled());

    expect(await screen.findByTestId('onboarding-step-vertical')).toBeInTheDocument();
    await clickNext(user);
    await waitFor(() => expect(mockPutVertical).toHaveBeenCalled());

    expect(await screen.findByTestId('onboarding-step-cashier')).toBeInTheDocument();
    await user.type(screen.getByLabelText('Kassierer E-Mail'), 'kasse@cafe-beispiel.at');
    await clickNext(user);
    await waitFor(() => expect(mockCreateUser).toHaveBeenCalled());
    expect(mockAssign).toHaveBeenCalledWith(TENANT_ID, REGISTER_ID, 'cashier-1');

    expect(await screen.findByTestId('onboarding-step-startbeleg')).toBeInTheDocument();
    await clickNext(user);
    await waitFor(() => expect(mockStartbeleg).toHaveBeenCalled());
    expect(mockOpen).toHaveBeenCalled();

    expect(await screen.findByTestId('onboarding-step-optional')).toBeInTheDocument();
    await user.click(screen.getByTestId('onboarding-skip'));
    expect(await screen.findByTestId('onboarding-step-summary')).toBeInTheDocument();
    expect(mockPutPosUi).not.toHaveBeenCalled();

    await user.click(screen.getByTestId('onboarding-finish'));
    expect(mockNotifySuccess).toHaveBeenCalled();
    expect(mockPush).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}`);
  }, 60_000);
});
