import React from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, Text } from 'react-native';

import { SoftColors, SoftPosUi, SoftRadius, SoftSpacing } from '../constants/SoftTheme';
import { useNotify } from '../contexts/NotificationContext';
import {
  POS_FEATURE_FLAG_ENABLE_GASTRO_EXTRA_BUTTONS,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';

/**
 * Example tenant UI flag. Rendered only when EnableGastroExtraButtons is on.
 * Visibility only — the press shows a toast and does not call a new API.
 */
export function GastroExtraButton() {
  const enabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_GASTRO_EXTRA_BUTTONS);
  const { t } = useTranslation(['checkout']);
  const notify = useNotify();

  if (!enabled) return null;

  const label = t('checkout:posFlow.gastroExtra.button');

  return (
    <Pressable
      onPress={() => notify.info(t('checkout:posFlow.gastroExtra.toast'), 2500)}
      accessibilityRole="button"
      accessibilityLabel={label}
      testID="gastro-extra-button"
      style={styles.button}
    >
      <Text style={styles.buttonText}>{label}</Text>
    </Pressable>
  );
}

const styles = StyleSheet.create({
  button: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    backgroundColor: SoftColors.accentDark,
    alignItems: 'center',
    justifyContent: 'center',
  },
  buttonText: {
    color: SoftColors.textInverse,
    fontWeight: '600',
  },
});
