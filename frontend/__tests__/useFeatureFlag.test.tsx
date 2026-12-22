jest.unmock('../contexts/FeatureFlagContext');
jest.unmock('../hooks/useFeatureFlag');

import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';
import { Text } from 'react-native';

import { FeatureFlagProvider } from '../contexts/FeatureFlagContext';
import { useFeatureFlag } from '../hooks/useFeatureFlag';

const mockGet = jest.fn<(...args: unknown[]) => Promise<unknown>>();

jest.mock('../contexts/AuthContext', () => ({
  useAuth: () => ({
    isAuthenticated: true,
    isAuthReady: true,
    user: {
      id: 'user-1',
      tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      tenantSlug: 'tenant-a',
    },
  }),
}));

jest.mock('../services/api/config', () => ({
  apiClient: {
    get: (...args: unknown[]) => mockGet(...args),
  },
}));

function FlagProbe() {
  const enabled = useFeatureFlag('EnableGastroExtraButtons');
  return <Text testID="gastro-flag">{enabled ? 'on' : 'off'}</Text>;
}

describe('useFeatureFlag', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('returns false when flags are not loaded', async () => {
    let resolveGet: ((value: unknown) => void) | undefined;
    mockGet.mockImplementation(
      () =>
        new Promise((resolve) => {
          resolveGet = resolve;
        })
    );

    await render(
      <FeatureFlagProvider>
        <FlagProbe />
      </FeatureFlagProvider>
    );

    expect(screen.getByTestId('gastro-flag').props.children).toBe('off');

    resolveGet?.({ EnableGastroExtraButtons: true });
    await waitFor(() => {
      expect(screen.getByTestId('gastro-flag').props.children).toBe('on');
    });
  });

  it('returns true when EnableGastroExtraButtons is enabled', async () => {
    mockGet.mockResolvedValue({ EnableGastroExtraButtons: true });

    await render(
      <FeatureFlagProvider>
        <FlagProbe />
      </FeatureFlagProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('gastro-flag').props.children).toBe('on');
    });
    expect(mockGet).toHaveBeenCalledWith('/pos/feature-flags');
  });

  it('returns false when the flag is missing from the payload', async () => {
    mockGet.mockResolvedValue({});

    await render(
      <FeatureFlagProvider>
        <FlagProbe />
      </FeatureFlagProvider>
    );

    await waitFor(() => {
      expect(mockGet).toHaveBeenCalled();
    });
    expect(screen.getByTestId('gastro-flag').props.children).toBe('off');
  });
});
