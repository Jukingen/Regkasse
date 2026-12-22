import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet } from 'react-native';

import { SoftRadius, SoftSpacing } from '../constants/SoftTheme';
import {
  getPosPinExpiresAtMs,
  isPosPinOverrideActive,
  subscribePosPinSession,
} from '../services/posPin/posPinSession';

function formatCountdown(remainingMs: number): string {
  const totalSeconds = Math.max(0, Math.ceil(remainingMs / 1000));
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${minutes}:${seconds.toString().padStart(2, '0')}`;
}

export function PosPinActiveBadge() {
  const { t } = useTranslation(['common']);
  const [nowMs, setNowMs] = useState(() => Date.now());

  useEffect(
    () =>
      subscribePosPinSession(() => {
        setNowMs(Date.now());
      }),
    []
  );

  useEffect(() => {
    if (!isPosPinOverrideActive()) return undefined;
    const id = setInterval(() => {
      setNowMs(Date.now());
    }, 1000);
    return () => {
      clearInterval(id);
    };
  }, [nowMs]);

  const expiresAt = getPosPinExpiresAtMs();
  const styles = useMemo(() => createStyles(), []);
  if (!expiresAt || !isPosPinOverrideActive()) return null;

  const remaining = expiresAt - nowMs;
  if (remaining <= 0) return null;

  const label = `${t('common:pinActive')} (${formatCountdown(remaining)})`;
  return (
    <View style={styles.badge} accessibilityRole="text" accessibilityLabel={label} testID="pos-pin-active-badge">
      <Text style={styles.text}>{label}</Text>
    </View>
  );
}

function createStyles() {
  return StyleSheet.create({
    badge: {
      backgroundColor: '#1f8a4c',
      borderRadius: SoftRadius.md,
      paddingHorizontal: SoftSpacing.sm,
      paddingVertical: 4,
    },
    text: {
      color: '#fff',
      fontWeight: '700',
      fontSize: 12,
    },
  });
}
