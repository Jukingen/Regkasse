import { customInstance } from '@/lib/axios';

export type CartPosition = 'left' | 'right';

export type PosUiConfig = {
  storno: boolean;
  voucher: boolean;
  cartPosition: CartPosition;
  hiddenCategories: string[];
  quickCashButtons: number[];
  categoryOrder: string[];
  tableCount: number;
  tableNames: string[];
  favoriteProductIds: string[];
  tips: boolean;
  tipOptions: number[];
};

type PosUiConfigDto = {
  storno?: boolean;
  voucher?: boolean;
  cartPosition?: string;
  hiddenCategories?: string[] | null;
  quickCashButtons?: number[] | null;
  categoryOrder?: string[] | null;
  tableCount?: number | null;
  tableNames?: string[] | null;
  favoriteProductIds?: string[] | null;
  tips?: boolean;
  tipOptions?: number[] | null;
  Storno?: boolean;
  Voucher?: boolean;
  CartPosition?: string;
  HiddenCategories?: string[] | null;
  QuickCashButtons?: number[] | null;
  CategoryOrder?: string[] | null;
  TableCount?: number | null;
  TableNames?: string[] | null;
  FavoriteProductIds?: string[] | null;
  Tips?: boolean;
  TipOptions?: number[] | null;
};

const MAX_TABLE_COUNT = 50;
const MAX_TABLE_NAME_LENGTH = 40;

export function parseTipOptionsText(value: string): { ok: true; values: number[] } | { ok: false } {
  const tokens = value
    .split(',')
    .map((token) => token.trim())
    .filter((token) => token.length > 0);
  if (tokens.length === 0 || tokens.length > 8) return { ok: false };
  const values: number[] = [];
  for (const token of tokens) {
    if (!/^\d+(\.\d{1,2})?$/.test(token)) return { ok: false };
    const percent = Number(token);
    if (!Number.isFinite(percent) || percent <= 0 || percent > 100) return { ok: false };
    if (!values.includes(percent)) values.push(percent);
  }
  return values.length > 0 ? { ok: true, values } : { ok: false };
}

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

function mapPercents(value: number[] | null | undefined): number[] {
  if (!Array.isArray(value) || value.length === 0) return [5, 10, 15];
  const percents = value.filter(
    (percent) => typeof percent === 'number' && Number.isFinite(percent) && percent > 0 && percent <= 100,
  );
  return percents.length > 0 ? percents : [5, 10, 15];
}

function mapFavoriteIds(value: string[] | null | undefined): string[] {
  if (!Array.isArray(value)) return [];
  const ids: string[] = [];
  for (const id of value) {
    if (typeof id !== 'string') continue;
    const token = id.trim();
    if (token.length === 0 || token.length > 80 || ids.includes(token)) continue;
    ids.push(token);
    if (ids.length === 5) break;
  }
  return ids;
}

export function parseTableNamesText(
  value: string,
  tableCount: number,
): { ok: true; values: string[] } | { ok: false } {
  const text = value.trim();
  if (!Number.isInteger(tableCount) || tableCount < 1 || tableCount > MAX_TABLE_COUNT) return { ok: false };
  if (text.length === 0) return { ok: true, values: [] };

  let raw: string[];
  if (text.startsWith('[')) {
    try {
      const parsed = JSON.parse(text) as unknown;
      if (!Array.isArray(parsed) || parsed.some((item) => typeof item !== 'string')) return { ok: false };
      raw = parsed as string[];
    } catch {
      return { ok: false };
    }
  } else {
    raw = text.split(',').map((token) => token.trim());
    while (raw.length > 0 && raw[raw.length - 1] === '') raw.pop();
  }

  if (raw.length > tableCount) return { ok: false };
  if (raw.some((name) => name.length > MAX_TABLE_NAME_LENGTH)) return { ok: false };
  return { ok: true, values: raw };
}

export function formatTableNames(names: readonly string[]): string {
  if (names.some((name) => name.includes(',') || name.includes('"') || name.includes('\n'))) {
    return JSON.stringify(names);
  }
  return names.join(', ');
}

function mapTableCount(value: number | null | undefined): number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 1 && value <= MAX_TABLE_COUNT ? value : 10;
}

function mapTableNames(value: string[] | null | undefined, tableCount: number): string[] {
  if (!Array.isArray(value)) return [];
  const names = value.slice(0, tableCount).map((name) => (typeof name === 'string' ? name.trim() : ''));
  while (names.length > 0 && names[names.length - 1] === '') names.pop();
  return names.map((name) => (name.length > MAX_TABLE_NAME_LENGTH ? '' : name));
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
    tableCount: mapTableCount(dto.tableCount ?? dto.TableCount),
    tableNames: mapTableNames(dto.tableNames ?? dto.TableNames, mapTableCount(dto.tableCount ?? dto.TableCount)),
    favoriteProductIds: mapFavoriteIds(dto.favoriteProductIds ?? dto.FavoriteProductIds),
    tips: dto.tips ?? dto.Tips ?? false,
    tipOptions: mapPercents(dto.tipOptions ?? dto.TipOptions),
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
