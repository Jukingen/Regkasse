import React, {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';

import { useAuth } from './AuthContext';
import { apiClient } from '../services/api/config';

export const POS_FEATURE_FLAG_ENABLE_GASTRO_EXTRA_BUTTONS = 'EnableGastroExtraButtons';
export const POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY = 'EnableQuickQuantity';
export const POS_FEATURE_FLAG_ENABLE_SPLIT_PAYMENT = 'EnableSplitPayment';
export const POS_FEATURE_FLAG_ENABLE_BARCODE_SCAN = 'EnableBarcodeScan';
export const POS_FEATURE_FLAG_ENABLE_TABLE_OPS = 'EnableTableOps';
export const POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE = 'EnablePinOverride';

export type PosFeatureFlagMap = Record<string, boolean>;

interface FeatureFlagContextValue {
  flags: PosFeatureFlagMap;
  isLoading: boolean;
  isLoaded: boolean;
  refresh: () => Promise<void>;
}

const FeatureFlagContext = createContext<FeatureFlagContextValue | undefined>(undefined);

function normalizeFlags(value: unknown): PosFeatureFlagMap {
  if (value === null || typeof value !== 'object' || Array.isArray(value)) {
    return {};
  }

  return Object.fromEntries(
    Object.entries(value as Record<string, unknown>).filter(
      (entry): entry is [string, boolean] => typeof entry[1] === 'boolean'
    )
  );
}

export function FeatureFlagProvider({ children }: { children: React.ReactNode }) {
  const { isAuthenticated, isAuthReady, user } = useAuth();
  const userId = user?.id;
  const userTenantId = user?.tenantId;
  const [flags, setFlags] = useState<PosFeatureFlagMap>({});
  const [isLoading, setIsLoading] = useState(false);
  const [isLoaded, setIsLoaded] = useState(false);
  const loadGenerationRef = useRef(0);

  const load = useCallback(async () => {
    const generation = ++loadGenerationRef.current;
    if (!isAuthReady || !isAuthenticated || !userId) {
      setFlags({});
      setIsLoaded(false);
      setIsLoading(false);
      return;
    }

    // Fail closed between tenant/session changes so one tenant's flags are never
    // rendered while the next tenant scope is being resolved.
    setFlags({});
    setIsLoaded(false);
    setIsLoading(true);

    try {
      const fresh = normalizeFlags(await apiClient.get<unknown>('/pos/feature-flags'));
      if (generation !== loadGenerationRef.current) return;
      setFlags(fresh);
      setIsLoaded(true);
    } catch {
      if (generation === loadGenerationRef.current) {
        setFlags({});
        setIsLoaded(false);
      }
    } finally {
      if (generation === loadGenerationRef.current) {
        setIsLoading(false);
      }
    }
  }, [isAuthReady, isAuthenticated, userId, userTenantId]);

  useEffect(() => {
    load().catch(() => undefined);
  }, [load]);

  const value = useMemo<FeatureFlagContextValue>(
    () => ({
      flags,
      isLoading,
      isLoaded,
      refresh: load,
    }),
    [flags, isLoading, isLoaded, load]
  );

  return <FeatureFlagContext.Provider value={value}>{children}</FeatureFlagContext.Provider>;
}

export function useFeatureFlagContext(): FeatureFlagContextValue {
  const context = useContext(FeatureFlagContext);
  if (!context) {
    throw new Error('useFeatureFlagContext must be used within FeatureFlagProvider');
  }
  return context;
}

/** Fail-closed flag read. Missing provider, unloaded state, or unknown name → false. */
export function useFeatureFlag(name: string): boolean {
  const context = useContext(FeatureFlagContext);
  if (!context || !context.isLoaded) return false;
  return context.flags[name] === true;
}
