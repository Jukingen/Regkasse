import { Ionicons } from '@expo/vector-icons';
import React, { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet } from 'react-native';

import { SoftColors, SoftRadius, SoftSpacing } from '../constants/SoftTheme';
import { usePosPin } from '../contexts/PosPinContext';
import {
  POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';

export function formatPosPinCountdown(remainingMs: number): string {
  const totalSeconds = Math.max(0, Math.ceil(remainingMs / 1000));
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${minutes}:${seconds.toString().padStart(2, '0')}`;
}

export function PosPinActiveBadge() {
  const { t } = useTranslation(['common']);
  const { isOverrideActive, remainingMs } = usePosPin();
  const pinOverrideEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_PIN_OVERRIDE);
  const styles = useMemo(() => createStyles(), []);
  if (!pinOverrideEnabled || !isOverrideActive) return null;

  const countdown = formatPosPinCountdown(remainingMs);
  const label = t('common:pinActive');
  const tooltip = t('common:pinActiveTooltip', { time: countdown });

  return (
    <View
      style={styles.badge}
      accessibilityRole="text"
      accessibilityLabel={`${label} ${countdown}`}
      accessibilityHint={tooltip}
      testID="pos-pin-active-badge">
      <Ionicons name="shield-checkmark" size={18} color={SoftColors.textInverse} />
      <Text style={styles.text}>{label}</Text>
      <Text style={styles.countdown} testID="pos-pin-active-countdown">
        {countdown}
      </Text>
    </View>
  );
}

function createStyles() {
  return StyleSheet.create({
    badge: {
      flexDirection: 'row',
      alignItems: 'center',
      gap: SoftSpacing.xs,
      backgroundColor: SoftColors.success,
      borderRadius: SoftRadius.md,
      paddingHorizontal: SoftSpacing.md,
      paddingVertical: SoftSpacing.sm,
    },
    text: {
      color: SoftColors.textInverse,
      fontWeight: '700',
      fontSize: 15,
    },
    countdown: {
      color: SoftColors.textInverse,
      fontWeight: '800',
      fontSize: 16,
      fontVariant: ['tabular-nums'],
    },
  });
}
