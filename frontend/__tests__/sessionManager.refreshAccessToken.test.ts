import { beforeEach, describe, expect, it } from '@jest/globals';

const mockValues = new Map<string, string>();

jest.mock('../services/secureStorage', () => ({
  secureStorage: {
    getItem: (key: string) => Promise.resolve(mockValues.get(key) ?? null),
    setItem: (key: string, value: string) => {
      mockValues.set(key, value);
      return Promise.resolve();
    },
    removeItem: (key: string) => {
      mockValues.delete(key);
      return Promise.resolve();
    },
    multiRemove: (keys: string[]) => {
      keys.forEach((key) => mockValues.delete(key));
      return Promise.resolve();
    },
  },
}));

import { sessionManager, SESSION_KEYS } from '../services/session/sessionManager';
import { secureStorage } from '../services/secureStorage';

describe('sessionManager.refreshAccessToken', () => {
  beforeEach(() => {
    mockValues.clear();
  });

  it('stores the rotated access token when refresh succeeds', async () => {
    await secureStorage.setItem(SESSION_KEYS.refreshToken, 'refresh-1');
    expect(await sessionManager.getRefreshToken()).toBe('refresh-1');

    const next = await sessionManager.refreshAccessToken(async () => ({ token: 'access-2' }));

    expect(next).toBe('access-2');
    expect(await sessionManager.getAccessToken()).toBe('access-2');
  });

  it('clears the session when refresh returns no token', async () => {
    await secureStorage.setItem(SESSION_KEYS.token, 'access-1');
    await secureStorage.setItem(SESSION_KEYS.refreshToken, 'refresh-1');

    const next = await sessionManager.refreshAccessToken(async () => ({ token: '' }));

    expect(next).toBeNull();
    expect(await sessionManager.getAccessToken()).toBeNull();
  });
});
