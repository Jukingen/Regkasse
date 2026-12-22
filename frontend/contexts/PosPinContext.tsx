import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';

import { useAuth } from './AuthContext';
import { PosPinModal } from '../components/PosPinModal';
import { fetchPosPinConfig, verifyPosPin } from '../services/api/posPinService';
import {
  clearPosPinSession,
  registerPosPinPrompt,
  type PosPinAction,
} from '../services/posPin/posPinSession';

type PendingPrompt = {
  action: PosPinAction;
  description: string;
  resolve: (ok: boolean) => void;
};

type PosPinContextValue = {
  ensureOverride: (action: PosPinAction, description: string) => Promise<boolean>;
};

const PosPinContext = createContext<PosPinContextValue | null>(null);

export function PosPinProvider({ children }: { children: React.ReactNode }) {
  const { t } = useTranslation(['common']);
  const { isAuthenticated } = useAuth();
  const [pending, setPending] = useState<PendingPrompt | null>(null);

  const ensureOverride = useCallback((action: PosPinAction, description: string) => {
    return new Promise<boolean>((resolve) => {
      setPending({ action, description, resolve });
    });
  }, []);

  useEffect(() => {
    registerPosPinPrompt(ensureOverride);
    return () => {
      registerPosPinPrompt(null);
    };
  }, [ensureOverride]);

  useEffect(() => {
    if (!isAuthenticated) {
      clearPosPinSession();
      return;
    }
    fetchPosPinConfig().catch(() => {
      // Config fetch failure leaves required actions empty until the next login.
    });
  }, [isAuthenticated]);

  const value = useMemo(() => ({ ensureOverride }), [ensureOverride]);

  return (
    <PosPinContext.Provider value={value}>
      {children}
      <PosPinModal
        visible={pending != null}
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
  if (!ctx) {
    return {
      ensureOverride: async () => false,
    };
  }
  return ctx;
}
