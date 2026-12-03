import { customInstance } from '@/lib/axios';

export type SalesGroupBy = 'product' | 'category' | 'day';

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

export type SalesDetailedReport = {
  fromUtc: string;
  toUtc: string;
  groupBy: SalesGroupBy;
  rows: SalesDetailedRow[];
  totals: {
    receiptCount: number;
    quantity: number;
    gross: number;
    net: number;
    vat: number;
  };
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
  format: 'csv' | 'xlsx';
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
}): Promise<Blob> {
  return customInstance<Blob>({
    url: '/api/admin/accounting/export',
    method: 'GET',
    params: { ...params, format: 'csv' },
    responseType: 'blob',
  });
}
