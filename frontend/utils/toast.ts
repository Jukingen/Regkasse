import { getNotifyApi, notifyMessage, type NotifyToastType } from '../contexts/NotificationContext';

type ApiMessageCarrier = {
  message?: unknown;
  data?: {
    message?: unknown;
  };
};

export function extractApiMessage(payload: unknown, fallback: string): string {
  const source = payload as ApiMessageCarrier | null | undefined;
  const nested = source?.data?.message;
  if (typeof nested === 'string' && nested.trim().length > 0) {
    return nested.trim();
  }
  const direct = source?.message;
  if (typeof direct === 'string' && direct.trim().length > 0) {
    return direct.trim();
  }
  return fallback;
}

function inferToastType(title: string): NotifyToastType {
  const normalized = title.trim().toLowerCase();
  if (
    normalized.includes('fehler') ||
    normalized.includes('error') ||
    normalized.includes('hata')
  ) {
    return 'error';
  }
  if (
    normalized.includes('erfolg') ||
    normalized.includes('success') ||
    normalized.includes('gespeichert')
  ) {
    return 'success';
  }
  if (normalized.includes('warn')) {
    return 'warning';
  }
  return 'info';
}

export function showToast(title: string, message: string, type?: NotifyToastType): void {
  const safeTitle = title.trim().length > 0 ? title : 'Hinweis';
  const safeMessage = message.trim().length > 0 ? message : 'Vorgang abgeschlossen.';
  getNotifyApi().toast(type ?? inferToastType(safeTitle), notifyMessage(safeTitle, safeMessage));
}
