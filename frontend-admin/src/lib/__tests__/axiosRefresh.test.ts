import axios from 'axios';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { authStorage } from '@/features/auth/services/authStorage';
import { refreshAccessToken } from '@/lib/axios';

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

describe('refreshAccessToken', () => {
  beforeEach(() => {
    vi.mocked(axios.post).mockReset();
    vi.mocked(authStorage.markSession).mockReset();
    vi.mocked(authStorage.setTokens).mockReset();
    vi.mocked(authStorage.removeToken).mockReset();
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
  });
});
