import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';

import PaymentModal from '../components/PaymentModal';
import { ThemeProvider } from '../contexts/ThemeContext';
import { changeLanguage } from '../i18n';

const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_SPLIT_PAYMENT: 'EnableSplitPayment',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

jest.mock('../utils/posWindowWidth', () => ({
  usePosWindowWidth: () => 390,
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

jest.mock('../contexts/CartContext', () => ({
  useCart: () => ({
    ensurePaymentIdempotencyKey: async () => 'cart-scoped-idempotency-key',
  }),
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

describe('PaymentModal split payment flag', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReset();
  });

  it('hides split payment when EnableSplitPayment is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    await renderPayment();
    expect(await screen.findByTestId('payment-modal-fullscreen')).toBeTruthy();
    expect(screen.queryByTestId('payment-split-toggle')).toBeNull();
  });

  it('shows split payment when EnableSplitPayment is true', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await renderPayment();
    expect(await screen.findByTestId('payment-split-toggle')).toBeTruthy();
    expect(mockUseFeatureFlag).toHaveBeenCalledWith('EnableSplitPayment');
  });
});
