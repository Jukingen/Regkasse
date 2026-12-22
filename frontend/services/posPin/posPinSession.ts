export const POS_PIN_OVERRIDE_HEADER = 'X-Pos-Pin-Override';

export type PosPinAction =
  | 'nullbeleg'
  | 'startbeleg'
  | 'tagesbeleg'
  | 'monatsbeleg'
  | 'jahresbeleg'
  | 'specialReceiptsView'
  | 'cashDrawerOpen'
  | 'cashDrawerClose'
  | 'storno'
  | 'refund'
  | 'discountAboveLimit';

type PinSession = {
  token: string;
  expiresAtMs: number;
};

let session: PinSession | null = null;
let requiredActions: readonly string[] = [];
const listeners = new Set<() => void>();

function emit(): void {
  for (const listener of listeners) listener();
}

export function subscribePosPinSession(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function setPosPinRequiredActions(actions: readonly string[]): void {
  requiredActions = actions;
  emit();
}

export function getPosPinRequiredActions(): readonly string[] {
  return requiredActions;
}

export function isPosPinActionRequired(action: PosPinAction): boolean {
  return requiredActions.includes(action);
}

export function setPosPinSession(token: string, expiresAtUtc: string | Date): void {
  const expiresAtMs =
    typeof expiresAtUtc === 'string' ? Date.parse(expiresAtUtc) : expiresAtUtc.getTime();
  session = { token, expiresAtMs };
  emit();
}

export function clearPosPinSession(): void {
  if (session == null) return;
  session = null;
  emit();
}

export function getPosPinOverrideToken(): string | null {
  if (!session) return null;
  if (Date.now() >= session.expiresAtMs) {
    session = null;
    emit();
    return null;
  }
  return session.token;
}

function isPosPinSessionLive(): boolean {
  return session != null && Date.now() < session.expiresAtMs;
}

export function getPosPinExpiresAtMs(): number | null {
  if (!isPosPinSessionLive() || !session) return null;
  return session.expiresAtMs;
}

export function isPosPinOverrideActive(): boolean {
  return isPosPinSessionLive();
}

type PromptFn = (action: PosPinAction, description: string) => Promise<boolean>;

let promptFn: PromptFn | null = null;

export function registerPosPinPrompt(fn: PromptFn | null): void {
  promptFn = fn;
}

export async function ensurePosPinOverride(
  action: PosPinAction,
  description: string
): Promise<boolean> {
  if (!isPosPinActionRequired(action)) return true;
  if (isPosPinOverrideActive()) return true;
  if (!promptFn) return false;
  return await promptFn(action, description);
}
