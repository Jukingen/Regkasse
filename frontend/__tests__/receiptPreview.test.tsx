import { describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';

import { ReceiptPreviewActions } from '../components/ReceiptPreviewActions';
import { ReceiptTemplate } from '../components/ReceiptTemplate';
import { changeLanguage } from '../i18n';
import type { ReceiptDTO } from '../types/ReceiptDTO';

const receipt: ReceiptDTO = {
  receiptId: 'r-1',
  receiptNumber: '4651',
  date: '2026-12-20T10:15:00Z',
  cashierId: 'cashier-1',
  cashierDisplayName: 'Anna',
  company: { name: 'Test Store', address: 'Graz', taxNumber: 'ATU12345678' },
  kassenID: 'KASSE01',
  items: [{ name: 'Milch', quantity: 1, unitPrice: 1.49, totalPrice: 1.49, taxRate: 10 }],
  taxRates: [{ rate: 10, netAmount: 1.35, taxAmount: 0.14, grossAmount: 1.49 }],
  subtotal: 1.35,
  taxAmount: 0.14,
  grandTotal: 1.49,
  payments: [{ method: 'cash', amount: 1.49, tendered: 2, change: 0.51 }],
  signature: {
    algorithm: 'ES256',
    value: 'abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ',
    serialNumber: 'SERIAL-1',
    timestamp: '2026-12-20T10:15:00Z',
    qrData: '_R1-AT1_demo_payload_for_svg_render',
  },
};

describe('receipt preview', () => {
  it('renders the RKSV QR, receipt number, and signature', async () => {
    await render(<ReceiptTemplate receipt={receipt} />);

    expect(screen.getByTestId('receipt-preview-qr')).toBeTruthy();
    expect(screen.getByTestId('receipt-preview-number')).toHaveTextContent('Beleg-Nr: 4651');
    expect(screen.getByTestId('receipt-preview-signature')).toBeTruthy();
    expect(screen.getByTestId('receipt-preview-tax')).toBeTruthy();
    expect(screen.getByTestId('receipt-preview-datetime')).toBeTruthy();
  });

  it('shows Sicherheitseinrichtung ausgefallen on an unsigned offline receipt', async () => {
    await render(
      <ReceiptTemplate
        receipt={{
          ...receipt,
          isOutageReceipt: true,
          signature: { ...receipt.signature, value: '', qrData: '' },
        }}
      />
    );

    expect(screen.getByTestId('outage-receipt-notice')).toHaveTextContent(
      'Sicherheitseinrichtung ausgefallen'
    );
    expect(screen.queryByTestId('receipt-preview-qr')).toBeNull();
    expect(screen.queryByTestId('receipt-preview-signature')).toBeNull();
  });

  it('hides a leftover TSE signature on an unsigned offline receipt preview', async () => {
    await render(
      <ReceiptTemplate
        receipt={{
          ...receipt,
          isOutageReceipt: true,
          signature: {
            ...receipt.signature,
            value: 'eyJ.leaked.preview.signature',
            qrData: '_R1-AT1_LEAK',
          },
        }}
      />
    );

    expect(screen.getByTestId('outage-receipt-notice')).toHaveTextContent(
      'Sicherheitseinrichtung ausgefallen'
    );
    expect(screen.queryByTestId('receipt-preview-signature')).toBeNull();
    expect(screen.queryByTestId('receipt-preview-qr')).toBeNull();
  });

  it('calls print and download handlers from the preview actions', async () => {
    await changeLanguage('de');
    const onPrint = jest.fn();
    const onDownload = jest.fn();

    await render(
      <ReceiptPreviewActions
        qrPayload={receipt.signature?.qrData}
        onPrint={onPrint}
        onDownload={onDownload}
      />
    );

    fireEvent.press(screen.getByTestId('receipt-print-button'));
    fireEvent.press(screen.getByTestId('receipt-download-button'));

    expect(onPrint).toHaveBeenCalledTimes(1);
    expect(onDownload).toHaveBeenCalledTimes(1);

    fireEvent.press(screen.getByTestId('receipt-qr-test-button'));
    expect(await screen.findByTestId('receipt-qr-payload')).toHaveTextContent(
      '_R1-AT1_demo_payload_for_svg_render'
    );
  });
});
