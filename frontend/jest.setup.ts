/**
 * Global Jest setup for the Expo / React Native POS app (jest-expo preset).
 * Keep this file free of describe/test blocks — it is not a suite.
 */

jest.mock('@react-native-async-storage/async-storage', () =>
  require('@react-native-async-storage/async-storage/jest/async-storage-mock')
);

// Lightweight SVG / QR mocks for unit tests (native SVG is unavailable in Jest).
jest.mock('react-native-svg', () => {
  const React = require('react');
  const Mock = (props: { children?: React.ReactNode; testID?: string }) =>
    React.createElement('Svg', props, props.children);
  return {
    __esModule: true,
    default: Mock,
    Svg: Mock,
    Path: 'Path',
    Rect: 'Rect',
    Circle: 'Circle',
    Line: 'Line',
    Polyline: 'Polyline',
    Text: 'Text',
    G: 'G',
    Defs: 'Defs',
    ClipPath: 'ClipPath',
    LinearGradient: 'LinearGradient',
    Stop: 'Stop',
  };
});

jest.mock('react-native-qrcode-svg', () => {
  const React = require('react');
  const { View } = require('react-native');
  return {
    __esModule: true,
    default: ({ value, size, testID }: { value?: string; size?: number; testID?: string }) =>
      React.createElement(View, {
        testID: testID ?? 'mock-qrcode-svg',
        accessibilityLabel: value,
        style: { width: size, height: size },
      }),
  };
});

// Ensure React Native / Expo code paths see a development flag.
(globalThis as { __DEV__?: boolean }).__DEV__ = true;

// POS UI flags default on in unit tests, matching production defaults for the
// five cashier variation flags. Tests that assert hidden/visible override this mock.
jest.mock('./contexts/FeatureFlagContext', () => ({
  POS_FEATURE_FLAG_ENABLE_GASTRO_EXTRA_BUTTONS: 'EnableGastroExtraButtons',
  POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY: 'EnableQuickQuantity',
  POS_FEATURE_FLAG_ENABLE_SPLIT_PAYMENT: 'EnableSplitPayment',
  POS_FEATURE_FLAG_ENABLE_BARCODE_SCAN: 'EnableBarcodeScan',
  POS_FEATURE_FLAG_ENABLE_TABLE_OPS: 'EnableTableOps',
  POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE: 'EnablePinOverride',
  FeatureFlagProvider: ({ children }: { children: unknown }) => children,
  useFeatureFlagContext: () => ({
    flags: {},
    isLoading: false,
    isLoaded: true,
    refresh: async () => undefined,
  }),
  useFeatureFlag: () => true,
}));

jest.mock('./hooks/useFeatureFlag', () => jest.requireMock('./contexts/FeatureFlagContext'));

// Component tests often render without ThemeProvider. Keep the real provider when
// a test wraps it; otherwise fall back to the light SoftTheme appearance.
jest.mock('./contexts/ThemeContext', () => {
  const actual = jest.requireActual('./contexts/ThemeContext') as typeof import('./contexts/ThemeContext');
  return {
    ...actual,
    useTheme: () => {
      try {
        return actual.useTheme();
      } catch {
        return {
          isDark: false,
          themeMode: 'light' as const,
          setThemeMode: () => undefined,
          theme: {},
        };
      }
    },
  };
});

// Quiet noisy logs during unit tests; keep errors visible.
const originalError = console.error;
beforeAll(() => {
  jest.spyOn(console, 'log').mockImplementation(() => {});
  jest.spyOn(console, 'warn').mockImplementation(() => {});
});

afterAll(() => {
  jest.restoreAllMocks();
});

beforeEach(() => {
  console.error = (...args: unknown[]) => {
    const first = args[0];
    if (
      typeof first === 'string' &&
      first.includes('Warning: ReactDOM.render is no longer supported')
    ) {
      return;
    }
    originalError.call(console, ...args);
  };
});

afterEach(() => {
  console.error = originalError;
  jest.clearAllMocks();
});
