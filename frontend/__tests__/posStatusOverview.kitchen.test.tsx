import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { act, render } from '@testing-library/react-native';
import React from 'react';

import { PosStatusOverviewProvider } from '../contexts/PosStatusOverviewContext';
import { fetchPosStatusOverview } from '../services/api/posStatusOverviewService';

const authState = {
  user: {
    id: 'cashier1',
    role: 'Cashier',
    email: 'cashier1@dev.regkasse.at',
    permissions: ['kitchen.view', 'cart.view'],
    mustChangePasswordOnNextLogin: false,
  },
};

const routeState = { segments: ['(tabs)', 'kitchen-display'] as string[] };

jest.mock('../api/license', () => ({
  licenseApi: { getStatus: jest.fn() },
}));

jest.mock('../services/license/licenseStatusCache', () => ({
  getCachedLicenseStatus: () => null,
  invalidateLicenseStatusCache: jest.fn(),
  setCachedLicenseStatus: jest.fn(),
}));

jest.mock('expo-router', () => ({
  useSegments: () => routeState.segments,
}));

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({ isAuthenticated: true, user: authState.user }),
}));

jest.mock('../services/api/posStatusOverviewService', () => ({
  fetchPosStatusOverview: jest.fn(),
}));

const fetchOverview = fetchPosStatusOverview as unknown as jest.MockedFunction<
  typeof fetchPosStatusOverview
>;

describe('PosStatusOverviewProvider on the kitchen display', () => {
  beforeEach(() => {
    fetchOverview.mockReset();
    routeState.segments = ['(tabs)', 'kitchen-display'];
  });

  it('does not request /pos/status/overview for Cashier and does not log a 403', async () => {
    fetchOverview.mockRejectedValue({
      message: 'Request failed with status code 403',
      code: 'ERR_BAD_REQUEST',
      response: { status: 403 },
      config: { method: 'get', url: '/pos/status/overview' },
    });

    const errorLog = jest.spyOn(console, 'error').mockImplementation(() => undefined);

    await act(async () => {
      render(
        <PosStatusOverviewProvider>
          <></>
        </PosStatusOverviewProvider>
      );
      await Promise.resolve();
    });

    expect(fetchOverview).not.toHaveBeenCalled();
    const logged = errorLog.mock.calls.flat().map((part) => String(part)).join(' ');
    expect(logged).not.toMatch(/403|status\/overview/);
  });
});
