import { beforeEach, describe, expect, it, jest } from '@jest/globals';

import {
  buildOfflineCustomerReceipt,
  offlineCustomerReceiptNumber,
  taxRatePercentFromTaxType,
} from '../services/offline/offlineCustomerReceipt';
import {
  formatReceiptHtml,
  RKSV_OUTAGE_QR_FOLLOWUP,
  RKSV_OUTAGE_RECEIPT_NOTICE,
} from '../services/receiptFormatter';

jest.mock('../utils/storage', () => ({
  storage: {
    getItem: jest.fn(async () =>
      JSON.stringify({
        companyName: 'Demo Gasthaus',
        companyAddress: 'Hauptplatz 1, Graz',
        taxNumber: 'ATU12345678',
      })
    ),
    setItem: jest.fn(),
    removeItem: jest.fn(),
    multiRemove: jest.fn(),
  },
}));

describe('offlineCustomerReceipt', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('maps cart tax types to Austrian VAT percents', () => {
    expect(taxRatePercentFromTaxType('standard')).toBe(20);
    expect(taxRatePercentFromTaxType(2)).toBe(10);
    expect(taxRatePercentFromTaxType('special')).toBe(13);
    expect(taxRatePercentFromTaxType(4)).toBe(0);
  });

  it('builds a stable offline receipt number from the queue id', () => {
    expect(offlineCustomerReceiptNumber('aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee')).toBe(
      'OFFLINE-AAAAAAAA'
    );
  });

  it('prints Sicherheitseinrichtung ausgefallen and omits a fabricated RKSV QR', async () => {
    const receipt = await buildOfflineCustomerReceipt({
      queueId: '11111111-2222-3333-4444-555555555555',
      cashRegisterId: 'reg-1',
      kassenID: 'KASSE 01',
      cashierDisplayName: 'Anna',
      paymentMethod: 'cash',
      grandTotal: 12.5,
      cashTendered: 20,
      cashChange: 7.5,
      items: [
        {
          name: 'Suppe',
          quantity: 1,
          unitPrice: 12.5,
          totalPrice: 12.5,
          taxType: 'reduced',
        },
      ],
    });

    expect(receipt.isOutageReceipt).toBe(true);
    expect(receipt.outageNotice).toBe(RKSV_OUTAGE_RECEIPT_NOTICE);
    expect(receipt.signature.qrData).toBe('');
    expect(receipt.signature.value).toBe('');
    expect(receipt.company.name).toBe('Demo Gasthaus');

    const html = formatReceiptHtml(receipt);
    expect(html).toContain('Sicherheitseinrichtung ausgefallen');
    expect(html).toContain(RKSV_OUTAGE_QR_FOLLOWUP);
    expect(html).toContain('OFFLINE-11111111');
    expect(html).toContain('Suppe');
    expect(html).not.toContain('RKSV QR Code');
    expect(html).not.toContain('QR konnte nicht geladen werden');
    expect(html).not.toContain('TSE-Signatur:');
  });
});
