import { beforeEach, describe, expect, it, jest } from '@jest/globals';

const mockError = jest.fn();

jest.mock('../contexts/NotificationContext', () => ({
  getNotifyApi: () => ({
    error: mockError,
  }),
}));

jest.mock('../i18n', () => ({
  __esModule: true,
  default: {
    t: (key: string) => key,
  },
}));

import {
  clearRefreshFailure,
  notifySessionEnded,
  recordRefreshFailure,
  sessionEndedMessage,
} from '../services/auth/sessionEndedNotice';

describe('sessionEndedNotice', () => {
  beforeEach(() => {
    mockError.mockReset();
    clearRefreshFailure();
  });

  it('shows the expired-session toast when refresh fails', () => {
    notifySessionEnded();

    expect(sessionEndedMessage()).toBe('auth:errors.sessionExpired');
    expect(mockError).toHaveBeenCalledWith('auth:errors.sessionExpired');
  });

  it('shows the security toast when refresh reuse is detected', () => {
    recordRefreshFailure({
      response: { data: { code: 'refresh_token_reuse_detected' } },
    });

    notifySessionEnded();

    expect(sessionEndedMessage()).toBe('auth:errors.sessionEndedSecurity');
    expect(mockError).toHaveBeenCalledWith('auth:errors.sessionEndedSecurity');
  });
});
