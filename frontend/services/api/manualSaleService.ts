import { apiClient } from './config';

export type ManualSaleRequest = {
  cashRegisterId: string;
  productId: string;
  quantity: number;
  paymentMethod: 'cash' | 'card';
  manualReceiptNumber: string;
  saleDate: string;
  notes?: string;
};

type ManualSaleEnvelope = {
  success?: boolean;
  data?: {
    receiptNumber?: string;
    manualReceiptNumber?: string;
    signed?: boolean;
  };
};

export async function postManualSale(request: ManualSaleRequest): Promise<{ receiptNumber: string }> {
  const envelope = await apiClient.post<ManualSaleEnvelope>('/pos/manual-sale', {
    cashRegisterId: request.cashRegisterId,
    paymentMethod: request.paymentMethod,
    manualReceiptNumber: request.manualReceiptNumber,
    saleDate: request.saleDate,
    notes: request.notes || undefined,
    items: [{ productId: request.productId, quantity: request.quantity }],
  });
  const receiptNumber = envelope.data?.receiptNumber?.trim() ?? '';
  if (!receiptNumber) {
    throw new Error('Manual sale did not return a receipt number.');
  }
  return { receiptNumber };
}
