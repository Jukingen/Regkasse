import { useSegments } from 'expo-router';
import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';

import { useAuth } from './AuthContext';
import { licenseApi, type LicenseActivationResultDto } from '../api/license';
import { fetchPosStatusOverview } from '../services/api/posStatusOverviewService';
import type { PosStatusOverviewDto } from '../services/api/posStatusOverviewTypes';
import {
  getCachedLicenseStatus,
  invalidateLicenseStatusCache,
  setCachedLicenseStatus,
  type LicenseStatus,
} from '../services/license/licenseStatusCache';
import { registerPosStatusOverviewRefresh } from '../services/pos/posStatusOverviewRefreshBridge';
import { subscribePosStatusReconnectRefresh } from '../services/pos/posStatusOverviewSyncNotifier';
import type { MandantLicenseWarningState } from '../types/mandantLicenseWarning';
import { licenseStatusFromActivationResult } from '../utils/licenseActivationSnapshot';
import {
  deriveMandantWarningFlags,
  mapOverviewLicenseToStatus,
  mapOverviewToMandantWarning,
} from '../utils/mapPosStatusOverview';
import type { PosCashRegisterContextDto } from '../utils/posCashRegisterReadinessParse';
import {
  applyPersistedLicenseOverride,
  persistPosLicenseLocalOverride,
} from '../utils/posLicenseLocalOverride';
import { shouldLoadPosStatusOverview } from '../utils/posStatusOverviewAccess';

type PosStatusOverviewContextValue = {
  overview: PosStatusOverviewDto | null;
  licenseStatus: LicenseStatus | null;
  mandantWarning: MandantLicenseWarningState | null;
  shouldShowGrace: boolean;
  shouldShowPreExpiry: boolean;
  cashRegister: PosCashRegisterContextDto | null;
  settingsCashRegisterId: string | null;
  settingsVersion: number;
  loading: boolean;
  /** True while POST /license/activate is in flight (header hides stale badge). */
  isActivating: boolean;
  setIsActivating: (value: boolean) => void;
  /**
   * Apply activation response immediately, persist local override, invalidate caches,
   * then force overview refetch in the background.
   */
  applyLicenseActivation: (
    result: LicenseActivationResultDto,
    activatedKey?: string
  ) => Promise<void>;
  refreshOverview: (force?: boolean) => Promise<void>;
};

const PosStatusOverviewContext = createContext<PosStatusOverviewContextValue | null>(null);

let cachedOverview: PosStatusOverviewDto | null = null;

/** Clears module overview cache (login, tenant switch, license QA update). */
export function clearCachedPosStatusOverview(): void {
  cachedOverview = null;
}

export function getCachedPosSettingsSnapshot(): {
  cashRegisterId: string | null;
  settingsVersion: number;
} | null {
  if (!cachedOverview) return null;
  return {
    cashRegisterId: cachedOverview.settings.cashRegisterId,
    settingsVersion: cachedOverview.settings.settingsVersion,
  };
}

async function licenseFromAnonymousStatus(): Promise<LicenseStatus | null> {
  try {
    const pub = await licenseApi.getStatus();
    const merged = mapOverviewLicenseToStatus(pub, {
      isValid: pub.isValid === true,
      isTrial: (pub.mode ?? '').toLowerCase() === 'trial',
      isExpired: pub.isExpired === true,
      daysRemaining: pub.daysRemaining,
      expiryDate: pub.validUntil,
      machineHash: '',
    });
      return await applyPersistedLicenseOverride(merged);
  } catch {
    return getCachedLicenseStatus();
  }
}

/**
 * Single GET /api/pos/status/overview for authenticated POS sessions.
 * License refresh: app start (once), network reconnect, and explicit payment gate only.
 */
export function PosStatusOverviewProvider({ children }: { children: React.ReactNode }) {
  const { isAuthenticated, user } = useAuth();
  const segments = useSegments();
  const segmentKey = segments.join('/');
  const permissionKey = (user?.permissions ?? []).join('|');
  const roleKey = `${user?.role ?? ''}|${(user?.roles ?? []).join('|')}`;
  const [overview, setOverview] = useState<PosStatusOverviewDto | null>(cachedOverview);
  const [licenseStatus, setLicenseStatus] = useState<LicenseStatus | null>(() =>
    getCachedLicenseStatus()
  );
  const [mandantWarning, setMandantWarning] = useState<MandantLicenseWarningState | null>(null);
  const [loading, setLoading] = useState(false);
  const [isActivating, setIsActivating] = useState(false);

  const applyOverview = useCallback(async (next: PosStatusOverviewDto) => {
    cachedOverview = next;
    const license = await applyPersistedLicenseOverride(
      mapOverviewLicenseToStatus(next.license, next.healthLicense)
    );
    setCachedLicenseStatus(license);
    setOverview(next);
    setLicenseStatus(license);
    setMandantWarning(mapOverviewToMandantWarning(next.license));
  }, []);

  const refreshOverview = useCallback(
    async (force = false) => {
      if (!isAuthenticated || !user?.id || user.mustChangePasswordOnNextLogin) {
        if (!force) return;
        const anon = await licenseFromAnonymousStatus();
        if (anon) {
          setCachedLicenseStatus(anon);
          setLicenseStatus(anon);
        }
        return;
      }

      if (!shouldLoadPosStatusOverview(user, segments)) {
        return;
      }

      setLoading(true);
      try {
        const next = await fetchPosStatusOverview();
        await applyOverview(next);
      } catch {
        if (getCachedLicenseStatus()) {
          setLicenseStatus(getCachedLicenseStatus());
        }
      } finally {
        setLoading(false);
      }
    },
    [
      applyOverview,
      isAuthenticated,
      permissionKey,
      roleKey,
      segmentKey,
      user?.id,
      user?.mustChangePasswordOnNextLogin,
    ]
  );

  const applyLicenseActivation = useCallback(
    async (result: LicenseActivationResultDto, activatedKey?: string) => {
      const snapshot = licenseStatusFromActivationResult(result, licenseStatus);

      const expiry = snapshot.expiryDate;
      const key = activatedKey?.trim();
      if (key && expiry) {
        try {
          await persistPosLicenseLocalOverride(key, expiry);
        } catch {
          // Non-fatal: UI already has the activation snapshot.
        }
      }

      invalidateLicenseStatusCache();
      clearCachedPosStatusOverview();
      setCachedLicenseStatus(snapshot);
      setLicenseStatus(snapshot);

      void refreshOverview(true);
    },
    [licenseStatus, refreshOverview]
  );

  useEffect(() => {
    if (!isAuthenticated) return;
    invalidateLicenseStatusCache();
    clearCachedPosStatusOverview();
    void refreshOverview(true);
  }, [
    isAuthenticated,
    user?.id,
    user?.tenantId,
    user?.mustChangePasswordOnNextLogin,
    refreshOverview,
  ]);

  useEffect(() => registerPosStatusOverviewRefresh(refreshOverview), [refreshOverview]);

  useEffect(() => {
    if (!isAuthenticated || user?.mustChangePasswordOnNextLogin) return;
    return subscribePosStatusReconnectRefresh(() => {
      void refreshOverview(true);
    });
  }, [isAuthenticated, user?.mustChangePasswordOnNextLogin, refreshOverview]);

  const { shouldShowGrace, shouldShowPreExpiry } = useMemo(
    () => deriveMandantWarningFlags(mandantWarning),
    [mandantWarning]
  );

  const value = useMemo<PosStatusOverviewContextValue>(
    () => ({
      overview,
      licenseStatus,
      mandantWarning,
      shouldShowGrace,
      shouldShowPreExpiry,
      cashRegister: overview?.cashRegister ?? null,
      settingsCashRegisterId: overview?.settings.cashRegisterId ?? null,
      settingsVersion: overview?.settings.settingsVersion ?? 0,
      loading,
      isActivating,
      setIsActivating,
      applyLicenseActivation,
      refreshOverview,
    }),
    [
      overview,
      licenseStatus,
      mandantWarning,
      shouldShowGrace,
      shouldShowPreExpiry,
      loading,
      isActivating,
      applyLicenseActivation,
      refreshOverview,
    ]
  );

  return (
    <PosStatusOverviewContext.Provider value={value}>{children}</PosStatusOverviewContext.Provider>
  );
}

export function usePosStatusOverview(): PosStatusOverviewContextValue {
  const ctx = useContext(PosStatusOverviewContext);
  if (!ctx) {
    throw new Error('usePosStatusOverview must be used within PosStatusOverviewProvider');
  }
  return ctx;
}
