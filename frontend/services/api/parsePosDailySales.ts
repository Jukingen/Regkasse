import { isRecord } from './normalizePosPaymentMethods';

export type PosDailySalesProduct = {
  name: string;
  quantity: number;
  gross: number;
  net: number;
  vat: number;
};

export type PosDailySalesVat = {
  rateLabel: string;
  net: number;
  vat: number;
  gross: number;
};

export type PosDailySales = {
  businessDate: string;
  totalSales: number;
  receiptCount: number;
  topProducts: PosDailySalesProduct[];
  vatBreakdown: PosDailySalesVat[];
};

function num(value: unknown): number {
  const n = Number(value);
  return Number.isFinite(n) ? n : 0;
}

export function parsePosDailySales(raw: unknown): PosDailySales {
  const body = isRecord(raw) ? raw : {};
  const products = Array.isArray(body.topProducts) ? body.topProducts : [];
  const vatRows = Array.isArray(body.vatBreakdown) ? body.vatBreakdown : [];
  return {
    businessDate: String(body.businessDate ?? '').slice(0, 10),
    totalSales: num(body.totalSales),
    receiptCount: num(body.receiptCount),
    topProducts: products.filter(isRecord).map((row) => ({
      name: String(row.name ?? ''),
      quantity: num(row.quantity),
      gross: num(row.gross),
      net: num(row.net),
      vat: num(row.vat),
    })),
    vatBreakdown: vatRows.filter(isRecord).map((row) => ({
      rateLabel: String(row.rateLabel ?? ''),
      net: num(row.net),
      vat: num(row.vat),
      gross: num(row.gross),
    })),
  };
}
