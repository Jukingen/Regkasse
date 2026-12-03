import { apiClient } from './config';
import { parseDailySalesSummary, type DailySalesSummary } from './parseDailySalesSummary';

function formatApiDate(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/**
 * One Vienna business day from the existing operational reports.
 * Totals and tenders honor the cash register. Product ranks are tenant-wide for that day.
 */
export async function fetchDailySalesSummary(
  date: Date,
  cashRegisterId?: string | null
): Promise<DailySalesSummary> {
  const day = formatApiDate(date);
  const summaryParams: Record<string, string> = { startDate: day, endDate: day };
  if (cashRegisterId && cashRegisterId.trim().length > 0) {
    summaryParams.cashRegisterId = cashRegisterId.trim();
  }

  const [summary, movement] = await Promise.all([
    apiClient.get<unknown>('/api/Reports/operational/summary', { params: summaryParams }),
    apiClient.get<unknown>('/api/Reports/operational/product-movement', {
      params: { startDate: day, endDate: day },
    }),
  ]);

  return parseDailySalesSummary(summary, movement);
}
