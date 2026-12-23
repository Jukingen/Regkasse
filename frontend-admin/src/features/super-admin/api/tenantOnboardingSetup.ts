import { AXIOS_INSTANCE } from '@/lib/axios';

export type TenantOnboardingCashier = {
  userId: string;
  email: string;
  userName: string;
};

export type TenantOnboardingSetupStatus = {
  tenantId: string;
  name: string;
  slug: string;
  country: string;
  verticalProfileId?: string | null;
  companyComplete: boolean;
  companyName: string;
  companyAddress: string;
  companyTaxNumber: string;
  companyVatNumber?: string | null;
  thankYouMessage?: string | null;
  cashRegisterId?: string | null;
  cashRegisterNumber?: string | null;
  registerStatus?: string | null;
  assignedUserId?: string | null;
  startbelegCreatedAt?: string | null;
  rksvRequired: boolean;
  cashiers: TenantOnboardingCashier[];
};

export type TenantOnboardingCompanySettings = {
  companyName: string;
  companyAddress: string;
  companyTaxNumber: string;
  companyVatNumber?: string | null;
  companyPhone?: string | null;
  companyEmail?: string | null;
  thankYouMessage?: string | null;
  country: string;
  currency: string;
  language: string;
  timeZone: string;
  finanzOnlineUsername?: string | null;
  finanzOnlineConfigured: boolean;
};

export type UpdateTenantOnboardingCompanySettings = {
  companyName: string;
  companyAddress: string;
  companyTaxNumber: string;
  companyVatNumber?: string | null;
  companyPhone?: string | null;
  companyEmail?: string | null;
  thankYouMessage?: string | null;
  finanzOnlineUsername?: string | null;
  finanzOnlinePassword?: string | null;
};

export type TenantOnboardingPosUi = {
  storno: boolean;
  voucher: boolean;
  cartPosition: string;
};

export type TenantOnboardingFiskalyCredentials = {
  configured: boolean;
  isActive: boolean;
  apiKeyHint?: string | null;
  scuId?: string | null;
  environment?: string | null;
};

const base = (tenantId: string) => `/api/admin/tenants/${tenantId}`;

export async function getTenantOnboardingSetupStatus(
  tenantId: string
): Promise<TenantOnboardingSetupStatus> {
  const { data } = await AXIOS_INSTANCE.get<TenantOnboardingSetupStatus>(
    `${base(tenantId)}/onboarding-setup`
  );
  return data;
}

export async function getTenantOnboardingCompanySettings(
  tenantId: string
): Promise<TenantOnboardingCompanySettings> {
  const { data } = await AXIOS_INSTANCE.get<TenantOnboardingCompanySettings>(
    `${base(tenantId)}/company-settings`
  );
  return data;
}

export async function updateTenantOnboardingCompanySettings(
  tenantId: string,
  body: UpdateTenantOnboardingCompanySettings
): Promise<TenantOnboardingCompanySettings> {
  const { data } = await AXIOS_INSTANCE.put<TenantOnboardingCompanySettings>(
    `${base(tenantId)}/company-settings`,
    body
  );
  return data;
}

export async function assignTenantOnboardingRegister(
  tenantId: string,
  registerId: string,
  userId: string
): Promise<unknown> {
  const { data } = await AXIOS_INSTANCE.post(
    `${base(tenantId)}/cash-registers/${registerId}/assign`,
    { userId }
  );
  return data;
}

export async function createTenantOnboardingStartbeleg(
  tenantId: string,
  cashRegisterId: string,
  reason: string
): Promise<unknown> {
  const { data } = await AXIOS_INSTANCE.post(`${base(tenantId)}/rksv/startbeleg`, {
    cashRegisterId,
    reason,
  });
  return data;
}

export async function openTenantOnboardingRegister(
  tenantId: string,
  registerId: string,
  openingBalance: number
): Promise<unknown> {
  const { data } = await AXIOS_INSTANCE.post(
    `${base(tenantId)}/cash-registers/${registerId}/open`,
    { openingBalance }
  );
  return data;
}

export async function getTenantOnboardingPosUi(tenantId: string): Promise<TenantOnboardingPosUi> {
  const { data } = await AXIOS_INSTANCE.get<TenantOnboardingPosUi>(`${base(tenantId)}/pos-ui`);
  return data;
}

export async function updateTenantOnboardingPosUi(
  tenantId: string,
  body: TenantOnboardingPosUi
): Promise<TenantOnboardingPosUi> {
  const { data } = await AXIOS_INSTANCE.put<TenantOnboardingPosUi>(`${base(tenantId)}/pos-ui`, body);
  return data;
}

export async function putTenantOnboardingFiskalyCredentials(
  tenantId: string,
  body: { apiKey?: string; apiSecret?: string; scuId?: string; environment?: string }
): Promise<TenantOnboardingFiskalyCredentials> {
  const { data } = await AXIOS_INSTANCE.put<TenantOnboardingFiskalyCredentials>(
    `${base(tenantId)}/fiskaly-credentials`,
    body
  );
  return data;
}
