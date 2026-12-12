import React, { useMemo } from 'react';
import { StyleSheet, Text, View } from 'react-native';

import { SoftRadius, SoftSpacing, SoftTypography, type SoftPalette } from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { visibleShareBarFractions } from '../../utils/shareBarFractions';

export type PosShareBarItem = {
  key: string;
  label: string;
  meta?: string;
  amount: string;
  value: number;
};

type PosShareBarsProps = {
  items: PosShareBarItem[];
  fillColor: string;
  trackColor: string;
};

export function PosShareBars({ items, fillColor, trackColor }: PosShareBarsProps) {
  const theme = useSoftTheme();
  const styles = useMemo(() => createStyles(theme), [theme]);
  const fractions = visibleShareBarFractions(items.map((item) => item.value));

  return (
    <View>
      {items.map((item, index) => {
        const fraction = fractions[index] ?? 0;
        return (
          <View key={item.key} style={styles.row}>
            <View style={styles.header}>
              <View style={styles.textBlock}>
                <Text style={styles.label}>{item.label}</Text>
                {item.meta ? <Text style={styles.meta}>{item.meta}</Text> : null}
              </View>
              <Text style={styles.amount}>{item.amount}</Text>
            </View>
            <View
              style={[styles.track, { backgroundColor: trackColor }]}
              accessibilityElementsHidden
              importantForAccessibility="no-hide-descendants">
              <View
                style={[
                  styles.fill,
                  {
                    width: `${fraction * 100}%`,
                    backgroundColor: fillColor,
                  },
                ]}
              />
            </View>
          </View>
        );
      })}
    </View>
  );
}

function createStyles(theme: SoftPalette) {
  return StyleSheet.create({
    row: {
      gap: SoftSpacing.xs,
      paddingVertical: SoftSpacing.sm,
      borderBottomWidth: StyleSheet.hairlineWidth,
      borderBottomColor: theme.border,
    },
    header: {
      flexDirection: 'row',
      alignItems: 'center',
      justifyContent: 'space-between',
      gap: SoftSpacing.sm,
    },
    textBlock: {
      flex: 1,
    },
    label: {
      ...SoftTypography.body,
      color: theme.textPrimary,
    },
    meta: {
      ...SoftTypography.caption,
      color: theme.textMuted,
      marginTop: 2,
    },
    amount: {
      ...SoftTypography.label,
      color: theme.textPrimary,
      fontWeight: '700',
    },
    track: {
      height: 8,
      borderRadius: SoftRadius.full,
      overflow: 'hidden',
    },
    fill: {
      height: 8,
      borderRadius: SoftRadius.full,
    },
  });
}
