/**
 * Light/dark color helper for ThemedText and ThemedView.
 * Named keys stay compatible (`background`, `text`). Values come from SoftTheme.
 */

import { SoftColorsDark, SoftColorsLight, type SoftPalette } from '../constants/SoftTheme';
import { useColorScheme } from './useColorScheme';

function softValue(palette: SoftPalette, colorName: string): string {
  switch (colorName) {
    case 'background':
      return palette.bgPrimary;
    case 'text':
      return palette.textPrimary;
    case 'primary':
    case 'tint':
      return palette.accentDark;
    case 'border':
      return palette.border;
    default:
      return palette.textPrimary;
  }
}

export function useThemeColor(
  props: { light?: string; dark?: string },
  colorName: 'background' | 'text' | 'primary' | 'tint' | 'border'
) {
  const scheme = useColorScheme();
  const theme = scheme === 'dark' ? 'dark' : 'light';
  const colorFromProps = props[theme];

  if (colorFromProps) {
    return colorFromProps;
  }
  const palette = theme === 'dark' ? SoftColorsDark : SoftColorsLight;
  return softValue(palette, colorName);
}
