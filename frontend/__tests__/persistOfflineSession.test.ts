import { beforeEach, describe, expect, it, jest } from '@jest/globals';

const mockSaveSession = jest.fn(async (_session: unknown) => undefined);
const mockClearSession = jest.fn(async () => undefined);

jest.mock('../services/auth/offlineSessionManager', () => ({
  OfflineSessionManager: {
    getInstance: () => ({
      saveSession: mockSaveSession,
      clearSession: mockClearSession,
    }),
  },
}));

import {
  clearOfflineSession,
  persistOfflineSessionFromAuth,
} from '../services/auth/persistOfflineSession';

describe('persistOfflineSessionFromAuth', () => {
  beforeEach(() => {
    mockSaveSession.mockClear();
    mockClearSession.mockClear();
  });

  it('stores the POS JWT so reconnect auto-sync can run', async () => {
    await persistOfflineSessionFromAuth({
      token: 'jwt-token',
      refreshToken: 'refresh',
      user: {
        id: 'u1',
        email: 'cashier1@example.test',
        role: 'Cashier',
        tenantId: 'b0000001-0001-4001-8001-00000000000d',
        tenantSlug: 'dev',
      },
    });

    expect(mockSaveSession).toHaveBeenCalledWith({
      token: 'jwt-token',
      refreshToken: 'refresh',
      user: expect.objectContaining({ id: 'u1' }),
      tenantId: 'b0000001-0001-4001-8001-00000000000d',
      tenantSlug: 'dev',
    });
  });

  it('skips persistence when tenant identity is missing', async () => {
    await persistOfflineSessionFromAuth({
      token: 'jwt-token',
      user: { id: 'u1', email: 'cashier1@example.test', role: 'Cashier' },
    });

    expect(mockSaveSession).not.toHaveBeenCalled();
  });

  it('clears the offline session', async () => {
    await clearOfflineSession();
    expect(mockClearSession).toHaveBeenCalled();
  });
});
