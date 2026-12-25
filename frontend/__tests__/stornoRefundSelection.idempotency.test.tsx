import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';
import { Alert } from 'react-native';

import StornoRefundSelection from '../components/StornoRefundSelection';
import { changeLanguage } from '../i18n';
import type { PaymentRequest, PaymentResponse } from '../services/api/paymentService';
import type { ParsedPaymentRow, ReceiptListRow } from '../services/api/receiptListService';
import type { ReceiptDTO } from '../types/ReceiptDTO';

const mockProcessPayment = jest.fn<(request: PaymentRequest) => Promise<PaymentResponse>>();
const mockSearchReceipts = jest.fn<
  (params: { receiptNumber: string; cashRegisterId: string; pageSize?: number }) => Promise<ReceiptListRow[]>
>();
const mockFetchPayment = jest.fn<(paymentId: string) => Promise<ParsedPaymentRow | null>>();
const mockFetchReceiptDto = jest.fn<(paymentId: string) => Promise<ReceiptDTO | null>>();

jest.mock('../services/api/paymentService', () => ({
  paymentService: {
    processPayment: (request: PaymentRequest) => mockProcessPayment(request),
  },
}));

jest.mock('../services/api/receiptListService', () => ({
  searchReceiptsByReceiptNumber: (params: {
    receiptNumber: string;
    cashRegisterId: string;
    pageSize?: number;
  }) => mockSearchReceipts(params),
  fetchPaymentRowForPos: (paymentId: string) => mockFetchPayment(paymentId),
  fetchReceiptDtoByPayment: (paymentId: string) => mockFetchReceiptDto(paymentId),
}));

jest.mock('../contexts/NotificationContext', () => ({
  useNotify: () => ({
    info: jest.fn(),
    success: jest.fn(),
    error: jest.fn(),
    warning: jest.fn(),
    toast: jest.fn(),
    confirm: jest.fn(),
  }),
  notifyMessage: (title: string, message?: string) =>
    message ? `${title}: ${message}` : title,
}));

jest.mock('react-native-safe-area-context', () => ({
  useSafeAreaInsets: () => ({ top: 0, right: 0, bottom: 0, left: 0 }),
}));

jest.mock('@expo/vector-icons', () => {
  const ReactNative = require('react-native');
  const ReactLib = require('react');
  return {
    Ionicons: (props: { name?: string }) =>
      ReactLib.createElement(ReactNative.Text, null, props.name ?? ''),
  };
});

const CASH_REGISTER_ID = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
const RECEIPT_A = 'AT-KASSE-1001';
const RECEIPT_B = 'AT-KASSE-1002';
const PAYMENT_A = 'pay-a-1111';
const PAYMENT_B = 'pay-b-2222';

const receipts: Record<string, { paymentId: string; amount: number }> = {
  [RECEIPT_A]: { paymentId: PAYMENT_A, amount: 12.5 },
  [RECEIPT_B]: { paymentId: PAYMENT_B, amount: 8 },
};

function failedPayment(): PaymentResponse {
  return {
    success: false,
    isSynced: false,
    fiscalStatus: 'FAILED',
    paymentId: '',
    message: 'Vorgang fehlgeschlagen.',
  };
}

function successfulPayment(paymentId: string): PaymentResponse {
  return {
    success: true,
    isSynced: true,
    fiscalStatus: 'FISCAL_COMPLETE',
    paymentId,
  };
}

function receiptDto(paymentId: string, receiptNumber: string, amount: number): ReceiptDTO {
  return {
    receiptId: `rcpt-${paymentId}`,
    receiptNumber,
    date: '2026-12-25T10:00:00Z',
    cashierId: 'cashier-1',
    company: { name: 'Demo', address: 'Wien', taxNumber: 'ATU12345678' },
    kassenID: 'KASSE-1',
    items: [
      {
        name: 'Kaffee',
        quantity: 1,
        unitPrice: amount,
        totalPrice: amount,
        lineTotalGross: amount,
        taxRate: 20,
      },
    ],
    taxRates: [],
    subtotal: amount,
    taxAmount: 0,
    grandTotal: amount,
    payments: [{ method: 'cash', amount }],
    signature: {
      algorithm: 'ES256',
      value: 'sig',
      serialNumber: '1',
      timestamp: '2026-12-25T10:00:00Z',
      qrData: 'qr',
    },
  };
}

function renderWizard(onClose: () => void = () => undefined) {
  return render(
    <StornoRefundSelection
      visible
      onClose={onClose}
      cashRegisterId={CASH_REGISTER_ID}
      tableNumber={1}
    />
  );
}

async function openStorno() {
  await fireEvent.press(screen.getByText('VOLLSTÄNDIGE STORNIERUNG'));
  expect(await screen.findByText('Vollständige Stornierung')).toBeTruthy();
}

async function openRefund() {
  await fireEvent.press(screen.getByText('TEILRÜCKERSTATTUNG'));
  expect(await screen.findByText('Teilrückerstattung')).toBeTruthy();
}

async function loadStornoReceipt(receiptNumber: string) {
  await fireEvent.changeText(screen.getByPlaceholderText('z. B. AT-KASSE-…'), receiptNumber);
  await fireEvent.press(screen.getByText('Beleg laden'));
  await waitFor(() => {
    expect(screen.getByText(/Originalbetrag:/)).toBeTruthy();
  });
}

async function loadRefundReceipt(receiptNumber: string) {
  await fireEvent.changeText(screen.getByPlaceholderText('z. B. AT-KASSE-…'), receiptNumber);
  await fireEvent.press(screen.getByText('Positionen laden'));
  await waitFor(() => {
    expect(screen.getByText('Kaffee')).toBeTruthy();
  });
}

async function confirmStornoIfNeeded() {
  if (screen.queryByText('checkbox') == null) {
    await fireEvent.press(
      screen.getByText('Ich habe verstanden und möchte den gesamten Beleg stornieren.')
    );
  }
}

async function submitStorno() {
  await fireEvent.press(screen.getByText('Storno ausführen'));
}

async function confirmAndSubmitStorno() {
  await confirmStornoIfNeeded();
  await submitStorno();
}

async function submitRefund() {
  await fireEvent.press(screen.getByText('Erstattung buchen'));
}

function lastIdempotencyKey(): string {
  const calls = mockProcessPayment.mock.calls;
  const request = calls[calls.length - 1]?.[0];
  const key = request?.idempotencyKey?.trim() ?? '';
  expect(key.length).toBeGreaterThan(0);
  return key;
}

function pressAlertOk() {
  const buttons = (Alert.alert as unknown as jest.Mock).mock.calls.at(-1)?.[2] as
    | { onPress?: () => void }[]
    | undefined;
  buttons?.[0]?.onPress?.();
}

describe('StornoRefundSelection receipt-scoped idempotency', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockProcessPayment.mockReset();
    mockSearchReceipts.mockReset();
    mockFetchPayment.mockReset();
    mockFetchReceiptDto.mockReset();
    jest.spyOn(Alert, 'alert').mockImplementation(() => undefined);

    mockSearchReceipts.mockImplementation(async ({ receiptNumber, cashRegisterId }) => {
      const match = receipts[receiptNumber];
      if (!match) return [];
      return [
        {
          receiptId: `rcpt-${match.paymentId}`,
          paymentId: match.paymentId,
          receiptNumber,
          grandTotal: match.amount,
          cashRegisterId,
        },
      ];
    });
    mockFetchPayment.mockImplementation(async (paymentId) => {
      const entry = Object.entries(receipts).find(([, row]) => row.paymentId === paymentId);
      if (!entry) return null;
      const [receiptNumber, row] = entry;
      return {
        id: row.paymentId,
        customerId: 'cust-1',
        totalAmount: row.amount,
        receiptNumber,
        cashRegisterId: CASH_REGISTER_ID,
      };
    });
    mockFetchReceiptDto.mockImplementation(async (paymentId) => {
      const entry = Object.entries(receipts).find(([, row]) => row.paymentId === paymentId);
      if (!entry) return null;
      const [receiptNumber, row] = entry;
      return receiptDto(row.paymentId, receiptNumber, row.amount);
    });
  });

  it('storno retry reuses the same idempotencyKey for the same receipt', async () => {
    mockProcessPayment.mockResolvedValue(failedPayment());
    await renderWizard();
    await openStorno();
    await loadStornoReceipt(RECEIPT_A);

    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(1));
    const firstKey = lastIdempotencyKey();

    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    expect(lastIdempotencyKey()).toBe(firstKey);
    expect(mockProcessPayment.mock.calls[0]?.[0].isStorno).toBe(true);
  });

  it('refund retry reuses the same idempotencyKey for the same receipt', async () => {
    mockProcessPayment.mockResolvedValue(failedPayment());
    await renderWizard();
    await openRefund();
    await loadRefundReceipt(RECEIPT_A);

    await submitRefund();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(1));
    const firstKey = lastIdempotencyKey();

    await submitRefund();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    expect(lastIdempotencyKey()).toBe(firstKey);
    expect(mockProcessPayment.mock.calls[0]?.[0].isRefund).toBe(true);
  });

  it('storno and refund for the same receipt use different idempotency keys', async () => {
    mockProcessPayment.mockResolvedValue(failedPayment());
    await renderWizard();

    await openStorno();
    await loadStornoReceipt(RECEIPT_A);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(1));
    const stornoKey = lastIdempotencyKey();

    await fireEvent.press(screen.getByText('Zurück zur Auswahl'));
    await openRefund();
    await loadRefundReceipt(RECEIPT_A);
    await submitRefund();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    const refundKey = lastIdempotencyKey();

    expect(refundKey).not.toBe(stornoKey);
  });

  it('loading a different receipt for the same action produces a new idempotencyKey', async () => {
    mockProcessPayment.mockResolvedValue(failedPayment());
    await renderWizard();
    await openStorno();
    await loadStornoReceipt(RECEIPT_A);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(1));
    const firstKey = lastIdempotencyKey();

    await loadStornoReceipt(RECEIPT_B);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    expect(lastIdempotencyKey()).not.toBe(firstKey);
  });

  it('resetAll via the close path produces a new idempotencyKey for the same receipt', async () => {
    mockProcessPayment.mockResolvedValue(failedPayment());
    await renderWizard();
    await openStorno();
    await loadStornoReceipt(RECEIPT_A);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(1));
    const firstKey = lastIdempotencyKey();

    await fireEvent.press(screen.getByText('close'));
    expect(await screen.findByText('VOLLSTÄNDIGE STORNIERUNG')).toBeTruthy();

    await openStorno();
    await loadStornoReceipt(RECEIPT_A);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    expect(lastIdempotencyKey()).not.toBe(firstKey);
  });

  it('completed storno then refund for the same receipt uses a distinct refund key', async () => {
    mockProcessPayment
      .mockResolvedValueOnce(successfulPayment('storno-pay-1'))
      .mockResolvedValueOnce(failedPayment());

    const onClose = jest.fn();
    await renderWizard(onClose);
    await openStorno();
    await loadStornoReceipt(RECEIPT_A);
    await confirmAndSubmitStorno();
    await waitFor(() => expect(Alert.alert).toHaveBeenCalled());
    const stornoKey = lastIdempotencyKey();

    await act(async () => {
      pressAlertOk();
    });
    expect(onClose).toHaveBeenCalled();

    await openStorno();
    await fireEvent.press(screen.getByText('Zurück zur Auswahl'));
    await openRefund();
    await loadRefundReceipt(RECEIPT_A);
    await submitRefund();
    await waitFor(() => expect(mockProcessPayment).toHaveBeenCalledTimes(2));
    expect(lastIdempotencyKey()).not.toBe(stornoKey);
    expect(mockProcessPayment.mock.calls[1]?.[0].isRefund).toBe(true);
  });
});
