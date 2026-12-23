import { beforeEach, describe, expect, it, vi } from 'vitest';

import { notifyError } from '@/lib/notificationService';

import {
  clearRefreshFailure,
  notifySessionEnded,
  recordRefreshFailure,
  sessionEndedMessage,
} from '../sessionEndedNotice';

vi.mock('@/lib/notificationService', () => ({
  notifyError: vi.fn(),
}));

vi.mock('@/i18n/languageStorage', () => ({
  getStoredLanguage: () => 'de',
}));

describe('sessionEndedNotice', () => {
  beforeEach(() => {
    vi.mocked(notifyError).mockReset();
    clearRefreshFailure();
  });

  it('shows the expired-session message when refresh fails', () => {
    notifySessionEnded();

    expect(sessionEndedMessage()).toBe(
      'Ihre Sitzung ist abgelaufen. Bitte melden Sie sich erneut an.'
    );
    expect(notifyError).toHaveBeenCalledWith(
      'Ihre Sitzung ist abgelaufen. Bitte melden Sie sich erneut an.',
      expect.objectContaining({ key: 'session-ended' })
    );
  });

  it('shows the security message when refresh reuse is detected', () => {
    recordRefreshFailure({
      response: { data: { code: 'refresh_token_reuse_detected' } },
    });

    notifySessionEnded();

    expect(sessionEndedMessage()).toBe(
      'Aus Sicherheitsgründen wurde Ihre Sitzung beendet. Bitte melden Sie sich erneut an.'
    );
    expect(notifyError).toHaveBeenCalledWith(
      'Aus Sicherheitsgründen wurde Ihre Sitzung beendet. Bitte melden Sie sich erneut an.',
      expect.objectContaining({ key: 'session-ended' })
    );
  });
});
