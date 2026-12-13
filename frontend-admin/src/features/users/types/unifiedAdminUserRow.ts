import type { TenantUserRow } from '@/features/users/api/users';
import type { UserInfo } from '@/features/users/api/usersGateway';

export type UnifiedAdminUserType = 'Platform' | 'Tenant';

export type UnifiedAdminUserOtherTenant = {
  tenantId: string;
  tenantName: string;
  tenantSlug: string;
};

export type UnifiedAdminUserRow = {
  key: string;
  kind: 'platform' | 'tenant';
  userType: UnifiedAdminUserType;
  userId: string;
  name: string;
  email: string;
  role: string;
  isActive: boolean;
  isPending?: boolean;
  lastLoginAt?: string | null;
  twoFactorEnabled?: boolean;
  tenantId?: string;
  tenantSlug: string;
  tenantName: string;
  /** Additional active memberships beyond the primary tenant (SuperAdmin global list). */
  otherTenants?: UnifiedAdminUserOtherTenant[];
  isOwner?: boolean;
  user: UserInfo;
  row?: TenantUserRow;
};
