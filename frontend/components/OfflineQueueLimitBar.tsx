import React, { useMemo } from 'react';
import { StyleSheet, Text, View } from 'react-native';

import { type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import {
  offlineLimitPercent,
  resolveOfflineLimitBarTone,
  type OfflineLimitBarTone,
} from '../utils/offlineQueueLimit';

export type OfflineQueueLimitBarProps = {
  current: number;
  limit: number;
  label: string;
};

const TONE_STYLE: Record<OfflineLimitBarTone, 'limitOk' | 'limitWarning' | 'limitExceeded'> = {
  green: 'limitOk',
  yellow: 'limitWarning',
  red: 'limitExceeded',
};

export function OfflineQueueLimitBar({ current, limit, label }: OfflineQueueLimitBarProps) {
  const theme = useSoftTheme();
  const styles = useMemo(() => createLimitBarStyles(theme), [theme]);
  const percent = offlineLimitPercent(current, limit);
  const tone = resolveOfflineLimitBarTone(percent);
  const fill = Math.min(100, percent);
  const namedStyle = TONE_STYLE[tone];
  const toneColor =
    tone === 'green' ? theme.successText : tone === 'yellow' ? theme.warningText : theme.errorText;

  return (
    <View
      style={styles.wrap}
      testID="offline-queue-limit-bar"
      accessibilityRole="progressbar"
      accessibilityLabel={label}
      accessibilityValue={{ min: 0, max: limit, now: current }}
    >
      <Text style={styles.label}>{label}</Text>
      <View style={styles.track} testID="offline-queue-limit-track">
        <View
          testID={`offline-queue-limit-fill-${tone}`}
          style={[styles.fill, styles[namedStyle], { width: `${fill}%`, backgroundColor: toneColor }]}
        />
      </View>
    </View>
  );
}

function createLimitBarStyles(theme: SoftPalette) {
  return StyleSheet.create({
    wrap: {
      marginBottom: 10,
    },
    label: {
      fontSize: 12,
      color: theme.infoText,
      fontWeight: '600',
      marginBottom: 6,
    },
    track: {
      height: 8,
      borderRadius: 4,
      backgroundColor: theme.border,
      overflow: 'hidden',
    },
    fill: {
      height: 8,
      borderRadius: 4,
    },
    limitOk: {
      backgroundColor: theme.successText,
    },
    limitWarning: {
      backgroundColor: theme.warningText,
    },
    limitExceeded: {
      backgroundColor: theme.errorText,
    },
  });
}
