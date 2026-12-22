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
  userId: string;
  userEmail?: string | null;
  action: string;
  success: boolean;
  timestampUtc: string;
  ipAddress?: string | null;
};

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

export async function fetchPosPinAudit(): Promise<PosPinAuditEntry[]> {
  return customInstance<PosPinAuditEntry[]>({
    url: '/api/admin/pos-pin/audit',
    method: 'GET',
    params: { take: 50 },
  });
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
