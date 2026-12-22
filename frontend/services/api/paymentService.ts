import { Buffer } from 'buffer';

import { apiClient, API_BASE_URL, resolveTenantFetchRequest } from './config';
import {
  isRecord,
  normalizeToPosPaymentMethods,
  type NormalizedPosPaymentMethod,
  unwrapApiResponseLayer,
} from './normalizePosPaymentMethods';
import { fetchPaymentHistory, parsePaymentHistoryResponse } from './paymentHistoryService';
import {
  POS_PAYMENT_API_PREFIX,
  posPaymentMethodsPath,
  POS_VOUCHERS_VALIDATE_PATH,
  posPaymentByIdPath,
  posPaymentQrPngAbsoluteUrl,
  posPaymentInitiatePath,
  posPaymentInitiateStatusPath,
} from './posPaymentPaths';
import { logger } from '../../lib/logger';
import i18n from '../../i18n';
import { isHostedOnlinePaymentMethod } from '../payment/onlinePaymentMethods';
import { isOfflineQueueAtCap } from '../../utils/offlineQueueLimit';
import { normalizePaymentError } from '../../features/payment/paymentErrors';
import type { CustomerKind } from '../../types/customerKind';
import { debugPosPaymentTrace } from '../../utils/debugPosPaymentTrace';
import { isPaymentTransportFailure } from '../../utils/isPaymentTransportFailure';
import { normalizePosPaymentItemsForRequest } from '../../utils/paymentTaxType';
import { OFFLINE_CONFIG } from '../../constants/offlineConfig';
import { readPosApiErrorBody } from '../../utils/readPosApiErrorMessage';
import { getDevelopmentModeClientSnapshot } from '../developmentModeClientCache';
import { saveOfflineOrderSnapshot } from '../offline/offlineOrderManager';
import { resolveEffectiveOfflineTenantLimit } from '../offline/offlineTenantLimit';
import {
  enqueuePendingPayment,
  syncPendingPaymentQueue as flushPendingPaymentQueue,
  removePendingByIdempotencyKey,
  getPendingPaymentQueue,
  shouldBlockVoucherOfflineQueue,
  VOUCHER_OFFLINE_NOT_ALLOWED_MESSAGE_DE,
  type PendingPaymentPayload,
} from '../payment/pendingPaymentQueue';
import { sessionManager } from '../session/sessionManager';

export type { PendingPaymentEntry } from '../payment/pendingPaymentQueue';
export { isPaymentTransportFailure } from '../../utils/isPaymentTransportFailure';

/** Same row shape as `normalizeToPosPaymentMethods` — single source of truth. */
export type PaymentMethod = NormalizedPosPaymentMethod;

/** String sent in `payment.method` on POST /api/pos/payment — stable code from admin / GET methods. */
export type PosPaymentMethodCode = string;

export type VoucherRedemptionPayloadItem = { code: string; amount: number };

/** POST /api/pos/vouchers/validate — success shape matches backend `VoucherValidateResponse`. */
export type VoucherValidateSuccess = {
  ok: true;
  status: string;
  remainingAmount: number;
  maxRedeemableAmount: number;
  expiresAtUtc: string;
  maskedCode: string;
};

export type VoucherValidateFailure = {
  ok: false;
  errorCode?: string;
  message?: string;
};

export type VoucherValidateResult = VoucherValidateSuccess | VoucherValidateFailure;

// Backend PaymentItemRequest: one item per cart line. Phase D: POS does not send modifierIds; add-ons are separate lines.
export interface PaymentItem {
  productId: string;
  quantity: number;
  taxType: 'standard' | 'reduced' | 'special';
  /** Required for IMEI-tracked catalog products. Not part of the RKSV payload. */
  imei?: string;
  /** Catalog variant metadata. Not part of the RKSV payload. */
  variantId?: string;
}

// Backend'deki CreatePaymentRequest ile uyumlu
export interface PaymentRequest {
  customerId: string; // Guid string formatında (00000000-0000-0000-0000-000000000000)
  items: PaymentItem[];
  payment: {
    method: string;
    tseRequired: boolean;
    amount?: number; // Opsiyonel
    /** Plaintext; only for method=voucher (single-code path). Never stored server-side on payment row. */
    voucherCode?: string;
    /** Multi-voucher split; amounts must sum to fiscal total when used instead of voucherCode. */
    voucherRedemptions?: VoucherRedemptionPayloadItem[];
    /** Confirmed card payment intent when method is card. */
    cardPaymentIntentId?: string;
    /** Hosted online payment id after gateway success (Kreditkarte / PayPal). */
    onlinePaymentId?: string;
    /** Cash handed over for this split tender. */
    tendered?: number;
  };
  /** Optional split tenders. Omit for the existing single-method flow. */
  payments?: Array<{
    method: string;
    tseRequired: boolean;
    amount: number;
    tendered?: number;
    cardPaymentIntentId?: string;
  }>;
  tableNumber: number;
  totalAmount: number;

  steuernummer?: string;
  /** Required: cash register row UUID from user settings (Kasse). */
  cashRegisterId: string;

  notes?: string;

  /** Optional idempotency key for this payment attempt. Same key on retry returns existing payment. */
  idempotencyKey?: string;

  /** Cash tendered (EUR), cash sales only. Backend stores it with the computed change. Omit for exact payment. */
  cashGiven?: number;

  /**
   * Optional tip in EUR. Not part of the RKSV total. The fiscal amount stays the catalog lines.
   * The same amount is also written into notes.
   */
  tipAmount?: number;

  /** Optional explicit customer classification (server infers when omitted). */
  customerKind?: CustomerKind;

  /** Full receipt cancellation (RKSV Storno); mutually exclusive with `isRefund`. */
  isStorno?: boolean;
  /** Partial refund; mutually exclusive with `isStorno`. */
  isRefund?: boolean;
  /** Original sale BelegNr when `isStorno` or `isRefund`. */
  originalReceiptNumber?: string;
  /** RKSV Storno reason when `isStorno`. */
  stornoReason?: 'FalscherBetrag' | 'KundeStorniert' | 'TechnischerFehler' | 'Anderes';
  /** Paid now, pickup later. Fiscal receipt is still created at payment time. */
  isPreorder?: boolean;
  preorderCustomerNotes?: string;
  /** Operational remaining amount due later (separate fiscal sale). */
  preorderRemainingAmount?: number;
  /** Existing Vorbestellung to apply this sale as Restzahlung. */
  preorderBalanceOrderId?: string;
  /** Optional non-fiscal prescription reference (vet). Not part of the RKSV payload. */
  prescriptionReference?: string;
  /** Optional taxi trip origin. Accepted only for the taxi vertical profile. */
  routeFrom?: string;
  /** Optional taxi trip destination. */
  routeTo?: string;
  /** Optional taxi distance in kilometres. */
  routeKm?: number;
  /** Optional taxi trip start (UTC). */
  tripStartedAtUtc?: string;
}

/** Backend'den gelen TSE/QR bilgisi - payment.tse */
export interface PaymentTseInfo {
  qrPayload?: string;
  isDemoFiscal?: boolean;
  /** True when POS should show the DEMO disclaimer (RKSV:ShowDemoLabel). Independent of isDemoFiscal. */
  showDemoLabel?: boolean;
  provider?: string;
  receiptNumber?: string;
}

/** FISCAL_COMPLETE = server confirmed; NON_FISCAL_PENDING = queued locally; SERVER_OFFLINE_QUEUED = server-side intent when TSE offline; FAILED = server error response or replay failure. */
export type FiscalPaymentStatus =
  'FISCAL_COMPLETE' | 'NON_FISCAL_PENDING' | 'SERVER_OFFLINE_QUEUED' | 'FAILED';

export interface PaymentResponse {
  success: boolean;
  /** True only after server accepted payment (fiscal path). */
  isSynced: boolean;
  fiscalStatus: FiscalPaymentStatus;
  /** Set when fiscalStatus is NON_FISCAL_PENDING */
  pendingQueueId?: string;
  paymentId: string;
  /** Server offline-queue intent id (SERVER_OFFLINE_QUEUED). */
  offlineTransactionId?: string;
  error?: string;
  message?: string;
  /** Present on LIMIT_EXCEEDED (server 409 or local offline-queue cap). */
  limitKey?: string;
  /** From POST /api/pos/payment failure envelope (`details.diagnosticCode`). */
  diagnosticCode?: string;
  tseSignature?: string;
  /** TSE / QR info from POST /api/pos/payment response */
  tse?: PaymentTseInfo;
  /** Plaintext ticket codes for print. Never mix with RKSV QR. */
  issuedTickets?: Array<{ code: string; displayCode?: string; validUntilUtc?: string | null }>;
  /** When false, payment succeeded but invoice was not persisted — operator attention required. */
  invoicePersisted?: boolean;
}

/** Hosted online payment (POST /api/pos/payment/initiate). Auth: POS JWT (loginIdentifier + clientApp: pos). */
export type OnlinePaymentStatusCode =
  | 'pending'
  | 'awaiting_action'
  | 'processing'
  | 'completed'
  | 'failed'
  | 'cancelled';

export type InitiateOnlinePaymentRequest = {
  cashRegisterId: string;
  amount: number;
  method: string;
  idempotencyKey: string;
  currency?: string;
  customerId?: string;
  tableNumber?: number;
  returnUrl?: string;
  cancelUrl?: string;
};

export type InitiateOnlinePaymentResponse = {
  onlinePaymentId: string;
  paymentIntentId?: string;
  status: OnlinePaymentStatusCode;
  redirectUrl?: string | null;
  hostedUrl?: string | null;
  provider?: string | null;
  paymentDetailsId?: string | null;
};

export type OnlinePaymentStatusResponse = {
  onlinePaymentId: string;
  status: OnlinePaymentStatusCode;
  redirectUrl?: string | null;
  paymentDetailsId?: string | null;
  paymentId?: string | null;
  errorCode?: string | null;
};

export interface Receipt {
  id: string;
  receiptNumber: string;
  items: {
    productName: string;
    quantity: number;
    price: number;
    taxType: string;
    totalPrice: number;
  }[];
  subtotal: number;
  taxStandard: number;
  taxReduced: number;
  taxSpecial: number;
  total: number;
  paymentMethod: string;
  timestamp: string;
  cashierId: string;
}

function unwrapVoucherValidateBody(raw: unknown): unknown {
  if (!raw || typeof raw !== 'object') return raw;
  const r = raw as Record<string, unknown>;
  return r.data ?? r.value ?? r.Value ?? raw;
}

const ONLINE_STATUS_CODES: ReadonlySet<string> = new Set([
  'pending',
  'awaiting_action',
  'processing',
  'completed',
  'failed',
  'cancelled',
]);

/**
 * Gateway / card intent amount is the remainder after voucher redemption.
 * When no voucher remainder is supplied, charge the cart gross total.
 */
export function resolveGatewayChargeAmount(input: {
  cartTotal: number;
  remainderAfterVoucher?: number | null;
}): number {
  const round2 = (n: number) => Math.round(n * 100) / 100;
  if (
    typeof input.remainderAfterVoucher === 'number' &&
    Number.isFinite(input.remainderAfterVoucher)
  ) {
    return round2(Math.max(0, input.remainderAfterVoucher));
  }
  return round2(input.cartTotal);
}

function coerceOnlinePaymentStatus(raw: unknown): OnlinePaymentStatusCode {
  const s = String(raw ?? '')
    .trim()
    .toLowerCase()
    .replace(/-/g, '_');
  if (s === 'awaiting_payment_gateway' || s === 'requires_action' || s === 'initiated') {
    return 'awaiting_action';
  }
  if (s === 'succeeded' || s === 'success' || s === 'paid' || s === 'gateway_succeeded' || s === 'completed') {
    return 'completed';
  }
  if (s === 'canceled') return 'cancelled';
  if (s === 'error' || s === 'declined') return 'failed';
  if (ONLINE_STATUS_CODES.has(s)) return s as OnlinePaymentStatusCode;
  return 'pending';
}

function unwrapOnlinePaymentPayload(raw: unknown): Record<string, unknown> {
  const layer = unwrapApiResponseLayer(raw);
  if (!isRecord(layer)) return {};
  if (isRecord(layer.data)) return layer.data;
  if (isRecord(layer.Data)) return layer.Data;
  return layer;
}

function pickString(row: Record<string, unknown>, keys: string[]): string | null {
  for (const key of keys) {
    const v = row[key];
    if (typeof v === 'string' && v.trim()) return v.trim();
  }
  return null;
}

function parseInitiateOnlinePaymentResponse(raw: unknown): InitiateOnlinePaymentResponse {
  const row = unwrapOnlinePaymentPayload(raw);
  const onlinePaymentId =
    pickString(row, ['onlinePaymentId', 'OnlinePaymentId', 'id', 'Id']) ?? '';
  const redirectUrl = pickString(row, [
    'redirectUrl',
    'RedirectUrl',
    'hostedUrl',
    'HostedUrl',
    'checkoutUrl',
    'CheckoutUrl',
  ]);
  return {
    onlinePaymentId,
    paymentIntentId:
      pickString(row, ['paymentIntentId', 'PaymentIntentId', 'payment_intent']) ?? undefined,
    status: coerceOnlinePaymentStatus(row.status ?? row.Status),
    redirectUrl,
    hostedUrl: pickString(row, ['hostedUrl', 'HostedUrl']),
    provider: pickString(row, ['provider', 'Provider']),
    paymentDetailsId: pickString(row, ['paymentDetailsId', 'PaymentDetailsId', 'paymentId', 'PaymentId']),
  };
}

function parseOnlinePaymentStatusResponse(
  raw: unknown,
  fallbackId: string
): OnlinePaymentStatusResponse {
  const row = unwrapOnlinePaymentPayload(raw);
  return {
    onlinePaymentId:
      pickString(row, ['onlinePaymentId', 'OnlinePaymentId', 'id', 'Id']) ?? fallbackId,
    status: coerceOnlinePaymentStatus(row.status ?? row.Status),
    redirectUrl: pickString(row, ['redirectUrl', 'RedirectUrl', 'hostedUrl', 'HostedUrl']),
    paymentDetailsId: pickString(row, ['paymentDetailsId', 'PaymentDetailsId']),
    paymentId: pickString(row, ['paymentId', 'PaymentId']),
    errorCode: pickString(row, ['errorCode', 'ErrorCode', 'error', 'Error']),
  };
}

function sleepMs(ms: number): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, ms);
  });
}

/** Backend refusal: refund on a voucher-paid sale (any amount, pure or mixed) — full storno only. */
export const VOUCHER_PARTIAL_REFUND_NOT_SUPPORTED_CODE = 'VOUCHER_PARTIAL_REFUND_NOT_SUPPORTED';

/** Deterministic server refusal of a refund; carries the backend `diagnosticCode`. */
export class PaymentRefundRejectedError extends Error {
  readonly diagnosticCode: string;

  constructor(diagnosticCode: string, message: string) {
    super(message);
    this.name = 'PaymentRefundRejectedError';
    this.diagnosticCode = diagnosticCode;
  }
}

/** Reads `details.diagnosticCode` from a POS error body (`{ success:false, message, details }`). */
export function readRefundDiagnosticCode(error: unknown): string | undefined {
  const body = readPosApiErrorBody(error);
  const details = body?.details;
  if (details && typeof details === 'object' && !Array.isArray(details)) {
    const code = (details as Record<string, unknown>).diagnosticCode;
    if (typeof code === 'string' && code.trim()) return code.trim();
  }
  return undefined;
}

class PaymentService {
  /** All payment HTTP uses `/api/pos/payment` — see `posPaymentPaths.ts` (canonical POS boundary). */
  private readonly baseUrl = POS_PAYMENT_API_PREFIX;

  /**
   * Validates a Gutschein for the current tenant (read-only).
   * Maps HTTP errors to `ok: false` with German-safe messages from caller/i18n.
   */
  async validateVoucher(voucherCode: string, amount?: number): Promise<VoucherValidateResult> {
    const trimmed = voucherCode?.trim() ?? '';
    try {
      const raw = await apiClient.post<unknown>(POS_VOUCHERS_VALIDATE_PATH, {
        voucherCode: trimmed,
        amount: amount != null && amount > 0 ? amount : undefined,
      });
      const d = unwrapVoucherValidateBody(raw) as Record<string, unknown> | null;
      const isValid = d?.ok === true || d?.isValid === true;
      if (d && isValid) {
        return {
          ok: true,
          status: String(d.status ?? ''),
          remainingAmount: Number(d.remainingAmount ?? 0),
          maxRedeemableAmount: Number(d.maxRedeemableAmount ?? d.remainingAmount ?? 0),
          expiresAtUtc: String(d.expiresAtUtc ?? d.expiresAt ?? ''),
          maskedCode: String(d.maskedCode ?? d.code ?? ''),
        };
      }
      return {
        ok: false,
        errorCode: typeof d?.errorCode === 'string' ? d.errorCode : undefined,
        message: typeof d?.message === 'string' ? d.message : undefined,
      };
    } catch (err: unknown) {
      const e = err as { status?: number; data?: unknown; message?: string };
      const data = e?.data as Record<string, unknown> | undefined;
      if (data && typeof data === 'object') {
        if (data.ok === false) {
          return {
            ok: false,
            errorCode: typeof data.errorCode === 'string' ? data.errorCode : undefined,
            message: typeof data.message === 'string' ? data.message : undefined,
          };
        }
      }
      return {
        ok: false,
        errorCode: e?.status === 404 ? 'NOT_FOUND' : 'NETWORK',
        message: e?.message,
      };
    }
  }

  async getPaymentMethods(cashRegisterId: string): Promise<PaymentMethod[]> {
    const raw = await apiClient.get<unknown>(posPaymentMethodsPath(cashRegisterId));
    const list = normalizeToPosPaymentMethods(raw);
    if (list.length === 0 && raw != null) {
      console.warn('[paymentService] No payment methods parsed from response:', raw);
    }
    return list;
  }

  /**
   * Starts a hosted online payment (Kreditkarte / PayPal).
   * Uses the authenticated POS session (`loginIdentifier` + `clientApp: pos` at login).
   */
  async initiateOnlinePayment(
    request: InitiateOnlinePaymentRequest
  ): Promise<InitiateOnlinePaymentResponse> {
    logger.info('online_payment.initiate_request', {
      method: request.method,
      cashRegisterId: request.cashRegisterId,
      hasReturnUrl: Boolean(request.returnUrl),
    });
    const raw = await apiClient.post<unknown>(posPaymentInitiatePath(), {
      cashRegisterId: request.cashRegisterId,
      amount: request.amount,
      currency: request.currency ?? 'EUR',
      method: request.method,
      idempotencyKey: request.idempotencyKey,
      customerId: request.customerId,
      tableNumber: request.tableNumber,
      returnUrl: request.returnUrl,
      cancelUrl: request.cancelUrl,
    });
    const parsed = parseInitiateOnlinePaymentResponse(raw);
    if (!parsed.onlinePaymentId) {
      logger.error('online_payment.initiate_missing_id', { method: request.method });
      throw new Error('Online-Zahlung konnte nicht gestartet werden.');
    }
    logger.info('online_payment.initiate_ok', {
      method: request.method,
      onlinePaymentId: parsed.onlinePaymentId,
      status: parsed.status,
      hasRedirectUrl: Boolean(parsed.redirectUrl ?? parsed.hostedUrl),
    });
    return parsed;
  }

  async getOnlinePaymentStatus(onlinePaymentId: string): Promise<OnlinePaymentStatusResponse> {
    const id = onlinePaymentId.trim();
    const raw = await apiClient.get<unknown>(posPaymentInitiateStatusPath(id));
    return parseOnlinePaymentStatusResponse(raw, id);
  }

  async pollOnlinePaymentStatus(
    onlinePaymentId: string,
    options?: {
      intervalMs?: number;
      timeoutMs?: number;
      signal?: AbortSignal;
      onStatus?: (status: OnlinePaymentStatusResponse) => void;
    }
  ): Promise<OnlinePaymentStatusResponse> {
    const intervalMs = options?.intervalMs ?? 2000;
    const timeoutMs = options?.timeoutMs ?? 180_000;
    const started = Date.now();
    let last: OnlinePaymentStatusResponse | null = null;

    while (Date.now() - started < timeoutMs) {
      if (options?.signal?.aborted) {
        throw new Error('ONLINE_PAYMENT_ABORTED');
      }
      last = await this.getOnlinePaymentStatus(onlinePaymentId);
      options?.onStatus?.(last);
      if (
        last.status === 'completed' ||
        last.status === 'failed' ||
        last.status === 'cancelled'
      ) {
        logger.info('online_payment.poll_terminal', {
          onlinePaymentId,
          status: last.status,
        });
        return last;
      }
      await sleepMs(intervalMs);
    }

    logger.warn('online_payment.poll_timeout', { onlinePaymentId });
    return (
      last ?? {
        onlinePaymentId,
        status: 'failed',
        errorCode: 'ONLINE_PAYMENT_TIMEOUT',
      }
    );
  }

  // Payment processing - Backend endpoint compatible
  /** Normalizes `items[*].taxType` (shared helper) before POST and before offline enqueue. */
  async processPayment(paymentRequest: PaymentRequest): Promise<PaymentResponse> {
    const idempotencyKey =
      paymentRequest.idempotencyKey?.trim() ||
      (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `${Date.now()}-${Math.random().toString(36).slice(2, 15)}`);
    const items = normalizePosPaymentItemsForRequest(paymentRequest.items);
    const req: PaymentRequest = { ...paymentRequest, idempotencyKey, items };

    debugPosPaymentTrace('process_payment_enter', {
      cashRegisterId: req.cashRegisterId,
      itemCount: req.items?.length ?? 0,
      method: req.payment?.method,
      idempotencyKey,
    });

    const devSnap = getDevelopmentModeClientSnapshot();
    if (devSnap?.simulateOffline === true && devSnap.forceOnline !== true) {
      const roll =
        typeof crypto !== 'undefined' && typeof crypto.getRandomValues === 'function'
          ? (() => {
              const b = new Uint32Array(1);
              crypto.getRandomValues(b);
              return b[0] % 100;
            })()
          : Math.floor(Math.random() * 100);
      if (roll < 25) {
        debugPosPaymentTrace('dev_simulate_offline_client', {});
        return {
          success: false,
          isSynced: false,
          fiscalStatus: 'FAILED',
          paymentId: '',
          error: 'DEV_SIMULATE_OFFLINE',
          message: 'Entwicklungsmodus: simulierte Ausfall / Offline.',
          invoicePersisted: false,
        };
      }
    }

    try {
      debugPosPaymentTrace('payment_api_request_start', { path: this.baseUrl });
      const response = await apiClient.post<any>(`${this.baseUrl}`, req);
      const normalized = this.normalizePaymentResponse(response);
      if (normalized.success) {
        debugPosPaymentTrace('payment_api_success', {
          paymentId: normalized.paymentId,
          fiscalStatus: normalized.fiscalStatus,
        });
        await removePendingByIdempotencyKey(idempotencyKey);
      } else {
        debugPosPaymentTrace('payment_api_error', {
          fiscalStatus: normalized.fiscalStatus,
          message: normalized.message,
          error: normalized.error,
        });
      }
      return normalized;
    } catch (error: unknown) {
      if (isPaymentTransportFailure(error)) {
        debugPosPaymentTrace('payment_api_transport_failure_queue', {
          message: error instanceof Error ? error.message : String(error),
        });
        const snap = getDevelopmentModeClientSnapshot();
        if (snap?.forceOnline === true) {
          return {
            success: false,
            isSynced: false,
            fiscalStatus: 'FAILED',
            paymentId: '',
            error: 'DEV_FORCE_ONLINE',
            message: 'Entwicklungsmodus: Online erzwungen — lokale Warteschlange deaktiviert.',
            invoicePersisted: false,
          };
        }
        if (shouldBlockVoucherOfflineQueue(req.payment)) {
          debugPosPaymentTrace('payment_api_transport_voucher_not_queued', {});
          return {
            success: false,
            isSynced: false,
            fiscalStatus: 'FAILED',
            paymentId: '',
            error: 'VOUCHER_REQUIRES_ONLINE',
            message: VOUCHER_OFFLINE_NOT_ALLOWED_MESSAGE_DE,
            invoicePersisted: false,
          };
        }
        if (isHostedOnlinePaymentMethod(req.payment?.method)) {
          debugPosPaymentTrace('payment_api_transport_online_not_queued', {
            method: req.payment?.method,
          });
          logger.warn('online_payment.not_queued_offline', { method: req.payment?.method });
          return {
            success: false,
            isSynced: false,
            fiscalStatus: 'FAILED',
            paymentId: '',
            error: 'ONLINE_PAYMENT_REQUIRES_ONLINE',
            message: 'Online-Zahlung ist offline nicht möglich.',
            invoicePersisted: false,
          };
        }
        const localPending = await getPendingPaymentQueue();
        const offlineCap = await resolveEffectiveOfflineTenantLimit(localPending.length);
        if (isOfflineQueueAtCap(offlineCap.current, offlineCap.limit)) {
          debugPosPaymentTrace('payment_api_transport_offline_limit', offlineCap);
          return {
            success: false,
            isSynced: false,
            fiscalStatus: 'FAILED',
            paymentId: '',
            error: 'LIMIT_EXCEEDED',
            limitKey: 'maxOfflineTransactions',
            message: i18n.t('payment:errors.limitOfflineQueue', {
              current: offlineCap.current,
              limit: offlineCap.limit,
            }),
            invoicePersisted: false,
          };
        }
        // Full cart snapshot on offline_orders (OfflineOrderManager.saveOrder) before
        // the legacy non-fiscal pending-payment queue. Do not call the React hook here.
        if (OFFLINE_CONFIG.ENABLE_OFFLINE_ORDERS && (req.items?.length ?? 0) > 0) {
          try {
            await saveOfflineOrderSnapshot(
              {
                paymentRequest: req,
                items: req.items,
                tableNumber: req.tableNumber,
                notes: req.notes,
              },
              req.payment.method
            );
          } catch (snapshotError) {
            console.warn('[paymentService] Offline order snapshot failed:', snapshotError);
          }
        }
        const payload = req as unknown as PendingPaymentPayload;
        const pendingQueueId = await enqueuePendingPayment(payload);
        return {
          success: false,
          isSynced: false,
          fiscalStatus: 'NON_FISCAL_PENDING',
          pendingQueueId,
          paymentId: '',
          error: 'NON_FISCAL_PENDING',
          message: 'Not fiscal: no server confirmation. Payment stored in pending queue only.',
          invoicePersisted: false,
        };
      }
      debugPosPaymentTrace('payment_api_error_throw', {
        message: error instanceof Error ? error.message : String(error),
      });
      throw normalizePaymentError(error);
    }
  }

  // Helper to handle inconsistent backend responses (e.g. nested Value object)
  private normalizePaymentResponse(response: any): PaymentResponse {
    // 1. Unwrap "Value" if present (ASP.NET Core ActionResult serialization issue)
    const outer = response?.Value ? response.Value : response;
    // Payment API v2 envelope: { success, data: { paymentId, ... } }
    let raw: any = outer;
    if (
      outer &&
      typeof outer === 'object' &&
      outer.data &&
      typeof outer.data === 'object' &&
      (outer.data.paymentId !== undefined ||
        outer.data.PaymentId !== undefined ||
        outer.data.nonFiscalOfflineQueued !== undefined ||
        outer.data.NonFiscalOfflineQueued !== undefined)
    ) {
      raw = outer.data;
    }

    // 2. Normalize Success
    // Check top-level success, data.Success, or Value.success
    const success =
      raw?.success === true ||
      raw?.Success === true ||
      raw?.data?.Success === true ||
      raw?.data?.success === true ||
      raw?.Value?.success === true ||
      raw?.Value?.Success === true;

    // 3. Normalize PaymentId (flat body, SuccessResponse data, Value wrapper, nested payment object)
    const tryExtractPaymentId = (o: unknown): string => {
      if (!o || typeof o !== 'object') return '';
      const r = o as Record<string, unknown>;
      const direct = r.paymentId ?? r.PaymentId;
      if (direct !== undefined && direct !== null && direct !== '') return String(direct);
      const pay = (r.payment ?? r.Payment) as Record<string, unknown> | undefined;
      if (pay && typeof pay === 'object') {
        const id = pay.id ?? pay.Id;
        if (id !== undefined && id !== null && id !== '') return String(id);
      }
      return '';
    };
    const paymentId =
      tryExtractPaymentId(raw) ||
      tryExtractPaymentId(raw?.Value) ||
      tryExtractPaymentId(raw?.data) ||
      tryExtractPaymentId(raw?.Data) ||
      '';

    // 4. Normalize Message
    const message =
      raw?.message ||
      raw?.Message ||
      raw?.data?.Message ||
      (success ? 'Payment successful' : 'Payment failed');

    const details = (raw?.details ?? raw?.Details ?? raw?.data?.details ?? raw?.data?.Details) as
      Record<string, unknown> | undefined;
    const diagnosticCode =
      (typeof details?.diagnosticCode === 'string' ? details.diagnosticCode : undefined) ??
      (typeof details?.code === 'string' ? details.code : undefined) ??
      (typeof raw?.code === 'string' ? raw.code : undefined);

    // 5. Normalize TseSignature
    const tseSignature =
      raw?.tseSignature ||
      raw?.TseSignature ||
      raw?.payment?.tseSignature ||
      raw?.data?.Payment?.TseSignature;

    // 6. Normalize TSE info (qrPayload, isDemoFiscal, provider)
    const rawTse =
      raw?.tse ||
      raw?.Tse ||
      raw?.data?.tse ||
      raw?.data?.Tse ||
      raw?.Value?.tse ||
      raw?.Value?.Tse;
    const tse: PaymentTseInfo | undefined = rawTse
      ? {
          qrPayload: rawTse.qrPayload ?? rawTse.QrPayload,
          isDemoFiscal: rawTse.isDemoFiscal ?? rawTse.IsDemoFiscal,
          showDemoLabel:
            typeof (rawTse.showDemoLabel ?? rawTse.ShowDemoLabel) === 'boolean'
              ? Boolean(rawTse.showDemoLabel ?? rawTse.ShowDemoLabel)
              : undefined,
          provider: rawTse.provider ?? rawTse.Provider,
          receiptNumber: rawTse.receiptNumber ?? rawTse.ReceiptNumber,
        }
      : undefined;

    const issuedRaw =
      raw?.issuedTickets ??
      raw?.IssuedTickets ??
      raw?.data?.issuedTickets ??
      raw?.data?.IssuedTickets ??
      raw?.data?.Data?.issuedTickets;
    const issuedTickets = Array.isArray(issuedRaw)
      ? issuedRaw
          .map((item) => {
            const row = item as Record<string, unknown>;
            const code = String(row.code ?? row.Code ?? '').trim();
            if (!code) return null;
            return {
              code,
              displayCode: String(row.displayCode ?? row.DisplayCode ?? ''),
              validUntilUtc: (row.validUntilUtc ?? row.ValidUntilUtc ?? null) as string | null,
            };
          })
          .filter((item): item is NonNullable<typeof item> => item != null)
      : undefined;

    const invoicePersisted = raw?.invoicePersisted !== false;

    const nonFiscalOfflineQueued =
      raw?.nonFiscalOfflineQueued === true || raw?.NonFiscalOfflineQueued === true;
    const offlineTxRaw = raw?.offlineTransactionId ?? raw?.OfflineTransactionId;
    const offlineTransactionId =
      offlineTxRaw !== undefined && offlineTxRaw !== null && String(offlineTxRaw).length > 0
        ? String(offlineTxRaw)
        : undefined;

    if (success && nonFiscalOfflineQueued) {
      return {
        success: true,
        isSynced: true,
        fiscalStatus: 'SERVER_OFFLINE_QUEUED',
        paymentId: offlineTransactionId ?? '',
        offlineTransactionId,
        message:
          typeof message === 'string' && message.length > 0
            ? message
            : 'Payment queued for fiscal signing when TSE is available.',
        tseSignature,
        tse,
        invoicePersisted: false,
      };
    }

    return {
      success: !!success,
      isSynced: !!success,
      fiscalStatus: success ? 'FISCAL_COMPLETE' : 'FAILED',
      paymentId,
      message,
      diagnosticCode,
      tseSignature,
      tse,
      issuedTickets,
      invoicePersisted,
      error: success ? undefined : message,
    };
  }

  /** Loads persisted fiscal receipt from GET /Receipts/by-payment/{paymentId}. */
  async createReceipt(paymentId: string): Promise<Receipt> {
    try {
      const d = await apiClient.get<{
        receiptId?: string;
        receiptNumber?: string;
        paymentId?: string;
        items?: {
          name?: string;
          quantity?: number;
          unitPrice?: number;
          taxType?: string;
          totalPrice?: number;
        }[];
        subTotal?: number;
        taxAmount?: number;
        grandTotal?: number;
        payments?: { method?: string }[];
        date?: string;
        cashierId?: string;
        CashierId?: string;
        cashierDisplayName?: string;
        CashierDisplayName?: string;
        taxRates?: { taxAmount?: number; rate?: number }[];
      }>(`/Receipts/by-payment/${paymentId}`);

      const std = d.taxRates?.find((t) => t.rate === 20 || t.rate === 20.0)?.taxAmount ?? 0;
      const red = d.taxRates?.find((t) => t.rate === 10 || t.rate === 10.0)?.taxAmount ?? 0;
      const spec = d.taxRates?.find((t) => t.rate === 13 || t.rate === 13.0)?.taxAmount ?? 0;

      return {
        id: d.receiptId ?? paymentId,
        receiptNumber: d.receiptNumber ?? paymentId,
        items: (d.items ?? []).map((i) => ({
          productName: i.name ?? '',
          quantity: i.quantity ?? 0,
          price: i.unitPrice ?? 0,
          taxType: String(i.taxType ?? ''),
          totalPrice: i.totalPrice ?? 0,
        })),
        subtotal: d.subTotal ?? 0,
        taxStandard: std,
        taxReduced: red,
        taxSpecial: spec,
        total: d.grandTotal ?? 0,
        paymentMethod: d.payments?.[0]?.method ?? 'cash',
        timestamp: d.date ?? new Date().toISOString(),
        cashierId: d.cashierId ?? d.CashierId ?? '',
      };
    } catch (e) {
      console.error('[Receipt] Persisted receipt not available:', e);
      throw new Error(
        'Kein fiscal hinterlegter Beleg (Server). Bitte Verbindung prüfen oder Zahlung erneut abrufen.'
      );
    }
  }

  /**
   * RKSV fiş için QR PNG'yi base64 data URL olarak getirir.
   * Backend GET /api/pos/payment/{id}/qr.png.
   * CORS/offline sorunlarını önlemek için print template'e data URL gömülür.
   */
  async getQrPngAsBase64(paymentId: string): Promise<string | null> {
    try {
      const token = await sessionManager.getAccessToken();
      const rawUrl = posPaymentQrPngAbsoluteUrl(API_BASE_URL, paymentId);
      const { url, headers } = await resolveTenantFetchRequest(
        rawUrl,
        token ? { Authorization: `Bearer ${token}` } : {}
      );
      const res = await fetch(url, { headers });
      if (!res.ok) {
        console.warn('[PaymentService] QR fetch failed:', res.status, res.statusText);
        return null;
      }
      const arrayBuffer = await res.arrayBuffer();
      const base64 = Buffer.from(arrayBuffer).toString('base64');
      return `data:image/png;base64,${base64}`;
    } catch (e) {
      console.warn('[PaymentService] QR fetch error:', e);
      return null;
    }
  }

  // Get receipt data for printing
  async getReceipt(paymentId: string): Promise<any> {
    try {
      const response = await apiClient.get<unknown>(posPaymentByIdPath(paymentId, 'receipt'));
      return unwrapApiResponseLayer(response);
    } catch (error) {
      console.error('Receipt fetch failed:', error);
      throw error;
    }
  }

  // Payment history (canonical POS history API)
  async getPaymentHistory(
    limit: number = 50,
    offset: number = 0,
    hours: number = 24,
    cashRegisterId?: string | null
  ) {
    try {
      return await fetchPaymentHistory({ limit, offset, hours, cashRegisterId });
    } catch (error) {
      console.error('Payment history fetch failed:', error);
      return parsePaymentHistoryResponse(null);
    }
  }

  // Belirli bir ödeme
  async getPaymentById(id: string): Promise<PaymentResponse> {
    try {
      const response = await apiClient.get<PaymentResponse>(posPaymentByIdPath(id));
      return response;
    } catch (error) {
      console.error('Payment fetch failed:', error);
      return {
        success: false,
        isSynced: false,
        fiscalStatus: 'FAILED',
        paymentId: '',
        error: 'Payment not found',
      };
    }
  }

  // Ödeme iptal
  async cancelPayment(paymentId: string, reason?: string): Promise<any> {
    try {
      const response = await apiClient.post<any>(posPaymentByIdPath(paymentId, 'cancel'), {
        reason: reason || 'Kasiyer tarafından iptal edildi',
      });
      return response;
    } catch (error) {
      console.error('Payment cancellation failed:', error);
      throw new Error('Storno erfordert Serververbindung (RKSV). Bitte online erneut versuchen.');
    }
  }

  // Ödeme iade
  async refundPayment(id: string, amount: number, reason: string): Promise<PaymentResponse> {
    try {
      const { ensurePosPinOverride } = await import('../posPin/posPinSession');
      const allowed = await ensurePosPinOverride('refund', 'Rückerstattung durchführen');
      if (!allowed) {
        throw new Error('POS PIN required');
      }
      const response = await apiClient.post<PaymentResponse>(posPaymentByIdPath(id, 'refund'), {
        amount,
        reason,
      });
      return response;
    } catch (error) {
      console.error('Payment refund failed:', error);
      // Deterministic server refusal: keep the code so the UI can show an actionable message.
      if (readRefundDiagnosticCode(error) === VOUCHER_PARTIAL_REFUND_NOT_SUPPORTED_CODE) {
        throw new PaymentRefundRejectedError(
          VOUCHER_PARTIAL_REFUND_NOT_SUPPORTED_CODE,
          i18n.t('paymentHistory:errors.voucherPartialRefundNotSupported')
        );
      }
      throw new Error(
        'Erstattung erfordert Serververbindung (RKSV). Bitte online erneut versuchen.'
      );
    }
  }

  /**
   * @deprecated Backend has no daily-report route. Use Tagesabschluss/statistics or
   * date-range payments instead. This method throws; do not use in new code.
   */
  async getDailyPaymentReport(_date: string): Promise<{
    totalPayments: number;
    totalAmount: number;
    paymentMethodBreakdown: Record<string, number>;
    payments: PaymentResponse[];
  }> {
    throw new Error(
      'getDailyPaymentReport is unsupported: backend does not expose daily-report. Use Tagesabschluss statistics or payment date-range APIs.'
    );
  }

  // Ödeme istatistikleri
  async getPaymentStatistics(period: 'day' | 'week' | 'month' | 'year'): Promise<{
    totalPayments: number;
    totalAmount: number;
    averageAmount: number;
    topPaymentMethods: { method: string; count: number; amount: number }[];
  }> {
    try {
      const raw = await apiClient.get<unknown>(
        `${this.baseUrl}/statistics?period=${encodeURIComponent(period)}`
      );
      const layer = unwrapApiResponseLayer(raw);
      const payload =
        isRecord(layer) && layer.data != null && typeof layer.data === 'object'
          ? layer.data
          : layer;
      return payload as {
        totalPayments: number;
        totalAmount: number;
        averageAmount: number;
        topPaymentMethods: { method: string; count: number; amount: number }[];
      };
    } catch (error) {
      console.error('Payment statistics failed:', error);
      throw new Error('Statistik nicht verfügbar (keine Serververbindung oder Fehler).');
    }
  }

  /**
   * Retry pending NON_FISCAL rows against POST /api/pos/payment.
   * Returns count of successfully synced entries.
   */
  async syncOfflinePayments(): Promise<number> {
    try {
      const { processed } = await flushPendingPaymentQueue();
      return processed;
    } catch (error) {
      console.error('Payment sync failed:', error);
      return 0;
    }
  }

  /** Expose full sync result for UI/logging. */
  async syncPendingPaymentQueue(): Promise<{ processed: number; failed: number }> {
    return await flushPendingPaymentQueue();
  }

  /** NON_FISCAL rows waiting for server POST /api/pos/payment (isSynced false). */
  async listPendingNonFiscalPayments() {
    return await getPendingPaymentQueue();
  }
}

export const paymentService = new PaymentService();
export default paymentService;
