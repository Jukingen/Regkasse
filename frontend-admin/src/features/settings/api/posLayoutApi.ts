import { customInstance } from '@/lib/axios';

export type CartPosition = 'left' | 'right';

export type PosUiConfig = {
  storno: boolean;
  voucher: boolean;
  cartPosition: CartPosition;
  hiddenCategories: string[];
  quickCashButtons: number[];
  categoryOrder: string[];
};

type PosUiConfigDto = {
  storno?: boolean;
  voucher?: boolean;
  cartPosition?: string;
  hiddenCategories?: string[] | null;
  quickCashButtons?: number[] | null;
  categoryOrder?: string[] | null;
  Storno?: boolean;
  Voucher?: boolean;
  CartPosition?: string;
  HiddenCategories?: string[] | null;
  QuickCashButtons?: number[] | null;
  CategoryOrder?: string[] | null;
};

export function parseQuickCashText(value: string): { ok: true; values: number[] } | { ok: false } {
  const tokens = value
    .split(',')
    .map((token) => token.trim())
    .filter((token) => token.length > 0);
  if (tokens.length === 0 || tokens.length > 12) return { ok: false };
  const values: number[] = [];
  for (const token of tokens) {
    if (!/^\d+(\.\d{1,2})?$/.test(token)) return { ok: false };
    const amount = Number(token);
    if (!Number.isFinite(amount) || amount <= 0 || amount > 100_000) return { ok: false };
    if (!values.includes(amount)) values.push(amount);
  }
  return values.length > 0 ? { ok: true, values } : { ok: false };
}

function mapAmounts(value: number[] | null | undefined): number[] {
  if (!Array.isArray(value) || value.length === 0) return [10, 20, 50];
  const amounts = value.filter((amount) => typeof amount === 'number' && Number.isFinite(amount) && amount > 0);
  return amounts.length > 0 ? amounts : [10, 20, 50];
}

function mapCategories(value: string[] | null | undefined): string[] {
  if (!Array.isArray(value)) return [];
  return value.filter((id) => typeof id === 'string' && id.trim().length > 0).map((id) => id.trim());
}

function mapFromApi(dto: PosUiConfigDto): PosUiConfig {
  const cart = dto.cartPosition ?? dto.CartPosition;
  return {
    storno: dto.storno ?? dto.Storno ?? true,
    voucher: dto.voucher ?? dto.Voucher ?? true,
    cartPosition: cart === 'right' ? 'right' : 'left',
    hiddenCategories: mapCategories(dto.hiddenCategories ?? dto.HiddenCategories),
    quickCashButtons: mapAmounts(dto.quickCashButtons ?? dto.QuickCashButtons),
    categoryOrder: mapCategories(dto.categoryOrder ?? dto.CategoryOrder),
  };
}

export async function fetchPosUiConfig(): Promise<PosUiConfig> {
  const res = await customInstance<PosUiConfigDto>({
    url: '/api/admin/pos-ui',
    method: 'GET',
  });
  return mapFromApi(res);
}

export async function updatePosUiConfig(payload: PosUiConfig): Promise<PosUiConfig> {
  const res = await customInstance<PosUiConfigDto>({
    url: '/api/admin/pos-ui',
    method: 'PUT',
    data: payload,
  });
  return mapFromApi(res);
}
