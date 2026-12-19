import React, {
  createContext,
  useCallback,
  useContext,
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
  success: (message: string) => void;
  error: (message: string) => void;
  info: (message: string) => void;
  warning: (message: string) => void;
  confirm: (title: string, message: string | undefined, buttons: AlertButton[]) => void;
};

const NotificationContext = createContext<NotifyApi | null>(null);

function fallbackNotify(): NotifyApi {
  return {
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
      success: (message) => toast('success', message),
      error: (message) => toast('error', message),
      info: (message) => toast('info', message),
      warning: (message) => toast('warning', message),
      confirm: showConfirm,
    }),
    [toast]
  );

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
