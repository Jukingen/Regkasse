import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render } from '@testing-library/react-native';
import React from 'react';
import { StyleSheet } from 'react-native';

import AdminMenuScreen from '../app/(screens)/admin-menu';
import SimpleTodoScreen from '../app/(screens)/simple-todo';
import TaskSuggestionsScreen from '../app/(screens)/task-suggestions';
import TaskMasterScreen from '../app/(screens)/taskmaster';
import CustomerDashboardPage from '../app/customer/dashboard';
import CustomerAppEntry from '../app/customer/index';
import OrderTrackerPage from '../app/order-tracker';
import SimpleTodo from '../components/SimpleTodo';
import TaskMasterDashboard from '../components/TaskMasterDashboard';
import TaskSuggestionsDemo from '../components/TaskSuggestionsDemo';
import { TenantSelector } from '../components/customerApp/TenantSelector';
import { SoftColorsDark } from '../constants/SoftTheme';
import { changeLanguage } from '../i18n';

const appearance = { isDark: true };

jest.mock('../contexts/ThemeContext', () => ({
  useTheme: () => ({
    isDark: appearance.isDark,
    themeMode: appearance.isDark ? 'dark' : 'light',
    setThemeMode: () => undefined,
    theme: {},
  }),
}));

jest.mock('expo-router', () => {
  const { useEffect } = jest.requireActual<typeof import('react')>('react');
  return {
    Stack: { Screen: () => null },
    useRouter: () => ({ back: jest.fn(), push: jest.fn() }),
    useLocalSearchParams: () => ({}),
    useFocusEffect: (callback: () => void | (() => void)) => {
      useEffect(callback, [callback]);
    },
  };
});

jest.mock('expo-linking', () => ({
  useLinkingURL: () => null,
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({
    user: { id: 'u1', email: 'manager@example.com', role: 'Manager', roles: ['Manager'] },
    isLoading: false,
    isAuthenticated: true,
  }),
}));

jest.mock('../services/tenant/tenantStorage', () => ({
  getCurrentTenantSlug: async () => 'dev',
}));

jest.mock('../utils/openAdmin', () => ({
  openAdmin: async () => true,
}));

jest.mock('../hooks/useOrderStatus', () => ({
  useOrderStatus: () => ({
    order: null,
    isLoading: false,
    error: null,
    notFound: false,
    fetchOrder: jest.fn(async () => null),
  }),
}));

jest.mock('../hooks/useCustomerDashboard', () => ({
  useCustomerDashboard: () => ({
    dashboard: null,
    isLoading: false,
    error: null,
    notFound: false,
    loadDashboard: jest.fn(async () => undefined),
    reset: jest.fn(),
  }),
}));

jest.mock('../services/tenant/devTenant', () => ({
  getEnvDevTenantSlug: () => null,
}));

jest.mock('../services/customerApp/customerTenantStorage', () => ({
  clearCustomerTenantSlug: async () => undefined,
  getTenantSlug: async () => null,
  parseTenantSlugFromPayload: () => null,
  setCustomerTenantSlug: async () => undefined,
}));

jest.mock('../services/customerApp/publicTenantApi', () => ({
  loadTenant: async () => {
    throw new Error('unused');
  },
  loadTenantMenu: async () => ({ slug: 'dev', currency: 'EUR', items: [] }),
}));

jest.mock('../services/linking/deepLinking', () => ({
  resolveDeepLink: () => null,
}));

jest.mock('../hooks/useTaskMaster', () => ({
  __esModule: true,
  default: () => ({
    tasks: [],
    loading: false,
    error: null,
    createTask: jest.fn(async () => null),
    updateTask: jest.fn(async () => true),
    deleteTask: jest.fn(async () => true),
    refreshTasks: jest.fn(async () => undefined),
    filterTasks: jest.fn(() => []),
    searchTasks: jest.fn(() => []),
    analyzeTask: jest.fn(async () => null),
    generateTaskSuggestions: jest.fn(async () => []),
    getRksvComplianceTasks: jest.fn(() => []),
    getTseRequiredTasks: jest.fn(() => []),
    getCriticalTasks: jest.fn(() => []),
    isReady: true,
  }),
}));

jest.mock('../hooks/useEnhancedTaskMaster', () => ({
  __esModule: true,
  default: () => ({
    getAISuggestions: jest.fn(async () => []),
  }),
}));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

jest.mock('react-native', () => {
  const RN = jest.requireActual<typeof import('react-native')>('react-native');
  const Picker = ({ children }: { children?: React.ReactNode }) => children ?? null;
  Picker.Item = () => null;
  return Object.assign(RN, { Picker });
});

function collectBackgrounds(node: unknown, found: string[] = []): string[] {
  if (!node) return found;
  if (Array.isArray(node)) {
    node.forEach((child) => collectBackgrounds(child, found));
    return found;
  }
  if (typeof node !== 'object') return found;
  const tree = node as { props?: { style?: unknown }; children?: unknown };
  const flat = StyleSheet.flatten(
    tree.props?.style as Parameters<typeof StyleSheet.flatten>[0]
  ) as { backgroundColor?: string } | undefined;
  if (flat?.backgroundColor) found.push(flat.backgroundColor);
  collectBackgrounds(tree.children, found);
  return found;
}

function expectDarkSurface(view: { toJSON: () => unknown }) {
  const backgrounds = collectBackgrounds(view.toJSON());
  expect(backgrounds).toContain(SoftColorsDark.bgPrimary);
}

describe('remaining POS screens SoftTheme dark appearance', () => {
  beforeEach(async () => {
    appearance.isDark = true;
    await changeLanguage('de');
  });

  it('paints TaskMasterScreen with SoftColorsDark when isDark is true', async () => {
    const view = await render(<TaskMasterScreen />);
    expectDarkSurface(view);
  });

  it('paints TaskMasterDashboard with SoftColorsDark when isDark is true', async () => {
    const view = await render(<TaskMasterDashboard visible onClose={() => undefined} />);
    expectDarkSurface(view);
  });

  it('paints SimpleTodo with SoftColorsDark when isDark is true', async () => {
    const view = await render(<SimpleTodo />);
    expectDarkSurface(view);
  });

  it('paints SimpleTodoScreen wrapper without throwing in dark mode', async () => {
    await render(<SimpleTodoScreen />);
  });

  it('paints TaskSuggestionsDemo with SoftColorsDark when isDark is true', async () => {
    const view = await render(<TaskSuggestionsDemo />);
    expectDarkSurface(view);
  });

  it('paints TaskSuggestionsScreen wrapper without throwing in dark mode', async () => {
    await render(<TaskSuggestionsScreen />);
  });

  it('paints OrderTrackerPage with SoftColorsDark when isDark is true', async () => {
    const view = await render(<OrderTrackerPage />);
    expectDarkSurface(view);
  });

  it('paints CustomerDashboardPage with SoftColorsDark when isDark is true', async () => {
    const view = await render(<CustomerDashboardPage />);
    expectDarkSurface(view);
  });

  it('paints CustomerAppEntry boot surface with SoftColorsDark when isDark is true', async () => {
    const view = await render(<CustomerAppEntry />);
    expectDarkSurface(view);
  });

  it('paints TenantSelector with SoftColorsDark when isDark is true', async () => {
    const view = await render(<TenantSelector onSelect={() => undefined} />);
    expectDarkSurface(view);
  });

  it('paints AdminMenuScreen with SoftColorsDark when isDark is true', async () => {
    const view = await render(<AdminMenuScreen />);
    expectDarkSurface(view);
  });
});
