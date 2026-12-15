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
  sample: LoadTestUserCleanupSample[];
};

export type LoadTestUserCleanupResult = {
  deleted: number;
  skippedFiscal: number;
  skippedCustomerLink: number;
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
