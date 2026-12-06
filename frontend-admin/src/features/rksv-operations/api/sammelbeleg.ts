import { customInstance } from '@/lib/axios';

export type SammelbelegPreview = {
  episodeId: string;
  cashRegisterId: string;
  beginnUtc: string | null;
  isActiveOutage: boolean;
  outageReceiptCount: number;
  grossTotal: number;
  taxTotal: number;
  sammelbelegPaymentId: string | null;
  sammelbelegReceiptNumber: string | null;
  canCreate: boolean;
};

export type CreateSammelbelegResult = {
  created: boolean;
  episodeId: string;
  cashRegisterId: string;
  paymentId: string | null;
  receiptNumber: string | null;
  grossTotal: number;
  taxTotal: number;
  outageReceiptCount: number;
};

function num(value: unknown): number {
  const parsed = typeof value === 'number' ? value : Number(value);
  return Number.isFinite(parsed) ? parsed : 0;
}

function str(value: unknown): string {
  return value == null ? '' : String(value);
}

function strOrNull(value: unknown): string | null {
  if (value == null || value === '') return null;
  return String(value);
}

export function normalizeSammelbelegPreview(raw: unknown): SammelbelegPreview | null {
  if (!raw || typeof raw !== 'object') return null;
  const row = raw as Record<string, unknown>;
  const episodeId = str(row.episodeId ?? row.EpisodeId);
  if (!episodeId) return null;
  return {
    episodeId,
    cashRegisterId: str(row.cashRegisterId ?? row.CashRegisterId),
    beginnUtc: strOrNull(row.beginnUtc ?? row.BeginnUtc),
    isActiveOutage: Boolean(row.isActiveOutage ?? row.IsActiveOutage),
    outageReceiptCount: num(row.outageReceiptCount ?? row.OutageReceiptCount),
    grossTotal: num(row.grossTotal ?? row.GrossTotal),
    taxTotal: num(row.taxTotal ?? row.TaxTotal),
    sammelbelegPaymentId: strOrNull(row.sammelbelegPaymentId ?? row.SammelbelegPaymentId),
    sammelbelegReceiptNumber: strOrNull(row.sammelbelegReceiptNumber ?? row.SammelbelegReceiptNumber),
    canCreate: Boolean(row.canCreate ?? row.CanCreate),
  };
}

export async function fetchSammelbelegPreview(cashRegisterId: string): Promise<SammelbelegPreview[]> {
  const body = await customInstance<unknown[]>({
    url: '/api/rksv/special-receipts/sammelbeleg',
    method: 'GET',
    params: { cashRegisterId },
  });
  if (!Array.isArray(body)) return [];
  return body.map(normalizeSammelbelegPreview).filter((row): row is SammelbelegPreview => row != null);
}

export async function createSammelbeleg(
  episodeId: string,
  cashRegisterId: string
): Promise<CreateSammelbelegResult> {
  const body = await customInstance<Record<string, unknown>>({
    url: '/api/rksv/special-receipts/sammelbeleg',
    method: 'POST',
    data: { episodeId, cashRegisterId },
  });
  return {
    created: Boolean(body.created ?? body.Created),
    episodeId: str(body.episodeId ?? body.EpisodeId),
    cashRegisterId: str(body.cashRegisterId ?? body.CashRegisterId),
    paymentId: strOrNull(body.paymentId ?? body.PaymentId),
    receiptNumber: strOrNull(body.receiptNumber ?? body.ReceiptNumber),
    grossTotal: num(body.grossTotal ?? body.GrossTotal),
    taxTotal: num(body.taxTotal ?? body.TaxTotal),
    outageReceiptCount: num(body.outageReceiptCount ?? body.OutageReceiptCount),
  };
}
