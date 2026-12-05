import { Platform } from 'react-native';

/** KeyboardAvoidingView behavior for the POS payment sheet. */
export function paymentKeyboardAvoidingBehavior(
  platform: typeof Platform.OS = Platform.OS
): 'padding' | 'height' | undefined {
  if (platform === 'ios') return 'padding';
  if (platform === 'android') return 'height';
  return undefined;
}
