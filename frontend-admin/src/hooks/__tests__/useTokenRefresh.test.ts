import { act, renderHook } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { authStorage } from '@/features/auth/services/authStorage';
import {
  TOKEN_REFRESH_BEFORE_EXPIRY_MS,
  computeTokenRefreshDelayMs,
  useTokenRefresh,
} from '@/hooks/useTokenRefresh';

const mockRefreshToken = vi.fn();

vi.mock('@/features/auth/hooks/useAuth', () => ({
  useAuth: () => ({
    refreshToken: mockRefreshToken,
    isAuthenticated: true,
  }),
}));

vi.mock('@/features/auth/services/authStorage', () => ({
  authStorage: {
    getAccessExpiresAtMs: vi.fn(),
  },
}));

function tokenWithExp(expUnixSeconds: number): string {
  const header = btoa(JSON.stringify({ alg: 'none', typ: 'JWT' }));
  const payload = btoa(JSON.stringify({ exp: expUnixSeconds }));
  return `${header}.${payload}.sig`;
}

describe('computeTokenRefreshDelayMs', () => {
  it('schedules refresh 5 minutes before access-token expiry (30 min default)', () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-07-20T12:00:00Z'));

    const now = Date.now();
    const exp = Math.floor(now / 1000) + 30 * 60;
    const delay = computeTokenRefreshDelayMs(tokenWithExp(exp), now);

    expect(TOKEN_REFRESH_BEFORE_EXPIRY_MS).toBe(5 * 60 * 1000);
    expect(TOKEN_REFRESH_BEFORE_EXPIRY_MS).toBeLessThan(30 * 60 * 1000);
    expect(delay).toBe(30 * 60 * 1000 - TOKEN_REFRESH_BEFORE_EXPIRY_MS);

    vi.useRealTimers();
  });

  it('returns 0 when already inside the refresh window', () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-07-20T12:00:00Z'));

    const now = Date.now();
    const exp = Math.floor(now / 1000) + 3 * 60;
    expect(computeTokenRefreshDelayMs(tokenWithExp(exp), now)).toBe(0);

    vi.useRealTimers();
  });

  it('returns null for missing or invalid tokens', () => {
    expect(computeTokenRefreshDelayMs(null)).toBeNull();
    expect(computeTokenRefreshDelayMs('not-a-jwt')).toBeNull();
  });
});

describe('useTokenRefresh', () => {
  beforeEach(() => {
    mockRefreshToken.mockReset();
    mockRefreshToken.mockImplementation(async () => {
      // Simulate rotated access token with a fresh 30 min lifetime.
      vi.mocked(authStorage.getAccessExpiresAtMs).mockReturnValue(
        Date.now() + 30 * 60 * 1000
      );
      return true;
    });
    vi.mocked(authStorage.getAccessExpiresAtMs).mockReset();
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-07-20T12:00:00Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('refreshes immediately when token is near expiry', async () => {
    const now = Date.now();
    vi.mocked(authStorage.getAccessExpiresAtMs).mockReturnValue(now + 2 * 60 * 1000);

    renderHook(() => useTokenRefresh(true));

    await act(async () => {
      await Promise.resolve();
    });

    expect(mockRefreshToken).toHaveBeenCalledTimes(1);
  });

  it('refreshes after the scheduled delay without user interaction', async () => {
    const now = Date.now();
    const expInMs = 10 * 60 * 1000;
    vi.mocked(authStorage.getAccessExpiresAtMs).mockReturnValue(now + expInMs);

    renderHook(() => useTokenRefresh(true));

    expect(mockRefreshToken).not.toHaveBeenCalled();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(expInMs - TOKEN_REFRESH_BEFORE_EXPIRY_MS - 1);
    });
    expect(mockRefreshToken).not.toHaveBeenCalled();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1);
    });
    expect(mockRefreshToken).toHaveBeenCalledTimes(1);
  });

  it('does not schedule when disabled', () => {
    const now = Date.now();
    vi.mocked(authStorage.getAccessExpiresAtMs).mockReturnValue(now + 2 * 60 * 1000);

    renderHook(() => useTokenRefresh(false));

    expect(mockRefreshToken).not.toHaveBeenCalled();
  });
});
