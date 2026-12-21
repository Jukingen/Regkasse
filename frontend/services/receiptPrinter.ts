import * as Print from 'expo-print';
import { Platform } from 'react-native';

import printerService from './PrinterService';
import { paymentService } from './api/paymentService';
import { formatReceiptHtml, isUnsignedOutageReceipt } from './receiptFormatter';
import {
  formatRefundReceiptHtml,
  formatStornoReceiptHtml,
  type ReversalReceiptSnapshot,
} from './reversalReceiptFormatter';
import { ReceiptDTO } from '../types/ReceiptDTO';
import { formatUserDate, formatUserTime } from '../utils/dateFormatter';
import {
  printHtmlAsync,
  shareDocumentAsync,
  THERMAL_RECEIPT_PRINT_WIDTH,
} from '../utils/expoPrintShare';
import { normalizeReceiptDto } from '../utils/normalizeReceiptDto';

export type { ReversalReceiptSnapshot } from './reversalReceiptFormatter';

/** RKSV fiş print seçenekleri */
export interface ReceiptPrintOptions {
  /**
   * @deprecated Ignored. Print reads `rksvFooterLabel` / `showDemoLabel` from GET receipt.
   */
  isDemoFiscal?: boolean;
}

/** paymentId → base64 QR cache (aynı fiş için tekrar fetch önlenir) */
const qrCache = new Map<string, string>();

class ReceiptPrinter {
  /**
   * Print receipt for payment. RKSV QR backend endpoint'ten base64 olarak gömülür.
   */
  async print(paymentId: string, _options?: ReceiptPrintOptions): Promise<void> {
    try {
      const html = await this.buildReceiptHtml(paymentId);
      if (Platform.OS === 'web') {
        await this.printWeb(html);
      } else {
        await this.printNative(html);
      }
    } catch (error) {
      console.error('Receipt print failed:', error);
      throw error;
    }
  }

  /** Build the same fiscal HTML used for print, including the RKSV QR PNG. */
  private async buildReceiptHtml(paymentId: string): Promise<string> {
    const receiptData = (await paymentService.getReceipt(paymentId)) as ReceiptDTO;
    if (!receiptData) {
      throw new Error('Failed to fetch receipt data');
    }

    const normalizedData = this.normalizeReceiptDTO(receiptData);
    if (isUnsignedOutageReceipt(normalizedData)) {
      return formatReceiptHtml(normalizedData);
    }

    let qrBase64: string | undefined = qrCache.get(paymentId);
    if (!qrBase64) {
      const fetched = await paymentService.getQrPngAsBase64(paymentId);
      qrBase64 = fetched ?? undefined;
      if (qrBase64) qrCache.set(paymentId, qrBase64);
    }

    return formatReceiptHtml(normalizedData, {
      qrBase64: qrBase64 ?? undefined,
      verificationUrl: normalizedData.verificationUrl,
    });
  }

  /** HTML used for print and PDF. Outage copies never include a TSE signature or QR. */
  buildReceiptHtmlFromDto(receiptData: ReceiptDTO, qrBase64?: string): string {
    const normalizedData = this.normalizeReceiptDTO(receiptData);
    if (isUnsignedOutageReceipt(normalizedData)) {
      return formatReceiptHtml(normalizedData);
    }
    return formatReceiptHtml(normalizedData, {
      qrBase64,
      verificationUrl: normalizedData.verificationUrl,
    });
  }

  /**
   * Print a local receipt DTO (offline customer copy). Does not fetch the server QR.
   */
  async printLocalReceipt(receiptData: ReceiptDTO): Promise<void> {
    const html = this.buildReceiptHtmlFromDto(receiptData);
    await this.printHtml(html);
  }

  private async sharePdfFromHtml(html: string, fileStem: string): Promise<void> {
    const file = await Print.printToFileAsync({
      html,
      width: THERMAL_RECEIPT_PRINT_WIDTH,
    });
    if (Platform.OS === 'web' && typeof document !== 'undefined') {
      const link = document.createElement('a');
      link.href = file.uri;
      link.download = `${fileStem}.pdf`;
      link.rel = 'noopener';
      document.body.appendChild(link);
      link.click();
      document.body.removeChild(link);
      return;
    }
    await shareDocumentAsync(file.uri, {
      mimeType: 'application/pdf',
      dialogTitle: 'PDF herunterladen',
      UTI: 'com.adobe.pdf',
    });
  }

  /** Download / share the fiscal receipt as PDF. */
  async downloadPdf(paymentId: string): Promise<void> {
    const html = await this.buildReceiptHtml(paymentId);
    await this.sharePdfFromHtml(html, `beleg-${paymentId}`);
  }

  /** PDF of a local unsigned customer copy. Uses the same HTML as print. */
  async downloadLocalPdf(receiptData: ReceiptDTO): Promise<void> {
    const html = this.buildReceiptHtmlFromDto(receiptData);
    const stem = receiptData.receiptNumber?.trim() || receiptData.receiptId || 'offline-beleg';
    await this.sharePdfFromHtml(html, `beleg-${stem}`);
  }

  /**
   * Helper to normalize PascalCase properties to camelCase
   * Because backend sends ReceiptNumber, Date, etc., but frontend expects receiptNumber, date
   */
  private normalizeReceiptDTO(data: unknown): ReceiptDTO {
    return normalizeReceiptDto(data);
  }

  /**
   * Print storno receipt. When <paramref name="stornoPayment"/>.paymentId is set, prints the
   * full RKSV fiscal beleg (QR + TSE). Otherwise prints a thermal summary slip.
   */
  async printStornoReceipt(
    stornoPayment: ReversalReceiptSnapshot,
    originalPayment: ReversalReceiptSnapshot,
    options?: ReceiptPrintOptions
  ): Promise<void> {
    if (stornoPayment.paymentId) {
      await this.print(stornoPayment.paymentId, options);
      return;
    }
    const html = formatStornoReceiptHtml(stornoPayment, originalPayment);
    await this.printHtml(html);
  }

  /**
   * Print partial refund receipt. Uses fiscal print when paymentId is present.
   */
  async printRefundReceipt(
    refundPayment: ReversalReceiptSnapshot,
    originalPayment: ReversalReceiptSnapshot,
    options?: ReceiptPrintOptions
  ): Promise<void> {
    if (refundPayment.paymentId) {
      await this.print(refundPayment.paymentId, options);
      return;
    }
    const html = formatRefundReceiptHtml(refundPayment, originalPayment);
    await this.printHtml(html);
  }

  private async printHtml(html: string): Promise<void> {
    if (Platform.OS === 'web') {
      await this.printWeb(html);
      return;
    }
    await printHtmlAsync(html);
  }

  /**
   * Print using Bondrucker (thermal printer)
   */
  async printBondrucker(paymentId: string): Promise<void> {
    try {
      const receiptDataRaw = await paymentService.getReceipt(paymentId);
      if (!receiptDataRaw) {
        throw new Error('Failed to fetch receipt data');
      }

      const receiptData = this.normalizeReceiptDTO(receiptDataRaw);

      // Map RequestDTO to PrinterService format
      await printerService.printReceipt({
        receiptNumber: receiptData.receiptNumber,
        date: formatUserDate(receiptData.date),
        time: formatUserTime(receiptData.date) || '—',
        cashier:
          receiptData.cashierDisplayName?.trim() ||
          (receiptData.cashierId && receiptData.cashierId.trim()) ||
          '—',
        paymentMethod: receiptData.payments[0]?.method || 'cash',
        items: receiptData.items.map((item) => ({
          name: item.name,
          quantity: item.quantity,
          price: item.unitPrice,
          total: item.totalPrice,
        })),
        subtotal: receiptData.subtotal,
        tax: receiptData.taxAmount,
        total: receiptData.grandTotal,
      });
    } catch (error) {
      console.error('Bondrucker print failed:', error);
      throw error;
    }
  }

  /**
   * Print on web using iframe
   */
  private async printWeb(html: string): Promise<void> {
    await new Promise<void>((resolve, reject) => {
      try {
        const iframe = document.createElement('iframe');
        iframe.style.display = 'none';
        document.body.appendChild(iframe);

        const iframeDoc = iframe.contentDocument || iframe.contentWindow?.document;
        if (!iframeDoc) {
          throw new Error('Failed to access iframe document');
        }

        iframeDoc.open();
        iframeDoc.write(html);
        iframeDoc.close();

        // Wait for content (and images like QR) to load
        iframe.onload = () => {
          setTimeout(() => {
            // Extra delay for QR image rendering
            try {
              iframe.contentWindow?.focus();
              iframe.contentWindow?.print();

              // Clean up
              setTimeout(() => {
                if (document.body.contains(iframe)) {
                  document.body.removeChild(iframe);
                }
                resolve();
              }, 1000);
            } catch (err) {
              if (document.body.contains(iframe)) {
                document.body.removeChild(iframe);
              }
              reject(err);
            }
          }, 500);
        };
      } catch (error) {
        reject(error);
      }
    });
  }

  /**
   * Print on native using Expo Print (preview + thermal width; PDF fallback on failure).
   */
  private async printNative(html: string): Promise<void> {
    await printHtmlAsync(html);
  }
}

/** QR PNG as base64 data URL from GET /api/pos/payment/{id}/qr.png (print template embed). */
export async function fetchQrAsBase64(paymentId: string): Promise<string | null> {
  return await paymentService.getQrPngAsBase64(paymentId);
}

export const receiptPrinter = new ReceiptPrinter();
export default receiptPrinter;

export async function downloadReceiptPdf(paymentId: string): Promise<void> {
  await receiptPrinter.downloadPdf(paymentId);
}

/** Convenience export matching POS call sites. */
export async function printStornoReceipt(
  stornoPayment: ReversalReceiptSnapshot,
  originalPayment: ReversalReceiptSnapshot,
  options?: ReceiptPrintOptions
): Promise<void> {
  await receiptPrinter.printStornoReceipt(stornoPayment, originalPayment, options);
}

export async function printRefundReceipt(
  refundPayment: ReversalReceiptSnapshot,
  originalPayment: ReversalReceiptSnapshot,
  options?: ReceiptPrintOptions
): Promise<void> {
  await receiptPrinter.printRefundReceipt(refundPayment, originalPayment, options);
}
