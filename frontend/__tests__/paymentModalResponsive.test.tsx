import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import PaymentModal from '../components/PaymentModal';
import { ThemeProvider } from '../contexts/ThemeContext';
import { changeLanguage } from '../i18n';

const windowState = { width: 390 };

jest.mock('../utils/posWindowWidth', () => ({
  usePosWindowWidth: () => windowState.width,
}));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

jest.mock('../config', () => ({
  API_BASE_URL: 'http://localhost:5184/api',
}));

jest.mock('../services/api/config', () => ({
  apiClient: {
    get: jest.fn(),
    post: jest.fn(),
    put: jest.fn(),
  },
  resolveTenantFetchRequest: jest.fn(),
}));

jest.mock('../components/PaymentSuccessQr', () => ({
  PaymentSuccessQr: () => null,
}));

jest.mock('../components/CardPaymentModal', () => ({
  __esModule: true,
  default: () => null,
}));

jest.mock('../components/VoucherScanner', () => ({
  VoucherScanner: () => null,
}));

jest.mock('../components/StornoRefundSelection', () => ({
  __esModule: true,
  default: () => null,
}));

jest.mock('../components/OfflineLimitReachedModal', () => ({
  OfflineLimitReachedModal: () => null,
}));

jest.mock('../services/api/paymentService', () => ({
  paymentService: {},
  resolveGatewayChargeAmount: () => 0,
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({ user: { id: 'u1', role: 'Cashier', permissions: ['payment.take'] } }),
}));

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalFeatures: () => ({
    posFeatures: { storno: true, voucher: true, tips: false },
    posChrome: { quickCashButtons: [10, 20, 50], tipOptions: [5, 10] },
  }),
}));

jest.mock('../hooks/usePosPermissions', () => ({
  usePosPermissions: () => ({ canMakePayment: true, canReprintReceipt: true }),
}));

jest.mock('../hooks/useLicenseStatus', () => ({
  useLicenseStatus: () => ({ status: { isValid: true } }),
}));

jest.mock('../contexts/MaintenanceContext', () => ({
  useMaintenance: () => ({ isBlocking: false }),
}));

jest.mock('../hooks/useTimeSyncStatus', () => ({
  useTimeSyncStatus: () => ({
    refetch: async () => undefined,
    timeSyncCritical: false,
    timeSyncWarningBand: false,
  }),
}));

jest.mock('../contexts/SystemContext', () => ({
  useSystem: () => ({ isOnline: true }),
}));

jest.mock('../hooks/useTseHealth', () => ({
  useTseHealth: () => ({ status: 'Online', requiresFiscalSignature: true }),
}));

jest.mock('../hooks/usePayment', () => ({
  usePayment: () => ({
    loading: false,
    methodsLoading: false,
    error: null,
    paymentMethods: [{ type: 'cash', name: 'Bar', requiresReceivedAmount: true }],
    getPaymentMethods: async () => [],
    validateVoucher: async () => undefined,
    processPayment: jest.fn(),
    clearError: jest.fn(),
  }),
}));

jest.mock('../hooks/usePosCashRegisterAssignment', () => ({
  usePosCashRegisterAssignment: () => ({
    cashRegisterId: '3f2b8c1e-6d4a-4f7e-9b0a-1c2d3e4f5a6b',
    cashRegisterResolved: true,
    settingsLoadFailed: false,
    retryUserSettingsLoad: jest.fn(),
    registerPicklist: [],
    registerListLoading: false,
    registerListFailureKind: null,
    registerListEmptyReason: null,
    refetchRegisterList: jest.fn(),
    savingRegisterId: null,
    hasValidCashRegisterId: true,
    isRegisterGateBlockingPayment: false,
    handlePersistCashRegister: jest.fn(),
    refreshPosReadiness: jest.fn(),
    posReadinessLoading: false,
    posReadinessError: false,
    posReadinessNextAction: null,
    posReadinessMessageCode: null,
    posReadinessRegisterStatus: null,
  }),
}));

jest.mock('../hooks/useCashRegisterOutage', () => ({
  useCashRegisterOutage: () => ({ isOutage: false }),
}));

jest.mock('../contexts/CartContext', () => ({
  useCart: () => ({
    ensurePaymentIdempotencyKey: async () => 'cart-scoped-idempotency-key',
  }),
}));

jest.mock('react-native-safe-area-context', () => ({
  useSafeAreaInsets: () => ({ top: 0, right: 0, bottom: 0, left: 0 }),
}));

function renderPayment() {
  return render(
    <ThemeProvider>
    <PaymentModal
      visible
      onClose={() => undefined}
      onSuccess={() => undefined}
      cartItems={[
        {
          id: 'line-1',
          productId: 'p1',
          productName: 'Kaffee',
          quantity: 1,
          unitPrice: 3.5,
          totalPrice: 3.5,
        },
      ]}
      grandTotalGross={3.5}
    />
    </ThemeProvider>
  );
}

describe('PaymentModal responsive presentation', () => {
  beforeEach(async () => {
    await changeLanguage('de');
  });

  it('renders full-screen on phone width', async () => {
    windowState.width = 390;
    await renderPayment();
    const sheet = await screen.findByTestId('payment-modal-fullscreen');
    const flat = StyleSheet.flatten(sheet.props.style);
    expect(flat.flex).toBe(1);
    expect(flat.maxHeight).toBe('100%');
    expect(screen.queryByTestId('payment-modal-tablet')).toBeNull();
  });

  it('renders a tablet modal at 768dp and above', async () => {
    windowState.width = 768;
    await renderPayment();
    expect(await screen.findByTestId('payment-modal-tablet')).toBeTruthy();
    expect(screen.queryByTestId('payment-modal-fullscreen')).toBeNull();
  });
});
