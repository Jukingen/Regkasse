import { useState, useCallback, useEffect } from 'react';
import { safeLog } from '../utils/loggingUtils';

import {
  getPaymentErrorDisplayMessage,
  normalizePaymentError,
} from '../features/payment/paymentErrors';
import {
  paymentService,
  PaymentRequest,
  PaymentResponse,
  PaymentMethod,
  type VoucherValidateResult,
} from '../services/api/paymentService';
import { sessionManager } from '../services/session/sessionManager';
import { debugPosPaymentTrace } from '../utils/debugPosPaymentTrace';
import { extractApiMessage, showToast } from '../utils/toast';

// Türkçe Açıklama: Ödeme işlemleri için hook - Backend API ile entegre çalışır
export const usePayment = (cashRegisterId?: string | null) => {
  // State split: loading (genel/action) vs methodsLoading (init)
  const [methodsLoading, setMethodsLoading] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [paymentMethods, setPaymentMethods] = useState<PaymentMethod[]>([]);

  useEffect(() => {
    if (!cashRegisterId?.trim()) {
      setPaymentMethods([]);
      setError(null);
    }
  }, [cashRegisterId]);

  // Ödeme yöntemlerini getir
  const getPaymentMethods = useCallback(async () => {
    if (!cashRegisterId?.trim()) {
      // Register assignment still loading — caller should retry when id is available.
      return [];
    }

    try {
      setMethodsLoading(true);
      setError(null);

      const methods = await paymentService.getPaymentMethods(cashRegisterId.trim());
      setPaymentMethods(methods);
      return methods;
    } catch (err) {
      console.error('Failed to load payment methods', err);
      // Hata olsa bile UI bloklanmasın, default listeyi dön
      const defaultMethods: PaymentMethod[] = [
        {
          id: 'cash',
          name: 'Bar',
          type: 'cash',
          icon: 'cash-outline',
          isDefault: true,
          requiresReceivedAmount: true,
        },
        {
          id: 'card',
          name: 'Kreditkarte',
          type: 'card',
          icon: 'card-outline',
          requiresReceivedAmount: false,
        },
        {
          id: 'transfer',
          name: 'Überweisung',
          type: 'transfer',
          icon: 'swap-horizontal-outline',
          requiresReceivedAmount: false,
        },
      ];
      setPaymentMethods(defaultMethods);
      return defaultMethods;
    } finally {
      setMethodsLoading(false);
    }
  }, [cashRegisterId]);

  const validateVoucher = useCallback(
    async (voucherCode: string, amount?: number): Promise<VoucherValidateResult> => {
      const token = await sessionManager.getAccessToken();
      if (!token) {
        showToast('Fehler', 'Nicht angemeldet.', 'error');
        return { ok: false, errorCode: 'NO_TOKEN', message: 'Nicht angemeldet.' };
      }
      const result = await paymentService.validateVoucher(voucherCode, amount);
      if (result.ok) {
        showToast('Gutschein', extractApiMessage(result, 'Gutschein erfolgreich validiert.'), 'success');
      } else {
        showToast(
          'Gutschein',
          extractApiMessage(result, 'Gutschein konnte nicht validiert werden.'),
          'error'
        );
      }
      return result;
    },
    []
  );

  // Ödeme işlemi
  const processPayment = useCallback(
    async (paymentRequest: PaymentRequest): Promise<PaymentResponse> => {
      debugPosPaymentTrace('use_payment_hook_enter', {
        cashRegisterId: paymentRequest.cashRegisterId,
        itemCount: paymentRequest.items?.length ?? 0,
      });
      try {
        setLoading(true);
        setError(null);

        // Align with apiClient: session is JWT in storage, not AuthContext user (can be briefly null during refresh).
        const token = await sessionManager.getAccessToken();
        if (!token) {
          debugPosPaymentTrace('submit_blocked_missing_token', {});
          throw new Error('Nicht angemeldet. Bitte erneut anmelden.');
        }

        const response = await paymentService.processPayment(paymentRequest);

        if (response.fiscalStatus === 'NON_FISCAL_PENDING') {
          debugPosPaymentTrace('use_payment_non_fiscal_pending', {
            pendingQueueId: response.pendingQueueId,
          });
          showToast(
            'Zahlung',
            extractApiMessage(response, 'Zahlung ist in der Warteschlange gespeichert.'),
            'warning'
          );
          return response;
        }

        if (!response.success) {
          debugPosPaymentTrace('use_payment_service_reported_failure', {
            error: response.error,
            message: response.message,
          });
          const msg =
            (typeof response.message === 'string' && response.message.trim()) ||
            response.error ||
            'Zahlung fehlgeschlagen';
          showToast('Fehler', msg, 'error');
          throw new Error(msg);
        }

        debugPosPaymentTrace('use_payment_hook_success', { paymentId: response.paymentId });
        showToast('Zahlung', extractApiMessage(response, 'Zahlung erfolgreich verarbeitet.'), 'success');
        return response;
      } catch (err) {
        const normalized = normalizePaymentError(err);
        const errorMessage = getPaymentErrorDisplayMessage(normalized);
        setError(errorMessage);
        debugPosPaymentTrace('use_payment_hook_caught', { errorMessage });
        showToast('Fehler', errorMessage, 'error');
        throw err;
      } finally {
        setLoading(false);
      }
    },
    []
  );

  // Fiş oluştur
  const createReceipt = useCallback(async (paymentId: string) => {
    try {
      setLoading(true);
      setError(null);

      const receipt = await paymentService.createReceipt(paymentId);
      return receipt;
    } catch (err) {
      const errorMessage = err instanceof Error ? err.message : 'Fiş oluşturulamadı';
      setError(errorMessage);
      throw err;
    } finally {
      setLoading(false);
    }
  }, []);

  // Ödeme iptal
  const cancelPayment = useCallback(async (paymentId: string, reason: string) => {
    try {
      setLoading(true);
      setError(null);

      const response = await paymentService.cancelPayment(paymentId, reason);
      return response;
    } catch (err) {
      const errorMessage = err instanceof Error ? err.message : 'Ödeme iptal edilemedi';
      setError(errorMessage);
      throw err;
    } finally {
      setLoading(false);
    }
  }, []);

  /**
   * Ödeme iade (refund).
   *
   * Voucher-paid sales (pure voucher or mixed cash + voucher) are rejected by the backend with
   * `VOUCHER_PARTIAL_REFUND_NOT_SUPPORTED` (full storno only); the thrown `PaymentRefundRejectedError`
   * carries that code. Callers should prefer `useRefund` from `usePaymentHistory`, which maps it to the
   * localized `paymentHistory:errors.voucherPartialRefundNotSupported` message.
   */
  const refundPayment = useCallback(async (paymentId: string, amount: number, reason: string) => {
    try {
      setLoading(true);
      setError(null);

      const response = await paymentService.refundPayment(paymentId, amount, reason);
      showToast('Erstattung', extractApiMessage(response, 'Erstattung erfolgreich verarbeitet.'), 'success');
      const responseData = (
        response as unknown as { data?: { receiptNumber?: string }; receiptNumber?: string }
      ).data;
      const receiptNumber =
        (typeof responseData?.receiptNumber === 'string' && responseData.receiptNumber.trim()) ||
        (typeof (response as unknown as { receiptNumber?: string }).receiptNumber === 'string' &&
          (response as unknown as { receiptNumber?: string }).receiptNumber?.trim()) ||
        '';
      if (receiptNumber) {
        safeLog('[refund] receiptNumber:', receiptNumber);
      }
      return response;
    } catch (err) {
      const errorMessage = err instanceof Error ? err.message : 'Ödeme iade edilemedi';
      setError(errorMessage);
      showToast('Fehler', errorMessage, 'error');
      throw err;
    } finally {
      setLoading(false);
    }
  }, []);

  // Hata temizle
  const clearError = useCallback(() => {
    setError(null);
  }, []);

  return {
    loading, // İşlem yükleniyor
    methodsLoading, // Liste yükleniyor
    error,
    paymentMethods,
    getPaymentMethods,
    validateVoucher,
    processPayment,
    createReceipt,
    cancelPayment,
    refundPayment,
    clearError,
  };
};
