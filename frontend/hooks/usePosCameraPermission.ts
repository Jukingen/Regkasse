import { useCallback, useEffect, useState } from 'react';
import { Linking, Platform } from 'react-native';

import { useNativeCameraPermissions } from './camera/useNativeCameraPermissions';

export type PosCameraPermissionUi = 'loading' | 'granted' | 'prompt' | 'blocked';

/**
 * Shared camera permission flow for POS scanners (voucher / customer QR / barcode modal).
 * - Requests once when `enabled` becomes true on native.
 * - Exposes `blocked` when the OS will not show the system prompt again (`canAskAgain === false`).
 */
export function usePosCameraPermission(enabled: boolean) {
  const [permission, requestPermission] = useNativeCameraPermissions();
  const [requested, setRequested] = useState(false);

  useEffect(() => {
    if (!enabled) return;
    if (!permission) return;
    if (permission.granted || requested) return;
    if (permission.canAskAgain === false) return;
    setRequested(true);
    void requestPermission();
  }, [enabled, permission, requested, requestPermission]);

  useEffect(() => {
    if (!enabled) setRequested(false);
  }, [enabled]);

  const ui: PosCameraPermissionUi = (() => {
    if (!permission) return 'loading';
    if (permission.granted) return 'granted';
    if (permission.canAskAgain === false) return 'blocked';
    return 'prompt';
  })();

  const openSettings = useCallback(() => {
    // Browsers have no app-settings URL; Linking.openSettings is native-only.
    if (Platform.OS === 'web') return;
    void Linking.openSettings();
  }, []);

  return {
    permission,
    ui,
    requestPermission: () => void requestPermission(),
    openSettings,
  };
}
