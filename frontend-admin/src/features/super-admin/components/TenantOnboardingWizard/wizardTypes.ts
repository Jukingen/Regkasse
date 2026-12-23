export const TENANT_ONBOARDING_WIZARD_STEPS = [
  'country',
  'tenant',
  'company',
  'vertical',
  'cashier',
  'startbeleg',
  'optional',
  'summary',
] as const;

export type TenantOnboardingWizardStepId = (typeof TENANT_ONBOARDING_WIZARD_STEPS)[number];

export type TenantOnboardingWizardDraft = {
  countryCode: string;
  vatRegime: string;
  name: string;
  slug: string;
  email: string;
  phone?: string;
  address?: string;
  grantTrialLicense: boolean;
  trialDurationDays: 14 | 30 | 60 | 90;
  importDemoProducts: boolean;
  companyName: string;
  companyAddress: string;
  companyTaxNumber: string;
  companyVatNumber?: string;
  thankYouMessage?: string;
  profileId: string;
  cashierEmail: string;
  cashierUserName?: string;
  openingBalance: number;
  startbelegReason: string;
  posStorno: boolean;
  posVoucher: boolean;
  cartPosition: 'left' | 'right';
  fiskalyApiKey?: string;
  fiskalyApiSecret?: string;
  fiskalyScuId?: string;
  finanzOnlineUsername?: string;
  finanzOnlinePassword?: string;
};

export const TENANT_ONBOARDING_DRAFT_DEFAULTS: TenantOnboardingWizardDraft = {
  countryCode: '',
  vatRegime: '',
  name: '',
  slug: '',
  email: '',
  grantTrialLicense: true,
  trialDurationDays: 14,
  importDemoProducts: true,
  companyName: '',
  companyAddress: '',
  companyTaxNumber: '',
  profileId: 'gastronomy',
  cashierEmail: '',
  openingBalance: 0,
  startbelegReason: 'Onboarding Startbeleg',
  posStorno: true,
  posVoucher: true,
  cartPosition: 'left',
};

export function apiErrorMessage(error: unknown, fallback: string): string {
  if (error && typeof error === 'object' && 'response' in error) {
    const data = (error as { response?: { data?: { message?: string } } }).response?.data;
    if (data?.message) return data.message;
  }
  if (error instanceof Error && error.message) return error.message;
  return fallback;
}
