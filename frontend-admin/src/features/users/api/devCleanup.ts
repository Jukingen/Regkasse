import { AXIOS_INSTANCE } from '@/lib/axios';

export type DevOrphanedUserCleanupResult = {
  message: string;
  deletedMemberships: number;
  deletedUsers: number;
};

export async function cleanupOrphanedDevUsers(): Promise<DevOrphanedUserCleanupResult> {
  const { data } = await AXIOS_INSTANCE.post<DevOrphanedUserCleanupResult>(
    '/api/dev/cleanup/orphaned-users'
  );
  return data;
}

export const loadTestUserCleanupConfirmation = 'DELETE-LOAD-TEST-USERS';

export type LoadTestUserCleanupSample = {
  userName: string;
  firstName: string | null;
  lastName: string | null;
  email: string | null;
  role: string;
  hasFiscalTrace: boolean;
  hasCustomerLink: boolean;
};

export type LoadTestUserCleanupPreview = {
  total: number;
  deletable: number;
  skippedFiscal: number;
  skippedCustomerLink: number;
  skippedRestrict: number;
  sample: LoadTestUserCleanupSample[];
};

export type LoadTestUserCleanupResult = {
  deleted: number;
  skippedFiscal: number;
  skippedCustomerLink: number;
  skippedRestrict: number;
};

export async function previewLoadTestUsers(): Promise<LoadTestUserCleanupPreview> {
  const { data } = await AXIOS_INSTANCE.get<LoadTestUserCleanupPreview>(
    '/api/dev/cleanup/load-test-users'
  );
  return data;
}

export async function deleteLoadTestUsers(): Promise<LoadTestUserCleanupResult> {
  const { data } = await AXIOS_INSTANCE.post<LoadTestUserCleanupResult>(
    '/api/dev/cleanup/load-test-users',
    { confirmation: loadTestUserCleanupConfirmation }
  );
  return data;
}

export const loadTestCashRegisterCleanupConfirmation = 'DELETE-LOAD-TEST-CASH-REGISTERS';

export type LoadTestCashRegisterCleanupSample = {
  registerNumber: string;
  dependentRows: number;
};

export type LoadTestCashRegisterCleanupPreview = {
  totalRegisters: number;
  totalDependentRows: number;
  sample: LoadTestCashRegisterCleanupSample[];
};

export type LoadTestCashRegisterCleanupResult = {
  deletedRegisters: number;
  deletedDependentRows: number;
};

export async function previewLoadTestCashRegisters(): Promise<LoadTestCashRegisterCleanupPreview> {
  const { data } = await AXIOS_INSTANCE.get<LoadTestCashRegisterCleanupPreview>(
    '/api/dev/cleanup/load-test-cash-registers'
  );
  return data;
}

export async function deleteLoadTestCashRegisters(): Promise<LoadTestCashRegisterCleanupResult> {
  const { data } = await AXIOS_INSTANCE.post<LoadTestCashRegisterCleanupResult>(
    '/api/dev/cleanup/load-test-cash-registers',
    { confirmation: loadTestCashRegisterCleanupConfirmation }
  );
  return data;
}

export const orphanedTseDeviceCleanupConfirmation = 'DELETE-ORPHANED-TSE-DEVICES';

export type OrphanedTseDeviceSample = {
  id: string;
  name: string;
};

export type OrphanedTseDeviceCleanupPreview = {
  orphanedDevices: number;
  orphanedHealthSamples: number;
  sample: OrphanedTseDeviceSample[];
};

export type OrphanedTseDeviceCleanupResult = {
  deletedDevices: number;
  deletedHealthSamples: number;
};

export async function previewOrphanedTseDevices(): Promise<OrphanedTseDeviceCleanupPreview> {
  const { data } = await AXIOS_INSTANCE.get<OrphanedTseDeviceCleanupPreview>(
    '/api/dev/cleanup/orphaned-tse-devices'
  );
  return data;
}

export async function deleteOrphanedTseDevices(): Promise<OrphanedTseDeviceCleanupResult> {
  const { data } = await AXIOS_INSTANCE.post<OrphanedTseDeviceCleanupResult>(
    '/api/dev/cleanup/orphaned-tse-devices',
    { confirmation: orphanedTseDeviceCleanupConfirmation }
  );
  return data;
}

export const loadTestTenantCleanupConfirmation = 'DELETE-LOAD-TEST-TENANTS';

export type LoadTestTenantCleanupSample = {
  slug: string;
  name: string;
};

export type LoadTestTenantCleanupPreview = {
  totalTenants: number;
  registers: number;
  users: number;
  sample: LoadTestTenantCleanupSample[];
};

export type LoadTestTenantCleanupResult = {
  deletedTenants: number;
  deletedUsers: number;
  deletedRegisters: number;
  skippedSharedUsers: number;
};

export async function previewLoadTestTenants(): Promise<LoadTestTenantCleanupPreview> {
  const { data } = await AXIOS_INSTANCE.get<LoadTestTenantCleanupPreview>(
    '/api/dev/cleanup/load-test-tenants'
  );
  return data;
}

export async function deleteLoadTestTenants(): Promise<LoadTestTenantCleanupResult> {
  const { data } = await AXIOS_INSTANCE.post<LoadTestTenantCleanupResult>(
    '/api/dev/cleanup/load-test-tenants',
    { confirmation: loadTestTenantCleanupConfirmation }
  );
  return data;
}
