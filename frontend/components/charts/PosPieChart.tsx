import React, { useMemo } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import Svg, { Circle, Path } from 'react-native-svg';

import { SoftColors, SoftSpacing, SoftTypography } from '../../constants/SoftTheme';

export type PosPieSlice = {
  key: string;
  label: string;
  value: number;
  color: string;
};

type PosPieChartProps = {
  slices: PosPieSlice[];
  size?: number;
  testID?: string;
};

function polar(cx: number, cy: number, radius: number, angleDeg: number) {
  const rad = ((angleDeg - 90) * Math.PI) / 180;
  return { x: cx + radius * Math.cos(rad), y: cy + radius * Math.sin(rad) };
}

function slicePath(cx: number, cy: number, radius: number, start: number, end: number): string {
  const startPoint = polar(cx, cy, radius, end);
  const endPoint = polar(cx, cy, radius, start);
  const largeArc = end - start > 180 ? 1 : 0;
  return `M ${cx} ${cy} L ${startPoint.x} ${startPoint.y} A ${radius} ${radius} 0 ${largeArc} 0 ${endPoint.x} ${endPoint.y} Z`;
}

export function PosPieChart({ slices, size = 148, testID = 'pos-pie-chart' }: PosPieChartProps) {
  const total = slices.reduce((sum, slice) => sum + Math.max(0, slice.value), 0);
  const radius = size / 2 - 4;
  const cx = size / 2;
  const cy = size / 2;

  const paths = useMemo(() => {
    if (total <= 0) return [];
    let cursor = 0;
    return slices
      .filter((slice) => slice.value > 0)
      .map((slice) => {
        const sweep = (slice.value / total) * 360;
        const start = cursor;
        const end = cursor + sweep;
        cursor = end;
        return { ...slice, d: slicePath(cx, cy, radius, start, end === 360 ? 359.99 : end) };
      });
  }, [cx, cy, radius, slices, total]);

  return (
    <View style={styles.wrap} testID={testID} accessibilityRole="image">
      <Svg width={size} height={size}>
        {total <= 0 ? (
          <Circle cx={cx} cy={cy} r={radius} fill={SoftColors.bgSecondary} />
        ) : (
          paths.map((slice) => <Path key={slice.key} d={slice.d} fill={slice.color} />)
        )}
      </Svg>
      <View style={styles.legend}>
        {slices.map((slice) => (
          <View key={slice.key} style={styles.legendRow}>
            <View style={[styles.swatch, { backgroundColor: slice.color }]} />
            <Text style={styles.legendLabel}>{slice.label}</Text>
            <Text style={styles.legendValue}>{slice.value.toFixed(2)} €</Text>
          </View>
        ))}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.md,
    flexWrap: 'wrap',
  },
  legend: {
    flex: 1,
    minWidth: 140,
    gap: SoftSpacing.xs,
  },
  legendRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
  },
  swatch: {
    width: 10,
    height: 10,
    borderRadius: 5,
  },
  legendLabel: {
    ...SoftTypography.caption,
    color: SoftColors.textPrimary,
    flex: 1,
  },
  legendValue: {
    ...SoftTypography.caption,
    color: SoftColors.textPrimary,
    fontWeight: '700',
  },
});
