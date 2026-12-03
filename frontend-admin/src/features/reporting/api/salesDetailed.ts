import { customInstance } from '@/lib/axios';

export type SalesGroupBy = 'product' | 'category' | 'day';
export type ReportFileFormat = 'csv' | 'xlsx';

export type SalesDetailedRow = {
  name: string;
  productName?: string | null;
  quantity: number;
  gross: number;
  net: number;
  vat: number;
  vatRate?: number | null;
  date?: string | null;
};

export type SalesDetailedTotals = {
  receiptCount: number;
  quantity: number;
  gross: number;
  net: number;
  vat: number;
};

export type SalesDetailedReport = {
  fromUtc: string;
  toUtc: string;
  groupBy: SalesGroupBy;
  rows: SalesDetailedRow[];
  totals: SalesDetailedTotals;
};

export const salesDetailedQueryKey = ['sales-detailed'] as const;

export async function getSalesDetailedReport(params: {
  fromUtc: string;
  toUtc: string;
  groupBy: SalesGroupBy;
}): Promise<SalesDetailedReport> {
  return customInstance<SalesDetailedReport>({
    url: '/api/admin/reports/sales-detailed',
    method: 'GET',
    params,
  });
}

export async function downloadSalesDetailedExport(params: {
  fromUtc: string;
  toUtc: string;
  groupBy: SalesGroupBy;
  format: ReportFileFormat;
}): Promise<Blob> {
  return customInstance<Blob>({
    url: '/api/admin/reports/sales-detailed/export',
    method: 'GET',
    params,
    responseType: 'blob',
  });
}

export async function downloadAccountingExport(params: {
  fromUtc: string;
  toUtc: string;
  format: ReportFileFormat;
}): Promise<Blob> {
  return customInstance<Blob>({
    url: '/api/admin/accounting/export',
    method: 'GET',
    params,
    responseType: 'blob',
  });
}
