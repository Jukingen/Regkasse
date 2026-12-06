export interface ReceiptDTO {
  // --- Header ---
  receiptId: string; // Unique ID (UUID)
  receiptNumber: string; // Belegnummer (e.g. 12345)
  date: string; // ISO string
  cashierId: string;
  cashierDisplayName?: string;
  tableNumber?: number; // Optional

  company: {
    name: string;
    address: string;
    taxNumber: string; // UID-Nummer
    /** Optional company description printed after the thank-you line. */
    description?: string | null;
  };

  kassenID: string; // Kassen-ID (RKSV)
  /** Filiale / branch name when the cash register has a location. */
  branchName?: string | null;
  /** Optional card/POS terminal number when provided by the register. */
  terminalNumber?: string | null;

  // --- Items ---
  items: ReceiptItemDTO[];

  // --- VAT Breakdown (RKSV requirement) ---
  taxRates: ReceiptTaxRateDTO[];

  // --- Totals ---
  subtotal: number; // Net total (= totalNet / netTotal)
  /** Netto (Brutto − MwSt). Same value as subtotal / totals.totalNet when the backend populated it. */
  netTotal?: number;
  taxAmount: number; // Total VAT
  grandTotal: number; // Brutto total
  /** Backend'den gelen fiş toplamları (net/vat/gross) */
  totals?: {
    totalNet: number;
    totalVat: number;
    totalGross: number;
  };

  // --- Payments ---
  payments: ReceiptPaymentDTO[];

  footerText?: string;
  thankYouMessage?: string;

  /** Environment-aware RKSV compliance label (from backend ReceiptService.GetRksvFooter). */
  rksvFooterLabel?: string;
  /** True when POS/print should show the DEMO disclaimer (backend RKSV:ShowDemoLabel). */
  showDemoLabel?: boolean;

  // --- Signature Block (RKSV) ---
  signature: {
    algorithm: string; // e.g., "ES256"
    value: string; // The JWS signature
    serialNumber: string; // Certificate serial
    timestamp: string; // Signature time
    qrData: string; // Complete payload for QR
  };

  /** RKSV doğrulama URL'si (varsa fişte metin olarak basılır) */
  verificationUrl?: string;

  /** Unsigned fiscal receipt while the signature device is down. */
  isOutageReceipt?: boolean;
  /** Backend copy of the outage notice. Print uses RKSV_OUTAGE_RECEIPT_NOTICE. */
  outageNotice?: string | null;

  /** null = normal sale; Storno | Refund reversal trace from backend. */
  fiscalTraceKind?: string | null;
  /** Paid Vorbestellung — pickup later; no second fiscal receipt. */
  isPreorder?: boolean;
  /** Besorgerzettel number (BS…), not the fiscal Belegnummer. */
  preorderNumber?: string | null;
  preorderPaidAmount?: number | null;
  preorderRemainingAmount?: number | null;
  preorderPickupWeeks?: number | null;
  preorderPolicyText?: string | null;
  originalPaymentId?: string | null;
  originalSaleReceiptId?: string | null;
}

export interface ReceiptItemDTO {
  itemId?: string;
  name: string;
  quantity: number;
  unitPrice: number; // Brutto price per unit
  totalPrice: number; // Brutto line total (= lineTotalGross)
  /** Satır net tutarı (backend'den) */
  lineTotalNet?: number;
  /** Satır brüt tutarı (totalPrice ile aynı) */
  lineTotalGross?: number;
  taxRate: number; // yüzde: 20, 10, 0
  /** Vergi oranı kesir (0.20, 0.10) – backend'den */
  vatRate?: number;
  /** Satır vergi tutarı */
  vatAmount?: number;
  categoryName?: string | null;
  parentItemId?: string | null;
  isModifierLine?: boolean;
}

export interface ReceiptTaxRateDTO {
  taxType?: number;
  rate: number; // yüzde: 20, 10, 0
  /** Vergi oranı kesir (0.20, 0.10) – backend'den */
  vatRate?: number;
  netAmount: number;
  taxAmount: number;
  grossAmount: number;
}

export interface ReceiptPaymentDTO {
  method: 'cash' | 'card' | 'voucher' | 'transfer';
  amount: number;
  tendered?: number; // Only for cash
  change?: number; // Only for cash
}
