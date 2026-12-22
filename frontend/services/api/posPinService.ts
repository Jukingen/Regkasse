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

export async function fetchPosPinConfig(): Promise<PosPinConfig> {
  const raw = await apiClient.get<PosPinConfig>('/pos/pin/config');
  const requiredActions = Array.isArray(raw?.requiredActions) ? raw.requiredActions : [];
  setPosPinRequiredActions(requiredActions);
  return { requiredActions };
}

export async function verifyPosPin(pin: string, action?: PosPinAction): Promise<PosPinVerifyResult> {
  const raw = await apiClient.post<PosPinVerifyResult>('/pos/pin/verify', { pin, action });
  setPosPinSession(raw.token, raw.expiresAtUtc);
  return raw;
}
