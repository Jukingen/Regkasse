import React, { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { StyleSheet, Text, TouchableOpacity, View } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useTheme } from '../contexts/ThemeContext';
import { useSoftTheme } from '../hooks/useSoftTheme';

const THEME_MODES = [
  { mode: 'light', key: 'settings:lightMode' },
  { mode: 'dark', key: 'settings:darkMode' },
  { mode: 'system', key: 'settings:systemTheme' },
] as const;

export default function ThemeSelector() {
  const { t } = useTranslation(['settings']);
  const { themeMode, setThemeMode } = useTheme();
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createThemeColorStyles(theme), [theme]);

  return (
    <View>
      <Text style={[styles.title, { color: theme.textPrimary }]}>{t('settings:theme')}</Text>
      <View style={styles.row} accessibilityRole="radiogroup">
        {THEME_MODES.map((item) => {
          const selected = themeMode === item.mode;
          return (
            <TouchableOpacity
              key={item.mode}
              style={[
                styles.button,
                colorStyles.button,
                selected && colorStyles.selected,
              ]}
              onPress={() => setThemeMode(item.mode)}
              accessibilityRole="radio"
              accessibilityState={{ selected }}
              accessibilityLabel={t(item.key)}
              activeOpacity={0.85}>
              <Text style={[styles.text, selected ? colorStyles.selectedText : colorStyles.text]}>
                {t(item.key)}
              </Text>
            </TouchableOpacity>
          );
        })}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  title: {
    ...SoftTypography.label,
    marginBottom: SoftSpacing.xs,
  },
  row: {
    flexDirection: 'row',
    justifyContent: 'center',
    flexWrap: 'wrap',
    marginVertical: 12,
  },
  button: {
    minWidth: 64,
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginHorizontal: 6,
    marginVertical: 4,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: SoftPosUi.focusRingWidth,
  },
  text: {
    ...SoftTypography.body,
    fontWeight: 'bold',
  },
});

function createThemeColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    button: { backgroundColor: theme.bgSecondary, borderColor: theme.infoText },
    selected: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    text: { color: theme.textPrimary },
    selectedText: { color: theme.textInverse },
  });
}
