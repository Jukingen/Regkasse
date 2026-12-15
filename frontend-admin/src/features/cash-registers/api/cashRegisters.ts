import type { CashRegister } from '@/api/generated/model';
import type {
  CashRegisterDeviceInfo,
  CashRegisterTseHealthResponse,
  EnhancedCashRegister,
  TseHealthStatus,
} from '@/features/cash-registers/types/enhancedCashRegister';
import { customInstance } from '@/lib/axios';

export type CashRegisterCapabilities = {
  allowHardDelete: boolean;
  decommissionViaSchlussbeleg: boolean;
};

export type DecommissionCashRegisterRequest = {
  reason?: string | null;
};

export type DecommissionCashRegisterResponse = {
  cashRegisterId: string;
  paymentId: string;
  receiptId: string;
  receiptNumber: string;
  message: string;
};

export type HardDeleteCashRegisterRequest = {
  confirmPhrase: string;
};

export type CreateCashRegisterRequest = {
  registerNumber: string;
  location: string;
  tenantId?: string | null;
};

export type CreateCashRegisterResponse = {
  message: string;
  register: CashRegister;
};

export const cashRegisterListQueryKey = ['cash-registers'] as const;

/** Admin FA projection from `GET /api/admin/cash-registers`. */
export type AdminCashRegisterListItem = {
  id: string;
  tenantId: string;
  tenantName?: string | null;
  tenantSlug?: string | null;
  registerNumber: string;
  location: string;
  status: number;
  startingBalance?: number;
  currentBalance?: number;
  lastBalanceUpdate?: string;
  currentUserId?: string | null;
  currentCashierName?: string | null;
  currentCashierUserName?: string | null;
  currentCashierEmail?: string | null;
  /** Admin-managed cashier assignment — scopes who sees this register in the POS picker. */
  assignedUserId?: string | null;
  assignedUserName?: string | null;
  isActive?: boolean;
  isDefaultForTenant?: boolean;
  decommissionedAtUtc?: string | null;
  decommissionReason?: string | null;
  createdAt?: string;
  createdBy?: string | null;
  updatedAt?: string | null;
  updatedBy?: string | null;
  lastMonatsbelegUtc?: string | null;
  lastJahresbelegUtc?: string | null;
  /** UTC ISO when Startbeleg was recorded; null/undefined when not created. */
  startbelegCreatedAtUtc?: string | null;
  tseHealthStatus?: TseHealthStatus | string | null;
  offlineQueueCount?: number;
  lastSyncAtUtc?: string | null;
  deviceInfo?: CashRegisterDeviceInfo | null;
};

export type AdminCashRegisterPagedResult = {
  items: AdminCashRegisterListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
};

export type ListAdminCashRegistersParams = {
  tenantId?: string;
  excludeStatus?: string;
  /** Omit `LT-*` and `K6-*` load-test registers. */
  excludeLoadTest?: boolean;
  page?: number;
  pageSize?: number;
  /**
   * Cache-scope marker when `tenantId` is omitted:
   * - `jwt` — Manager: API resolves tenant from JWT
   * - `all` — Super Admin: platform-wide list
   */
  listScope?: 'jwt' | 'all';
};

export const adminCashRegisterListQueryKey = (params?: ListAdminCashRegistersParams) =>
  [
    'admin',
    'cash-registers',
    'list',
    params?.tenantId ?? (params?.listScope === 'jwt' ? '__jwt__' : '__all__'),
    params?.excludeStatus ?? '__none__',
    params?.excludeLoadTest === true ? 'exclude-load-test' : 'include-load-test',
    params?.page ?? 1,
    params?.pageSize ?? 100,
  ] as const;

export const cashRegisterByTenantQueryKey = (tenantId?: string) =>
  ['cash-registers', 'by-tenant', tenantId ?? '__none__'] as const;

export const adminCashRegisterDetailQueryKey = (id: string) =>
  ['admin', 'cash-registers', 'detail', id] as const;

/** Single register via `GET /api/admin/cash-registers/{id}`. Cross-tenant → HTTP 404. */
export async function getAdminCashRegisterById(id: string): Promise<AdminCashRegisterListItem> {
  const trimmed = id.trim();
  return customInstance<AdminCashRegisterListItem>({
    url: `/api/admin/cash-registers/${encodeURIComponent(trimmed)}`,
    method: 'GET',
  });
}

/** Map admin list DTO onto CashRegister/Enhanced shape used by FA table + detail UI. */
export function toEnhancedCashRegister(row: AdminCashRegisterListItem): EnhancedCashRegister {
  const startbeleg =
    typeof row.startbelegCreatedAtUtc === 'string' && row.startbelegCreatedAtUtc.trim()
      ? row.startbelegCreatedAtUtc.trim()
      : null;

  return {
    ...(row as unknown as EnhancedCashRegister),
    startbelegCreatedAt: startbeleg,
    startbelegCreatedAtUtc: startbeleg,
    lastMonatsbelegUtc: row.lastMonatsbelegUtc ?? null,
    lastJahresbelegUtc: row.lastJahresbelegUtc ?? null,
    tenantId: row.tenantId,
    tenantName: row.tenantName ?? null,
    tenantSlug: row.tenantSlug ?? null,
    tseHealthStatus: row.tseHealthStatus ?? null,
    offlineQueueCount: row.offlineQueueCount,
    lastSyncAtUtc: row.lastSyncAtUtc ?? null,
    currentCashierName: row.currentCashierName ?? null,
    currentCashierUserName: row.currentCashierUserName ?? null,
    currentCashierEmail: row.currentCashierEmail ?? null,
    assignedUserId: row.assignedUserId ?? null,
    assignedUserName: row.assignedUserName ?? null,
    deviceInfo: row.deviceInfo ?? null,
  };
}

export async function listCashRegistersByTenant(): Promise<AdminCashRegisterListItem[]> {
  const data = await customInstance<AdminCashRegisterListItem[]>({
    url: '/api/admin/cash-registers/by-tenant',
    method: 'GET',
  });
  return data ?? [];
}

export async function listAdminCashRegisters(
  params?: ListAdminCashRegistersParams
): Promise<AdminCashRegisterPagedResult> {
  const data = await customInstance<{
    items?: AdminCashRegisterListItem[];
    totalCount?: number;
    page?: number;
    pageSize?: number;
    totalPages?: number;
  }>({
    url: '/api/admin/cash-registers',
    method: 'GET',
    params: {
      tenantId: params?.tenantId,
      excludeStatus: params?.excludeStatus,
      excludeLoadTest: params?.excludeLoadTest === true ? true : undefined,
      page: params?.page ?? 1,
      pageSize: params?.pageSize ?? 100,
    },
  });

  return {
    items: data.items ?? [],
    totalCount: data.totalCount ?? 0,
    page: data.page ?? 1,
    pageSize: data.pageSize ?? 100,
    totalPages: data.totalPages ?? 0,
  };
}

export async function createCashRegister(
  body: CreateCashRegisterRequest
): Promise<CreateCashRegisterResponse> {
  return customInstance<CreateCashRegisterResponse>({
    url: '/api/admin/cash-registers',
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    data: body,
  });
}

export async function getCashRegisterCapabilities(): Promise<CashRegisterCapabilities> {
  const data = await customInstance<{
    allowHardDelete?: boolean;
    decommissionViaSchlussbeleg?: boolean;
  }>({
    url: '/api/admin/cash-registers/capabilities',
    method: 'GET',
  });
  return {
    allowHardDelete: data.allowHardDelete === true,
    decommissionViaSchlussbeleg: data.decommissionViaSchlussbeleg !== false,
  };
}

/** RKSV Schlussbeleg + Decommissioned status (audit logged server-side). */
export async function decommissionCashRegister(
  id: string,
  body: DecommissionCashRegisterRequest
): Promise<DecommissionCashRegisterResponse> {
  return customInstance<DecommissionCashRegisterResponse>({
    url: `/api/admin/cash-registers/${id}/decommission`,
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    data: body,
  });
}

export async function hardDeleteCashRegister(
  id: string,
  body: HardDeleteCashRegisterRequest
): Promise<void> {
  await customInstance<void>({
    url: `/api/admin/cash-registers/${id}`,
    method: 'DELETE',
    headers: { 'Content-Type': 'application/json' },
    data: body,
  });
}

export async function getCashRegisterTseHealth(id: string): Promise<CashRegisterTseHealthResponse> {
  return customInstance<CashRegisterTseHealthResponse>({
    url: `/api/admin/cash-registers/${id}/tse-health`,
    method: 'GET',
  });
}

export type OpenCashRegisterRequest = {
  openingBalance: number;
};

export type CloseCashRegisterRequest = {
  closingBalance: number;
};

/** FA shift open — requires cash_register.manage (admin JWT strips shift.open). */
export async function openCashRegister(
  id: string,
  body: OpenCashRegisterRequest = { openingBalance: 0 }
): Promise<unknown> {
  return customInstance<unknown>({
    url: `/api/admin/cash-registers/${id}/open`,
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    data: body,
  });
}

/** FA shift close — requires cash_register.manage (admin JWT strips shift.close). */
export async function closeCashRegister(
  id: string,
  body: CloseCashRegisterRequest
): Promise<unknown> {
  return customInstance<unknown>({
    url: `/api/admin/cash-registers/${id}/close`,
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    data: body,
  });
}

/**
 * Sets (or clears, with `null`) the cashier this register is reserved for — requires `cash_register.manage`.
 * Assignment only scopes POS visibility; it does not grant or revoke payment rights, which stay tied to the open shift.
 */
export async function assignCashRegisterUser(
  id: string,
  userId: string | null
): Promise<AdminCashRegisterListItem> {
  return customInstance<AdminCashRegisterListItem>({
    url: `/api/admin/cash-registers/${encodeURIComponent(id.trim())}/assign`,
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    data: { userId },
  });
}
