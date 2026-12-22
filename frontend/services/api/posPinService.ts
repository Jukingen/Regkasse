import { apiClient } from './config';
import {
  setPosPinRequiredActions,
  setPosPinSession,
  type PosPinAction,
} from '../posPin/posPinSession';

export type PosPinConfig = {
  requiredActions: string[];
};

export type PosPinVerifyResult = {
  token: string;
  expiresAtUtc: string;
  expiresInSeconds: number;
};

export type PosPinAttemptStatus = {
  isLocked: boolean;
  remainingAttempts: number;
  lockoutRemainingSeconds: number;
  lockoutDurationSeconds: number;
};

export type PosPinVerifyFailure = {
  errorCode?: string;
  code?: string;
  remainingAttempts?: number;
  isLocked?: boolean;
  lockoutRemainingSeconds?: number;
};

export async function fetchPosPinConfig(): Promise<PosPinConfig> {
  const raw = await apiClient.get<PosPinConfig>('/pos/pin/config');
  const requiredActions = Array.isArray(raw?.requiredActions) ? raw.requiredActions : [];
  setPosPinRequiredActions(requiredActions);
  return { requiredActions };
}

export async function fetchPosPinStatus(): Promise<PosPinAttemptStatus> {
  const raw = await apiClient.get<PosPinAttemptStatus>('/pos/pin/status');
  return {
    isLocked: Boolean(raw?.isLocked),
    remainingAttempts: Number.isFinite(raw?.remainingAttempts) ? Number(raw.remainingAttempts) : 5,
    lockoutRemainingSeconds: Number.isFinite(raw?.lockoutRemainingSeconds)
      ? Math.max(0, Number(raw.lockoutRemainingSeconds))
      : 0,
    lockoutDurationSeconds: Number.isFinite(raw?.lockoutDurationSeconds)
      ? Number(raw.lockoutDurationSeconds)
      : 300,
  };
}

export async function verifyPosPin(pin: string, action?: PosPinAction): Promise<PosPinVerifyResult> {
  const raw = await apiClient.post<PosPinVerifyResult>('/pos/pin/verify', { pin, action });
  setPosPinSession(raw.token, raw.expiresAtUtc);
  return raw;
}
