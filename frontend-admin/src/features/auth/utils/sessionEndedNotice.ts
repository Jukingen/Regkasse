import { DEFAULT_TEXT_LOCALE, getCatalog, normalizeTextLocale } from '@/i18n/config';
import { getStoredLanguage } from '@/i18n/languageStorage';
import { notifyError } from '@/lib/notificationService';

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

function catalogTranslate(key: string): string {
  const locale = normalizeTextLocale(getStoredLanguage() ?? DEFAULT_TEXT_LOCALE);
  const catalog = getCatalog(locale) as Record<string, unknown>;
  const [namespace, ...path] = key.split('.');
  let current: unknown = catalog[namespace];
  for (const segment of path) {
    if (!current || typeof current !== 'object') {
      return key;
    }
    current = (current as Record<string, unknown>)[segment];
  }
  return typeof current === 'string' && current.trim() ? current : key;
}

/** Resolves auth copy from the stored FA language catalog. */
function t(key: string): string {
  return catalogTranslate(key);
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
    ? t('common.auth.sessionEndedSecurity')
    : t('common.auth.sessionExpired');
}

/** Shows the session-ended toast once per failed refresh episode. */
export function notifySessionEnded(): void {
  if (noticeShown) {
    return;
  }
  noticeShown = true;
  notifyError(sessionEndedMessage(), { duration: 8, key: 'session-ended' });
}
