import { SoftColorsDark, SoftColorsLight, SoftPosUi, type SoftPalette } from '../constants/SoftTheme';
import { useTheme } from '../contexts/ThemeContext';

/**
 * Soft palette for the current appearance.
 * `ThemeContext.isDark` already combines the saved `light | dark | system`
 * preference with the OS color scheme.
 */
export function useSoftTheme(): SoftPalette {
  const { isDark } = useTheme();
  return isDark ? SoftColorsDark : SoftColorsLight;
}

/** Touch targets, receipt face, and focus ring size. Independent of light/dark. */
export function useSoftPosUi(): typeof SoftPosUi {
  return SoftPosUi;
}
