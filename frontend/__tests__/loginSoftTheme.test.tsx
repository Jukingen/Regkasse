import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import LoginScreen from '../app/(auth)/login';
import { SoftColorsDark, SoftColorsLight } from '../constants/SoftTheme';
import '../i18n';

const appearance = { isDark: true };

jest.mock('../contexts/ThemeContext', () => ({
  useTheme: () => ({
    isDark: appearance.isDark,
    themeMode: appearance.isDark ? 'dark' : 'light',
    setThemeMode: () => undefined,
    theme: {},
  }),
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({
    login: () => Promise.resolve(),
    isAuthenticated: false,
    isAuthReady: false,
  }),
}));

jest.mock('../services/verticalProfiles/posTenantBootstrap', () => ({
  loadPublicPosTenantProfile: () => Promise.resolve(null),
  bootstrapPosTenantSlug: () => Promise.resolve(),
}));

jest.mock('../services/verticalProfiles/posOnboarding', () => ({
  loginIndustrySubtitle: () => '',
}));

jest.mock('../services/customerApp/customerTenantSlug', () => ({
  normalizeCustomerTenantSlug: () => null,
}));

jest.mock('../services/tenant/tenantStorage', () => ({
  tenantStorage: {
    getTenantSlug: () => Promise.resolve(null),
  },
}));

jest.mock('../utils/loginErrorHandler', () => ({
  getLoginFailure: () => ({ message: 'failed' }),
}));

jest.mock('../utils/licenseLockoutSnapshot', () => ({
  loadLicenseLockoutSnapshot: () => Promise.resolve(null),
}));

jest.mock('expo-router', () => ({
  useRouter: () => ({ replace: () => undefined, push: () => undefined }),
  useLocalSearchParams: () => ({}),
}));

jest.mock('../src/components/common/WaveLoader', () => {
  const React = require('react') as typeof import('react');
  const { View } = require('react-native') as typeof import('react-native');
  return {
    WaveLoader: ({ color }: { color?: string }) =>
      React.createElement(View, { testID: 'login-loader', accessibilityLabel: color }),
  };
});

function rootBackground(view: { toJSON: () => unknown }): string | undefined {
  const tree = view.toJSON() as { props?: { style?: unknown } } | unknown[] | null;
  if (!tree || Array.isArray(tree)) return undefined;
  const flat = StyleSheet.flatten(
    tree.props?.style as Parameters<typeof StyleSheet.flatten>[0]
  ) as { backgroundColor?: string } | undefined;
  return flat?.backgroundColor;
}

describe('login SoftTheme', () => {
  beforeEach(() => {
    appearance.isDark = true;
  });

  it('paints the bootstrap gate with the dark background when isDark is true', async () => {
    const view = await render(<LoginScreen />);
    expect(rootBackground(view)).toBe(SoftColorsDark.bgPrimary);
    expect(view.getByTestId('login-loader').props.accessibilityLabel).toBe(SoftColorsDark.focusRing);
  });

  it('paints the bootstrap gate with the light background when isDark is false', async () => {
    appearance.isDark = false;
    const view = await render(<LoginScreen />);
    expect(rootBackground(view)).toBe(SoftColorsLight.bgPrimary);
    expect(view.getByTestId('login-loader').props.accessibilityLabel).toBe(SoftColorsLight.focusRing);
  });
});
