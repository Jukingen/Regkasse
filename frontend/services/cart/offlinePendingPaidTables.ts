import { storage } from '../../utils/storage';

const STORAGE_KEY = '@regkasse/offline_pending_paid_tables_v1';

async function readTables(): Promise<number[]> {
  const raw = await storage.getItem(STORAGE_KEY);
  if (!raw) return [];
  try {
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) return [];
    return parsed
      .map((value) => Number(value))
      .filter((value) => Number.isFinite(value) && value > 0);
  } catch {
    return [];
  }
}

async function writeTables(tables: number[]): Promise<void> {
  const unique = Array.from(new Set(tables)).sort((a, b) => a - b);
  await storage.setItem(STORAGE_KEY, JSON.stringify(unique));
}

/** Remember that this table was paid into the local offline queue. */
export async function markTablePendingPaid(tableNumber: number): Promise<void> {
  if (!Number.isFinite(tableNumber) || tableNumber <= 0) return;
  const tables = await readTables();
  if (!tables.includes(tableNumber)) {
    tables.push(tableNumber);
    await writeTables(tables);
  }
}

export async function isTablePendingPaid(tableNumber: number): Promise<boolean> {
  const tables = await readTables();
  return tables.includes(tableNumber);
}

export async function clearTablePendingPaid(tableNumber: number): Promise<void> {
  const tables = await readTables();
  await writeTables(tables.filter((value) => value !== tableNumber));
}

export async function listPendingPaidTables(): Promise<number[]> {
  return await readTables();
}
