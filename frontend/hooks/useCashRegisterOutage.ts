import { useCallback, useEffect, useState } from 'react';

import { apiClient } from '../services/api/config';

export interface CashRegisterOutageStatus {
  active: boolean;
  episodeId?: string | null;
  beginnUtc?: string | null;
  cashRegisterId?: string | null;
}

function readActive(body: unknown): boolean {
  if (!body || typeof body !== 'object') return false;
  const row = body as Record<string, unknown>;
  const data = row.data && typeof row.data === 'object' ? (row.data as Record<string, unknown>) : row;
  return data.active === true || data.Active === true;
}

/**
 * Read-only RKSV outage flag for the current register.
 * POS loads this on mount and again before each sale.
 */
export function useCashRegisterOutage(cashRegisterId: string | null | undefined) {
  const [active, setActive] = useState(false);

  const refresh = useCallback(async (): Promise<boolean> => {
    const id = cashRegisterId?.trim();
    if (!id) {
      setActive(false);
      return false;
    }

    try {
      const response = await apiClient.get<unknown>(
        `/pos/cash-register/${encodeURIComponent(id)}/outage-status`
      );
      const next = readActive(response);
      setActive(next);
      return next;
    } catch {
      return false;
    }
  }, [cashRegisterId]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  return { active, refresh };
}
