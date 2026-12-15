'use client';

import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';

import type { CashRegister } from '@/api/generated/model';
import {
  type ListAdminCashRegistersParams,
  adminCashRegisterListQueryKey,
  listAdminCashRegisters,
  toEnhancedCashRegister,
} from '@/features/cash-registers/api/cashRegisters';
import type { EnhancedCashRegister } from '@/features/cash-registers/types/enhancedCashRegister';
import {
  isDecommissionedRegister,
  rawRegisterStatus,
} from '@/features/cash-registers/utils/registerStatus';

export type UseAdminCashRegisterListOptions = {
  tenantId?: string;
  /** Super Admin without tenantId loads all mandants. */
  allowAllTenants?: boolean;
  /** Tenant Manager: omit tenantId and let the API resolve the JWT tenant. */
  allowTenantScopedDefault?: boolean;
  page?: number;
  pageSize?: number;
  excludeDecommissioned?: boolean;
  /** Omit `LT-*` and `K6-*` load-test registers on the server. */
  excludeLoadTest?: boolean;
  enabled?: boolean;
  /** Poll list for offline queue / sync updates (default 30s when enabled). */
  pollIntervalMs?: number;
};

export function useAdminCashRegisterList(options: UseAdminCashRegisterListOptions) {
  const {
    tenantId,
    allowAllTenants = false,
    allowTenantScopedDefault = false,
    page = 1,
    pageSize = 100,
    excludeDecommissioned = true,
    excludeLoadTest = false,
    enabled = true,
    pollIntervalMs = 30_000,
  } = options;

  const listParams = useMemo((): ListAdminCashRegistersParams | null => {
    const excludeStatus = excludeDecommissioned ? 'Decommissioned' : undefined;
    const shared = { page, pageSize, excludeStatus, excludeLoadTest };
    if (tenantId) {
      return { tenantId, ...shared };
    }
    if (allowAllTenants) {
      return { ...shared, listScope: 'all' };
    }
    if (allowTenantScopedDefault) {
      return { ...shared, listScope: 'jwt' };
    }
    return null;
  }, [
    allowAllTenants,
    allowTenantScopedDefault,
    excludeDecommissioned,
    excludeLoadTest,
    page,
    pageSize,
    tenantId,
  ]);

  const query = useQuery({
    queryKey: adminCashRegisterListQueryKey(listParams ?? undefined),
    queryFn: () => listAdminCashRegisters(listParams!),
    enabled: enabled && listParams != null,
    staleTime: 15_000,
    refetchInterval: enabled && listParams != null ? pollIntervalMs : false,
  });

  const registers = useMemo(() => {
    const items = (query.data?.items ?? []).map(toEnhancedCashRegister);
    if (!excludeDecommissioned) {
      return items;
    }
    return items.filter(
      (row) => !isDecommissionedRegister(rawRegisterStatus(row as unknown as CashRegister))
    );
  }, [excludeDecommissioned, query.data?.items]);

  return {
    registers,
    totalCount: query.data?.totalCount ?? 0,
    isLoading: query.isLoading,
    isFetching: query.isFetching,
    error: query.error,
    refetch: query.refetch,
  };
}
