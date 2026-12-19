import { useCameraPermissions } from 'expo-camera';

/** Web camera permission hook — browser getUserMedia prompt via expo-camera. */
export function useNativeCameraPermissions() {
  return useCameraPermissions();
}
