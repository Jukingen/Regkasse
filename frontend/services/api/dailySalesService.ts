import { apiClient } from './config';
import { parsePosDailySales, type PosDailySales } from './parsePosDailySales';

export type { PosDailySales, PosDailySalesProduct, PosDailySalesVat } from './parsePosDailySales';
export { parsePosDailySales } from './parsePosDailySales';

export async function fetchPosDailySales(params: {
  cashRegisterId?: string | null;
  date?: string | null;
}): Promise<PosDailySales> {
  const query: Record<string, string> = {};
  if (params.cashRegisterId) query.cashRegisterId = params.cashRegisterId;
  if (params.date) query.date = params.date;
  const raw = await apiClient.get<unknown>('/api/pos/reports/tagesumsatz', { params: query });
  return parsePosDailySales(raw);
}
