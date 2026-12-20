import React, {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { type AlertButton } from 'react-native';

import { ToastContainer, type ToastNotification as ToastItem } from '../components/ToastNotification';
import { showAlert, showConfirm } from '../utils/alert';

export const NOTIFY_TOAST_DURATION_MS = 3500;

export type NotifyToastType = ToastItem['type'];

export type NotifyApi = {
  toast: (type: NotifyToastType, message: string, duration?: number) => void;
  success: (message: string, duration?: number) => void;
  error: (message: string, duration?: number) => void;
  info: (message: string, duration?: number) => void;
  warning: (message: string, duration?: number) => void;
  confirm: (title: string, message: string | undefined, buttons: AlertButton[]) => void;
};

const NotificationContext = createContext<NotifyApi | null>(null);

let registeredNotify: NotifyApi | null = null;

/** Combine title + body without changing the German copy. */
export function notifyMessage(title: string, message?: string): string {
  const safeTitle = title.trim();
  const safeMessage = typeof message === 'string' ? message.trim() : '';
  if (safeTitle && safeMessage) {
    return `${safeTitle}: ${safeMessage}`;
  }
  return safeTitle || safeMessage;
}

/** Stable fallback so hook consumers can put `notify` in effect deps. */
const FALLBACK_NOTIFY: NotifyApi = {
  toast: (_type, message) => {
    showAlert(message);
  },
  success: (message) => {
    showAlert(message);
  },
  error: (message) => {
    showAlert(message);
  },
  info: (message) => {
    showAlert(message);
  },
  warning: (message) => {
    showAlert(message);
  },
  confirm: showConfirm,
};

function fallbackNotify(): NotifyApi {
  return FALLBACK_NOTIFY;
}

/** Runtime access for hooks and non-React services. Falls back to showAlert outside the provider. */
export function getNotifyApi(): NotifyApi {
  return registeredNotify ?? fallbackNotify();
}

export function NotificationProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const timers = useRef(new Map<string, ReturnType<typeof setTimeout>>());

  const removeToast = useCallback((id: string) => {
    const timer = timers.current.get(id);
    if (timer) {
      clearTimeout(timer);
      timers.current.delete(id);
    }
    setToasts((prev) => prev.filter((toast) => toast.id !== id));
  }, []);

  const toast = useCallback(
    (type: NotifyToastType, message: string, duration: number = NOTIFY_TOAST_DURATION_MS) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
      const next: ToastItem = { id, type, message, duration };
      setToasts((prev) => [...prev, next]);
      const timer = setTimeout(() => {
        removeToast(id);
      }, duration);
      timers.current.set(id, timer);
    },
    [removeToast]
  );

  const value = useMemo<NotifyApi>(
    () => ({
      toast,
      success: (message, duration) => toast('success', message, duration),
      error: (message, duration) => toast('error', message, duration),
      info: (message, duration) => toast('info', message, duration),
      warning: (message, duration) => toast('warning', message, duration),
      confirm: showConfirm,
    }),
    [toast]
  );

  useEffect(() => {
    registeredNotify = value;
    return () => {
      if (registeredNotify === value) {
        registeredNotify = null;
      }
    };
  }, [value]);

  useEffect(() => {
    const pending = timers.current;
    return () => {
      pending.forEach((timer) => {
        clearTimeout(timer);
      });
      pending.clear();
    };
  }, []);

  return (
    <NotificationContext.Provider value={value}>
      {children}
      <ToastContainer toasts={toasts} onRemove={removeToast} />
    </NotificationContext.Provider>
  );
}

export function useNotify(): NotifyApi {
  return useContext(NotificationContext) ?? fallbackNotify();
}
