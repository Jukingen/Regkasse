import NetInfo from '@react-native-community/netinfo';
import { useEffect, useRef, useState } from 'react';
import { Platform } from 'react-native';
import { getNotifyApi, notifyMessage } from '../contexts/NotificationContext';
import { isDevSimulatePosNetworkOffline } from '../constants/devSimulatePosOffline';
import { fetchIsNetworkOnline, isNetworkOnline } from '../utils/isNetworkOnline';

export type UseConnectivityOptions = {
  /** When true, treat device as online for POS offline UX (development-mode server flag). */
  forceOnline?: boolean;
};

/**
 * Subscribes to connectivity changes and surfaces German operator alerts for offline/online transitions.
 */
export const useConnectivity = (options?: UseConnectivityOptions) => {
  const forceOnline = options?.forceOnline === true;
  const [isConnected, setIsConnected] = useState(true);
  const [wasOffline, setWasOffline] = useState(false);
  const wasOfflineRef = useRef(false);
  const forceOnlineRef = useRef(forceOnline);
  forceOnlineRef.current = forceOnline;

  useEffect(() => {
    const applyConnected = (connectedRaw: boolean) => {
      const connected =
        forceOnlineRef.current || (connectedRaw && !isDevSimulatePosNetworkOffline());

      if (!connected && !wasOfflineRef.current) {
        getNotifyApi().warning(
          notifyMessage(
            'Offline-Modus',
            'Keine Verbindung zum Server. Gutscheine können nicht eingelöst werden. Zahlungen werden in Warteschlange gestellt.'
          )
        );
        wasOfflineRef.current = true;
        setWasOffline(true);
      } else if (connected && wasOfflineRef.current) {
        getNotifyApi().success(
          notifyMessage(
            'Online-Modus wiederhergestellt',
            'Ausstehende Zahlungen werden jetzt verarbeitet.'
          )
        );
        wasOfflineRef.current = false;
        setWasOffline(false);
      }

      setIsConnected(connected);
    };

    void fetchIsNetworkOnline().then(applyConnected);

    const unsubscribe = NetInfo.addEventListener((state) => {
      applyConnected(isNetworkOnline(state));
    });

    const handleBrowserOnline = () => {
      void fetchIsNetworkOnline().then(applyConnected);
    };
    const handleBrowserOffline = () => {
      applyConnected(false);
    };

    if (Platform.OS === 'web' && typeof window !== 'undefined') {
      window.addEventListener('online', handleBrowserOnline);
      window.addEventListener('offline', handleBrowserOffline);
    }

    return () => {
      unsubscribe();
      if (Platform.OS === 'web' && typeof window !== 'undefined') {
        window.removeEventListener('online', handleBrowserOnline);
        window.removeEventListener('offline', handleBrowserOffline);
      }
    };
  }, []);

  useEffect(() => {
    if (forceOnline) {
      wasOfflineRef.current = false;
      setWasOffline(false);
      setIsConnected(true);
    }
  }, [forceOnline]);

  return { isConnected, wasOffline };
};
