import { API_PATHS } from './apiPaths';
import { apiClient } from './config';
import { usableApiMessage } from '../../utils/userFacingHttpError';

/** Merged table tile from GET /api/pos/tables. */
export interface EffectiveTableDto {
  id: string;
  number: number;
  name: string;
  x: number;
  y: number;
  width: number;
  height: number;
  nameFrom: string;
  geometryFrom: string;
}

/** One row of PUT /api/pos/tables/layout. Null name keeps the tenant name. */
export interface UserTableLayoutSaveItem {
  posTableId: string;
  name: string | null;
  x: number;
  y: number;
  width: number;
  height: number;
}

const LAYOUT_MIN_SIZE = 44;
const LAYOUT_MAX_SIZE = 400;

function readRecord(value: unknown): Record<string, unknown> | null {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return null;
  return value as Record<string, unknown>;
}

function readString(raw: Record<string, unknown>, camel: string, pascal: string): string {
  const value = raw[camel] ?? raw[pascal];
  return typeof value === 'string' ? value : '';
}

function readNumber(raw: Record<string, unknown>, camel: string, pascal: string): number | null {
  const value = raw[camel] ?? raw[pascal];
  const number = typeof value === 'number' ? value : typeof value === 'string' ? Number(value) : NaN;
  return Number.isFinite(number) ? number : null;
}

function parseTable(value: unknown): EffectiveTableDto | null {
  const raw = readRecord(value);
  if (!raw) return null;
  const id = readString(raw, 'id', 'Id');
  const number = readNumber(raw, 'number', 'Number');
  const x = readNumber(raw, 'x', 'X');
  const y = readNumber(raw, 'y', 'Y');
  const width = readNumber(raw, 'width', 'Width');
  const height = readNumber(raw, 'height', 'Height');
  if (!id || number === null || x === null || y === null || width === null || height === null) {
    return null;
  }
  const name = readString(raw, 'name', 'Name').trim() || `Tisch ${number}`;
  return {
    id,
    number,
    name,
    x,
    y,
    width,
    height,
    nameFrom: readString(raw, 'nameFrom', 'NameFrom') || 'fallback',
    geometryFrom: readString(raw, 'geometryFrom', 'GeometryFrom') || 'tenant',
  };
}

function parseTables(body: unknown): EffectiveTableDto[] {
  const record = readRecord(body);
  const list = record ? (record.items ?? record.Items) : body;
  if (!Array.isArray(list)) return [];
  return list.map(parseTable).filter((row): row is EffectiveTableDto => row !== null);
}

/**
 * 401, 403, and 404 (and any other transport failure) return an empty list.
 * TableSelector then keeps the posChrome grid.
 */
export async function getEffectiveTables(): Promise<EffectiveTableDto[]> {
  try {
    const body = await apiClient.get<unknown>(API_PATHS.POS_TABLES.EFFECTIVE);
    return parseTables(body);
  } catch {
    // 401, 403, 404, and transport failures: TableSelector keeps the posChrome grid.
    return [];
  }
}

export async function saveUserLayout(items: UserTableLayoutSaveItem[]): Promise<EffectiveTableDto[]> {
  const body = await apiClient.put<unknown>(API_PATHS.POS_TABLES.LAYOUT, {
    items: items.map((item) => ({
      posTableId: item.posTableId,
      name: item.name,
      x: item.x,
      y: item.y,
      width: clampLayoutSize(item.width),
      height: clampLayoutSize(item.height),
    })),
  });
  return parseTables(body);
}

export async function resetUserLayout(): Promise<void> {
  await apiClient.delete(API_PATHS.POS_TABLES.LAYOUT);
}

export function clampLayoutSize(value: number): number {
  const rounded = Math.round(value);
  if (rounded < LAYOUT_MIN_SIZE) return LAYOUT_MIN_SIZE;
  if (rounded > LAYOUT_MAX_SIZE) return LAYOUT_MAX_SIZE;
  return rounded;
}

/** Personal name is sent only when the cashier already owns it. Geometry is always sent. */
export function toUserLayoutSaveItems(rows: readonly EffectiveTableDto[]): UserTableLayoutSaveItem[] {
  return rows.map((row) => ({
    posTableId: row.id,
    name: row.nameFrom === 'user' ? row.name : null,
    x: Math.max(0, Math.round(row.x)),
    y: Math.max(0, Math.round(row.y)),
    width: clampLayoutSize(row.width),
    height: clampLayoutSize(row.height),
  }));
}

export function layoutWriteErrorMessage(error: unknown): string | undefined {
  const data = readRecord((error as { response?: { data?: unknown } } | null)?.response?.data);
  return usableApiMessage(data?.message ?? data?.Message);
}
