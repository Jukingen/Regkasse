import { getNotifyApi } from '../../contexts/NotificationContext';
import i18n from '../../i18n';

export const REFRESH_TOKEN_REUSE_DETECTED = 'refresh_token_reuse_detected';

export type SessionEndReason = 'expired' | 'reuse';

let lastRefreshFailureCode: string | null = null;
let noticeShown = false;

function readErrorCode(error: unknown): string | null {
  if (!error || typeof error !== 'object') {
    return null;
  }
  const response = (error as { response?: { data?: { code?: unknown } } }).response;
  const code = response?.data?.code;
  return typeof code === 'string' && code.trim() ? code.trim() : null;
}

/** Records the refresh HTTP error code without changing rotation or logout. */
export function recordRefreshFailure(error: unknown): void {
  lastRefreshFailureCode = readErrorCode(error);
}

export function clearRefreshFailure(): void {
  lastRefreshFailureCode = null;
  noticeShown = false;
}

export function resolveSessionEndReason(): SessionEndReason {
  return lastRefreshFailureCode === REFRESH_TOKEN_REUSE_DETECTED ? 'reuse' : 'expired';
}

export function sessionEndedMessage(reason: SessionEndReason = resolveSessionEndReason()): string {
  return reason === 'reuse'
    ? i18n.t('auth:errors.sessionEndedSecurity')
    : i18n.t('auth:errors.sessionExpired');
}

/** Shows the German session-ended toast once per failed refresh episode. */
export function notifySessionEnded(): void {
  if (noticeShown) {
    return;
  }
  noticeShown = true;
  getNotifyApi().error(sessionEndedMessage());
}
