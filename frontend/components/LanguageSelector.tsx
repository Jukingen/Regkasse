// Bu komponent, kullanıcıya Almanca, Türkçe veya İngilizce dil seçimi sunar. Erişilebilir ve dokunmatik uyumludur.
import React, { useCallback, useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { View, TouchableOpacity, Text, StyleSheet } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { changeLanguage } from '../i18n';
import { normalizeTextLocale, toUserSettingsLanguage, type TextLocale } from '../i18n/localeUtils';
import { updateUserLanguage } from '../services/api/userSettingsService';

const LANGUAGES = [
  { code: 'de', key: 'settings:languageSelector.de' },
  { code: 'en', key: 'settings:languageSelector.en' },
  { code: 'tr', key: 'settings:languageSelector.tr' },
] as const;

const LanguageSelector = () => {
  const { i18n, t } = useTranslation(['settings']);

  const currentLang = useMemo(
    () => normalizeTextLocale(i18n.resolvedLanguage ?? i18n.language),
    [i18n.language, i18n.resolvedLanguage]
  );
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createLanguageColorStyles(theme), [theme]);
  const styles = useMemo(() => composeLanguageStyles(colorStyles), [colorStyles]);

  const handleSelect = useCallback(
    async (code: TextLocale) => {
      if (currentLang === code) {
        return;
      }

      try {
        await changeLanguage(code);
        // Persist to backend so the next login restores the same UI language.
        try {
          await updateUserLanguage(toUserSettingsLanguage(code));
        } catch (persistError) {
          console.warn('Language updated locally; backend sync failed:', persistError);
        }
      } catch (error) {
        console.error('Language change failed:', error);
        console.warn(t('settings:languageSelector.changeFailed'));
      }
    },
    [currentLang, t]
  );

  // CRITICAL FIX: LANGUAGES array'ini useMemo ile optimize et
  const languageButtons = useMemo(
    () =>
      LANGUAGES.map((lang) => (
        <TouchableOpacity
          key={lang.code}
          style={[styles.button, currentLang === lang.code && styles.selected]}
          onPress={() => handleSelect(lang.code)}
          accessibilityRole="radio"
          accessibilityState={{ selected: currentLang === lang.code }}
          accessibilityLabel={t(lang.key)}
          activeOpacity={0.85}>
          <Text style={[styles.text, currentLang === lang.code && styles.selectedText]}>
            {t(lang.key)}
          </Text>
        </TouchableOpacity>
      )),
    [currentLang, handleSelect, styles, t]
  );

  return (
    <View style={styles.row} accessibilityRole="radiogroup">
      {languageButtons}
    </View>
  );
};

const layoutStyles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    justifyContent: 'center',
    marginVertical: 12,
  },
  button: {
    minWidth: 64,
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginHorizontal: 6,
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

function createLanguageColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    button: { backgroundColor: theme.bgSecondary, borderColor: theme.infoText },
    selected: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    text: { color: theme.textPrimary },
    selectedText: { color: theme.textInverse },
  });
}

type LanguageColorStyles = ReturnType<typeof createLanguageColorStyles>;

function composeLanguageStyles(colorStyles: LanguageColorStyles) {
  return {
    row: layoutStyles.row,
    button: [layoutStyles.button, colorStyles.button],
    selected: colorStyles.selected,
    text: [layoutStyles.text, colorStyles.text],
    selectedText: colorStyles.selectedText,
  };
}

export default LanguageSelector;
