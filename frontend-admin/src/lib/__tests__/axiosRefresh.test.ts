import axios from 'axios';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { authStorage } from '@/features/auth/services/authStorage';
import { clearRefreshFailure } from '@/features/auth/utils/sessionEndedNotice';
import { refreshAccessToken } from '@/lib/axios';
import { notifyError } from '@/lib/notificationService';

vi.mock('axios', async () => {
  const actual = await vi.importActual<typeof import('axios')>('axios');
  return {
    ...actual,
    default: {
      ...actual.default,
      post: vi.fn(),
      create: actual.default.create.bind(actual.default),
    },
  };
});

vi.mock('@/features/auth/services/authStorage', () => ({
  authStorage: {
    markSession: vi.fn(),
    setTokens: vi.fn(),
    removeToken: vi.fn(),
  },
}));

vi.mock('@/lib/notificationService', () => ({
  notifyError: vi.fn(),
}));

describe('refreshAccessToken', () => {
  beforeEach(() => {
    vi.mocked(axios.post).mockReset();
    vi.mocked(authStorage.markSession).mockReset();
    vi.mocked(authStorage.setTokens).mockReset();
    vi.mocked(authStorage.removeToken).mockReset();
    vi.mocked(notifyError).mockReset();
    clearRefreshFailure();
  });

  it('rotates the access token through POST /api/Auth/refresh', async () => {
    vi.mocked(axios.post).mockResolvedValue({
      status: 200,
      data: {
        token: 'next-access',
        refreshToken: 'next-refresh',
        expiresAt: '2026-12-23T18:00:00Z',
      },
    });

    const token = await refreshAccessToken();

    expect(axios.post).toHaveBeenCalledWith(
      expect.stringContaining('/api/Auth/refresh'),
      expect.objectContaining({ clientApp: 'admin' }),
      expect.objectContaining({ withCredentials: true })
    );
    expect(token).toBe('next-access');
    expect(authStorage.setTokens).toHaveBeenCalledWith({
      accessToken: 'next-access',
      refreshToken: 'next-refresh',
      expiresAt: '2026-12-23T18:00:00Z',
    });
  });

  it('clears the session when refresh fails', async () => {
    vi.mocked(axios.post).mockRejectedValue(new Error('refresh failed'));

    const token = await refreshAccessToken();

    expect(token).toBeNull();
    expect(authStorage.removeToken).toHaveBeenCalled();
    expect(notifyError).toHaveBeenCalledWith(
      'Ihre Sitzung ist abgelaufen. Bitte melden Sie sich erneut an.',
      expect.objectContaining({ key: 'session-ended' })
    );
  });

  it('shows the security message when refresh reuse is detected', async () => {
    vi.mocked(axios.post).mockRejectedValue({
      response: { status: 401, data: { code: 'refresh_token_reuse_detected' } },
    });

    const token = await refreshAccessToken();

    expect(token).toBeNull();
    expect(notifyError).toHaveBeenCalledWith(
      'Aus Sicherheitsgründen wurde Ihre Sitzung beendet. Bitte melden Sie sich erneut an.',
      expect.objectContaining({ key: 'session-ended' })
    );
  });
});
