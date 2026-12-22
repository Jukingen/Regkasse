import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';

import { useAuth } from './AuthContext';
import { PosPinModal } from '../components/PosPinModal';
import { fetchPosPinConfig, verifyPosPin } from '../services/api/posPinService';
import {
  POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';
import {
  clearPosPinSession,
  getPosPinExpiresAtMs,
  getPosPinOverrideToken,
  isPosPinOverrideActive,
  registerPosPinPrompt,
  setPosPinRequiredActions,
  subscribePosPinSession,
  type PosPinAction,
} from '../services/posPin/posPinSession';

type PendingPrompt = {
  action: PosPinAction;
  description: string;
  resolve: (ok: boolean) => void;
};

type PosPinOverrideStatus = {
  isOverrideActive: boolean;
  expiresAtMs: number | null;
  remainingMs: number;
};

type PosPinContextValue = PosPinOverrideStatus & {
  ensureOverride: (action: PosPinAction, description: string) => Promise<boolean>;
};

const PosPinContext = createContext<PosPinContextValue | null>(null);

function usePosPinOverrideStatus(): PosPinOverrideStatus {
  const [nowMs, setNowMs] = useState(() => Date.now());

  useEffect(
    () =>
      subscribePosPinSession(() => {
        setNowMs(Date.now());
      }),
    []
  );

  const expiresAtMs = getPosPinExpiresAtMs();
  const sessionActive = isPosPinOverrideActive();

  useEffect(() => {
    if (!sessionActive) return undefined;
    const id = setInterval(() => {
      getPosPinOverrideToken();
      setNowMs(Date.now());
    }, 1000);
    return () => {
      clearInterval(id);
    };
  }, [sessionActive, expiresAtMs]);

  const remainingMs = expiresAtMs != null ? Math.max(0, expiresAtMs - nowMs) : 0;
  return {
    isOverrideActive: sessionActive && remainingMs > 0,
    expiresAtMs,
    remainingMs,
  };
}

export function PosPinProvider({ children }: { children: React.ReactNode }) {
  const { t } = useTranslation(['common']);
  const { isAuthenticated } = useAuth();
  const pinOverrideEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE);
  const [pending, setPending] = useState<PendingPrompt | null>(null);
  const overrideStatus = usePosPinOverrideStatus();

  const ensureOverride = useCallback(
    (action: PosPinAction, description: string) => {
      if (!pinOverrideEnabled) return Promise.resolve(true);
      return new Promise<boolean>((resolve) => {
        setPending({ action, description, resolve });
      });
    },
    [pinOverrideEnabled]
  );

  useEffect(() => {
    registerPosPinPrompt(ensureOverride);
    return () => {
      registerPosPinPrompt(null);
    };
  }, [ensureOverride]);

  useEffect(() => {
    if (!isAuthenticated || !pinOverrideEnabled) {
      clearPosPinSession();
      setPosPinRequiredActions([]);
      setPending(null);
      return;
    }
    fetchPosPinConfig().catch(() => {
      // Config fetch failure leaves required actions empty until the next login.
    });
  }, [isAuthenticated, pinOverrideEnabled]);

  const value = useMemo(
    () => ({ ensureOverride, ...overrideStatus }),
    [
      ensureOverride,
      overrideStatus.expiresAtMs,
      overrideStatus.isOverrideActive,
      overrideStatus.remainingMs,
    ]
  );

  return (
    <PosPinContext.Provider value={value}>
      {children}
      <PosPinModal
        visible={pinOverrideEnabled && pending != null}
        description={pending?.description ?? t('common:pinEnter')}
        onCancel={() => {
          pending?.resolve(false);
          setPending(null);
        }}
        onSubmit={async (pin) => {
          if (!pending) return;
          await verifyPosPin(pin, pending.action);
          pending.resolve(true);
          setPending(null);
        }}
      />
    </PosPinContext.Provider>
  );
}

export function usePosPin(): PosPinContextValue {
  const ctx = useContext(PosPinContext);
  const fallbackStatus = usePosPinOverrideStatus();
  if (!ctx) {
    return {
      ensureOverride: async () => false,
      ...fallbackStatus,
    };
  }
  return ctx;
}
