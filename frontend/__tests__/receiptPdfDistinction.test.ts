import { describe, expect, it, jest } from '@jest/globals';

jest.mock('../services/PrinterService', () => ({
  __esModule: true,
  default: {},
}));

jest.mock('../services/api/paymentService', () => ({
  paymentService: {},
}));

import { receiptPrinter } from '../services/receiptPrinter';
import type { ReceiptDTO } from '../types/ReceiptDTO';

const baseReceipt = (overrides: Partial<ReceiptDTO> = {}): ReceiptDTO => ({
  receiptId: 'pdf-id',
  receiptNumber: 'OFFLINE-PDFTEST',
  date: '2026-12-21T10:00:00Z',
  cashierId: 'cashier-1',
  cashierDisplayName: 'Anna',
  company: { name: 'Test Store', address: 'Graz', taxNumber: 'ATU12345678' },
  kassenID: 'KASSE01',
  items: [{ name: 'Suppe', quantity: 1, unitPrice: 12.5, totalPrice: 12.5, taxRate: 10 }],
  taxRates: [{ rate: 10, netAmount: 11.36, taxAmount: 1.14, grossAmount: 12.5 }],
  subtotal: 11.36,
  taxAmount: 1.14,
  grandTotal: 12.5,
  payments: [{ method: 'cash', amount: 12.5, tendered: 20, change: 7.5 }],
  signature: {
    algorithm: 'ES256',
    value: '',
    serialNumber: '',
    timestamp: '',
    qrData: '',
  },
  ...overrides,
});

describe('receipt PDF HTML distinction', () => {
  it('builds unsigned offline PDF HTML with the outage notice and no signature', () => {
    const html = receiptPrinter.buildReceiptHtmlFromDto(
      baseReceipt({
        isOutageReceipt: true,
        signature: {
          algorithm: 'ES256',
          value: 'eyJ.leaked.offline',
          serialNumber: 'TSE-LEAK',
          timestamp: '2026-12-21T10:00:00Z',
          qrData: '_R1-AT1_LEAK',
        },
      }),
      'data:image/png;base64,AAAA'
    );

    expect(html).toContain('Sicherheitseinrichtung ausgefallen');
    expect(html).not.toContain('eyJ.leaked.offline');
    expect(html).not.toContain('TSE-Signatur:');
    expect(html).not.toContain('RKSV QR Code');
  });

  it('builds signed online PDF HTML with the JWS and QR, without the offline note', () => {
    const jws = 'eyJhbGciOiJFUzI1NiJ9.online.pdf.sign';
    const html = receiptPrinter.buildReceiptHtmlFromDto(
      baseReceipt({
        receiptNumber: 'AT-KASSE01-20261221-9',
        isOutageReceipt: false,
        signature: {
          algorithm: 'ES256',
          value: jws,
          serialNumber: 'TSE-001',
          timestamp: '2026-12-21T11:00:00Z',
          qrData: '_R1-AT1_ONLINE',
        },
      }),
      'data:image/png;base64,AAAA'
    );

    expect(html).toContain(jws);
    expect(html).toContain('TSE-Signatur:');
    expect(html).toContain('RKSV QR Code');
    expect(html).not.toContain('Sicherheitseinrichtung ausgefallen');
  });
});
