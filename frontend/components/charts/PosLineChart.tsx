import React, { useMemo } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import Svg, { Circle, Path } from 'react-native-svg';

import { SoftColors, SoftSpacing, SoftTypography } from '../../constants/SoftTheme';

export type PosLineChartPoint = {
  key: string;
  label: string;
  value: number;
};

type PosLineChartProps = {
  points: PosLineChartPoint[];
  width?: number;
  height?: number;
  stroke?: string;
  testID?: string;
};

export function PosLineChart({
  points,
  width = 320,
  height = 160,
  stroke = SoftColors.accent,
  testID = 'pos-line-chart',
}: PosLineChartProps) {
  const padding = { top: 12, right: 12, bottom: 28, left: 12 };
  const innerW = Math.max(1, width - padding.left - padding.right);
  const innerH = Math.max(1, height - padding.top - padding.bottom);
  const maxValue = Math.max(1, ...points.map((point) => point.value));

  const coords = useMemo(() => {
    if (points.length === 0) return [];
    return points.map((point, index) => {
      const x =
        padding.left + (points.length === 1 ? innerW / 2 : (index / (points.length - 1)) * innerW);
      const y = padding.top + innerH - (Math.max(0, point.value) / maxValue) * innerH;
      return { ...point, x, y };
    });
  }, [innerH, innerW, maxValue, padding.left, padding.top, points]);

  const path = coords
    .map((point, index) => `${index === 0 ? 'M' : 'L'} ${point.x.toFixed(1)} ${point.y.toFixed(1)}`)
    .join(' ');

  return (
    <View testID={testID} accessibilityRole="image">
      <Svg width={width} height={height}>
        {path ? <Path d={path} stroke={stroke} strokeWidth={2.5} fill="none" /> : null}
        {coords.map((point) => (
          <Circle key={point.key} cx={point.x} cy={point.y} r={3.5} fill={stroke} />
        ))}
      </Svg>
      <View style={styles.labels}>
        {points.map((point) => (
          <Text key={point.key} style={styles.label} numberOfLines={1}>
            {point.label}
          </Text>
        ))}
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  labels: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    marginTop: -SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.xs,
  },
  label: {
    ...SoftTypography.caption,
    color: SoftColors.textMuted,
    flex: 1,
    textAlign: 'center',
    fontSize: 10,
  },
});
