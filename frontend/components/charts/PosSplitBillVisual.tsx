import React from 'react';
import { StyleSheet, Text, View } from 'react-native';

import { PosShareBars, type PosShareBarItem } from '../reports/PosShareBars';
import { SoftColors, SoftSpacing, SoftTypography } from '../../constants/SoftTheme';

type PosSplitBillVisualProps = {
  items: PosShareBarItem[];
  title: string;
  testID?: string;
};

export function PosSplitBillVisual({
  items,
  title,
  testID = 'pos-split-bill-visual',
}: PosSplitBillVisualProps) {
  return (
    <View style={styles.wrap} testID={testID}>
      <Text style={styles.title}>{title}</Text>
      <PosShareBars items={items} fillColor={SoftColors.accent} trackColor={SoftColors.bgSecondary} />
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: {
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
  },
  title: {
    ...SoftTypography.label,
    color: SoftColors.textPrimary,
    fontWeight: '700',
    marginBottom: SoftSpacing.xs,
  },
});
