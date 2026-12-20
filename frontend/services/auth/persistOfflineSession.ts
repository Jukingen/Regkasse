import { OfflineSessionManager } from './offlineSessionManager';

import type { StoredSessionUser } from '@/services/session/sessionManager';

/** Keep OfflineSessionManager in sync with the POS JWT so reconnect auto-sync can run. */
export async function persistOfflineSessionFromAuth(input: {
  token: string;
  refreshToken?: string | null;
  user: StoredSessionUser;
  tenantId?: string | null;
  tenantSlug?: string | null;
}): Promise<void> {
  const tenantId = input.tenantId?.trim() ?? input.user.tenantId?.trim() ?? '';
  const tenantSlug = input.tenantSlug?.trim() ?? input.user.tenantSlug?.trim() ?? '';
  if (!input.token.trim() || !tenantId || !tenantSlug) {
    return;
  }

  await OfflineSessionManager.getInstance().saveSession({
    token: input.token,
    refreshToken: input.refreshToken ?? undefined,
    user: input.user,
    tenantId,
    tenantSlug,
  });
}

export async function clearOfflineSession(): Promise<void> {
  await OfflineSessionManager.getInstance().clearSession();
}
