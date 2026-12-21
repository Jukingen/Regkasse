import { RKSV_OUTAGE_RECEIPT_NOTICE } from '../receiptFormatter';
import type { ReceiptDTO, ReceiptItemDTO, ReceiptPaymentDTO, ReceiptTaxRateDTO } from '../../types/ReceiptDTO';
import { loadCachedCompanySettings } from './companySettingsCache';

export type OfflineCustomerReceiptLine = {
  name: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  taxType?: string | number | null;
};

export type OfflineCustomerReceiptInput = {
  queueId: string;
  cashRegisterId: string;
  kassenID?: string | null;
  cashierId?: string | null;
  cashierDisplayName?: string | null;
  tableNumber?: number;
  paymentMethod: string;
  grandTotal: number;
  cashTendered?: number | null;
  cashChange?: number | null;
  items: OfflineCustomerReceiptLine[];
  issuedAt?: Date;
};

function roundMoney(value: number): number {
  return Math.round((Number.isFinite(value) ? value : 0) * 100) / 100;
}

/** Austrian VAT percent from cart tax type (numeric TaxType or legacy labels). */
export function taxRatePercentFromTaxType(raw: string | number | null | undefined): number {
  if (typeof raw === 'number' && !Number.isNaN(raw)) {
    if (raw === 2) return 10;
    if (raw === 3) return 13;
    if (raw === 4) return 0;
    return 20;
  }
  const key = String(raw ?? '')
    .trim()
    .toLowerCase();
  if (key === 'reduced' || key === '10') return 10;
  if (key === 'special' || key === '13') return 13;
  if (key === 'exempt' || key === 'zerorate' || key === '0') return 0;
  return 20;
}

function splitGross(gross: number, ratePercent: number): { net: number; tax: number } {
  const safeGross = roundMoney(gross);
  if (ratePercent <= 0) return { net: safeGross, tax: 0 };
  const net = roundMoney(safeGross / (1 + ratePercent / 100));
  return { net, tax: roundMoney(safeGross - net) };
}

function paymentMethodForReceipt(method: string): ReceiptPaymentDTO['method'] {
  const key = method.trim().toLowerCase();
  if (key === 'card' || key === 'karte' || key === 'contactless') return 'card';
  if (key === 'voucher' || key === 'gutschein') return 'voucher';
  if (key === 'transfer' || key === 'ueberweisung' || key === 'überweisung') return 'transfer';
  return 'cash';
}

export function offlineCustomerReceiptNumber(queueId: string): string {
  const compact = queueId.replace(/-/g, '').slice(0, 8).toUpperCase();
  return `OFFLINE-${compact || 'PENDING'}`;
}

/**
 * Local customer receipt for a queued offline sale.
 * Unsigned: notice instead of a signature. No RKSV QR — the Beleg-QR is the compact JWS
 * and is printed only after replay creates the signed receipt.
 */
export async function buildOfflineCustomerReceipt(
  input: OfflineCustomerReceiptInput
): Promise<ReceiptDTO> {
  const company = await loadCachedCompanySettings();
  const items: ReceiptItemDTO[] = input.items.map((line) => {
    const taxRate = taxRatePercentFromTaxType(line.taxType);
    const totalPrice = roundMoney(line.totalPrice);
    const split = splitGross(totalPrice, taxRate);
    return {
      name: line.name.trim() || 'Artikel',
      quantity: line.quantity,
      unitPrice: roundMoney(line.unitPrice),
      totalPrice,
      lineTotalGross: totalPrice,
      lineTotalNet: split.net,
      taxRate,
      vatRate: taxRate / 100,
      vatAmount: split.tax,
    };
  });

  const byRate = new Map<number, ReceiptTaxRateDTO>();
  for (const item of items) {
    const current = byRate.get(item.taxRate) ?? {
      rate: item.taxRate,
      vatRate: item.taxRate / 100,
      netAmount: 0,
      taxAmount: 0,
      grossAmount: 0,
    };
    current.netAmount = roundMoney(current.netAmount + (item.lineTotalNet ?? 0));
    current.taxAmount = roundMoney(current.taxAmount + (item.vatAmount ?? 0));
    current.grossAmount = roundMoney(current.grossAmount + item.totalPrice);
    byRate.set(item.taxRate, current);
  }

  const taxRates = [...byRate.values()].sort((a, b) => a.rate - b.rate);
  const grandTotal = roundMoney(
    input.grandTotal > 0 ? input.grandTotal : items.reduce((sum, item) => sum + item.totalPrice, 0)
  );
  const taxAmount = roundMoney(taxRates.reduce((sum, row) => sum + row.taxAmount, 0));
  const netTotal = roundMoney(grandTotal - taxAmount);
  const method = paymentMethodForReceipt(input.paymentMethod);
  const tendered =
    method === 'cash' && input.cashTendered != null && Number.isFinite(input.cashTendered)
      ? roundMoney(input.cashTendered)
      : grandTotal;
  const change =
    method === 'cash'
      ? roundMoney(
          input.cashChange != null && Number.isFinite(input.cashChange)
            ? input.cashChange
            : Math.max(0, tendered - grandTotal)
        )
      : undefined;

  return {
    receiptId: input.queueId,
    receiptNumber: offlineCustomerReceiptNumber(input.queueId),
    date: (input.issuedAt ?? new Date()).toISOString(),
    cashierId: input.cashierId?.trim() || '',
    cashierDisplayName: input.cashierDisplayName?.trim() || undefined,
    tableNumber: input.tableNumber,
    company: {
      name: company?.companyName || '',
      address: company?.companyAddress || '',
      taxNumber: company?.taxNumber || '',
      description: company?.companyDescription ?? null,
    },
    kassenID: input.kassenID?.trim() || input.cashRegisterId,
    items,
    taxRates,
    subtotal: netTotal,
    netTotal,
    taxAmount,
    grandTotal,
    totals: { totalNet: netTotal, totalVat: taxAmount, totalGross: grandTotal },
    payments: [
      {
        method,
        amount: grandTotal,
        ...(method === 'cash' ? { tendered, change } : {}),
      },
    ],
    thankYouMessage: company?.thankYouMessage ?? undefined,
    footerText: company?.receiptFooter ?? undefined,
    signature: {
      algorithm: '',
      value: '',
      serialNumber: '',
      timestamp: '',
      qrData: '',
    },
    isOutageReceipt: true,
    outageNotice: RKSV_OUTAGE_RECEIPT_NOTICE,
  };
}
