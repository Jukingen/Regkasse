import { customInstance } from '@/lib/axios';

export const POS_PIN_ACTIONS = [
  'nullbeleg',
  'startbeleg',
  'tagesbeleg',
  'monatsbeleg',
  'jahresbeleg',
  'specialReceiptsView',
  'cashDrawerOpen',
  'cashDrawerClose',
  'storno',
  'refund',
  'discountAboveLimit',
] as const;

export type PosPinAction = (typeof POS_PIN_ACTIONS)[number];

export type PosPinStatus = {
  isSet: boolean;
  isDefault: boolean;
  requiredActions: string[];
};

export type PosPinAuditEntry = {
  id: string;
  timestamp: string;
  userId: string;
  userName?: string | null;
  action: string;
  success: boolean;
  ip?: string | null;
  tenantId: string;
};

export type PosPinAuditQuery = {
  from?: string;
  to?: string;
  userId?: string;
  action?: string;
  success?: boolean;
  page?: number;
  pageSize?: number;
};

export type PosPinAuditPage = {
  items: PosPinAuditEntry[];
  totalCount: number;
  page: number;
  pageSize: number;
};

type PosPinAuditEntryDto = {
  id?: string;
  timestamp?: string;
  userId?: string;
  userName?: string | null;
  action?: string;
  success?: boolean;
  ip?: string | null;
  tenantId?: string;
  Id?: string;
  Timestamp?: string;
  UserId?: string;
  UserName?: string | null;
  Action?: string;
  Success?: boolean;
  Ip?: string | null;
  TenantId?: string;
};

type PosPinAuditPageDto = {
  items?: PosPinAuditEntryDto[] | null;
  totalCount?: number;
  page?: number;
  pageSize?: number;
  Items?: PosPinAuditEntryDto[] | null;
  TotalCount?: number;
  Page?: number;
  PageSize?: number;
};

function mapAuditEntry(dto: PosPinAuditEntryDto): PosPinAuditEntry {
  return {
    id: dto.id ?? dto.Id ?? '',
    timestamp: dto.timestamp ?? dto.Timestamp ?? '',
    userId: dto.userId ?? dto.UserId ?? '',
    userName: dto.userName ?? dto.UserName ?? null,
    action: dto.action ?? dto.Action ?? '',
    success: dto.success ?? dto.Success ?? false,
    ip: dto.ip ?? dto.Ip ?? null,
    tenantId: dto.tenantId ?? dto.TenantId ?? '',
  };
}

export type PosPinAttemptConfig = {
  maxAttempts: number;
  lockoutMinutes: number;
};

type PosPinAttemptConfigDto = {
  maxAttempts?: number;
  lockoutMinutes?: number;
  MaxAttempts?: number;
  LockoutMinutes?: number;
};

function mapAttemptConfig(dto: PosPinAttemptConfigDto): PosPinAttemptConfig {
  return {
    maxAttempts: dto.maxAttempts ?? dto.MaxAttempts ?? 5,
    lockoutMinutes: dto.lockoutMinutes ?? dto.LockoutMinutes ?? 5,
  };
}

type PosPinStatusDto = {
  isSet?: boolean;
  isDefault?: boolean;
  requiredActions?: string[] | null;
  IsSet?: boolean;
  IsDefault?: boolean;
  RequiredActions?: string[] | null;
};

function mapStatus(dto: PosPinStatusDto): PosPinStatus {
  return {
    isSet: dto.isSet ?? dto.IsSet ?? false,
    isDefault: dto.isDefault ?? dto.IsDefault ?? false,
    requiredActions: dto.requiredActions ?? dto.RequiredActions ?? [],
  };
}

export async function fetchPosPinStatus(): Promise<PosPinStatus> {
  const dto = await customInstance<PosPinStatusDto>({ url: '/api/admin/pos-pin', method: 'GET' });
  return mapStatus(dto);
}

export async function setPosPin(newPin: string): Promise<PosPinStatus> {
  const dto = await customInstance<PosPinStatusDto>({
    url: '/api/admin/pos-pin',
    method: 'PUT',
    data: { newPin },
  });
  return mapStatus(dto);
}

export async function resetPosPin(): Promise<PosPinStatus> {
  const dto = await customInstance<PosPinStatusDto>({
    url: '/api/admin/pos-pin/reset',
    method: 'POST',
  });
  return mapStatus(dto);
}

export async function updatePosPinRequiredActions(requiredActions: string[]): Promise<PosPinStatus> {
  const dto = await customInstance<PosPinStatusDto>({
    url: '/api/admin/pos-pin/required-actions',
    method: 'PUT',
    data: { requiredActions },
  });
  return mapStatus(dto);
}

export async function fetchPosPinAudit(query: PosPinAuditQuery = {}): Promise<PosPinAuditPage> {
  const dto = await customInstance<PosPinAuditPageDto>({
    url: '/api/admin/pos-pin/audit',
    method: 'GET',
    params: {
      from: query.from,
      to: query.to,
      userId: query.userId,
      action: query.action,
      success: query.success,
      page: query.page ?? 1,
      pageSize: query.pageSize ?? 20,
    },
  });
  const items = dto.items ?? dto.Items ?? [];
  return {
    items: items.map(mapAuditEntry),
    totalCount: dto.totalCount ?? dto.TotalCount ?? 0,
    page: dto.page ?? dto.Page ?? 1,
    pageSize: dto.pageSize ?? dto.PageSize ?? 20,
  };
}

export async function fetchPosPinAttemptConfig(): Promise<PosPinAttemptConfig> {
  const dto = await customInstance<PosPinAttemptConfigDto>({
    url: '/api/admin/pos-pin/config',
    method: 'GET',
  });
  return mapAttemptConfig(dto);
}

export async function updatePosPinAttemptConfig(
  config: PosPinAttemptConfig
): Promise<PosPinAttemptConfig> {
  const dto = await customInstance<PosPinAttemptConfigDto>({
    url: '/api/admin/pos-pin/config',
    method: 'PUT',
    data: config,
  });
  return mapAttemptConfig(dto);
}
