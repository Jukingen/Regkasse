import { Ionicons } from '@expo/vector-icons';
import React from 'react';
import { useTranslation } from 'react-i18next';
import { StyleSheet, Text, View } from 'react-native';

import { SoftColors, SoftSpacing, SoftTypography } from '../constants/SoftTheme';
import {
  POS_TABLE_STATUS_COLORS,
  POS_TABLE_STATUS_ICONS,
  type PosTableVisualStatus,
} from '../utils/posTableStatus';

export function TableStatusLegend() {
  const { t } = useTranslation(['checkout']);
  const items: { status: PosTableVisualStatus; label: string }[] = [
    { status: 'empty', label: t('checkout:posFlow.tableSelector.statusFree') },
    { status: 'occupied', label: t('checkout:posFlow.tableSelector.statusOccupied') },
    { status: 'reserved', label: t('checkout:posFlow.tableSelector.statusReserved') },
    { status: 'cleaning', label: t('checkout:posFlow.tableSelector.statusCleaning') },
  ];

  return (
    <View
      style={styles.row}
      testID="pos-table-status-legend"
      accessibilityRole="summary"
      accessibilityLabel={t('checkout:posFlow.tableSelector.legendTitle')}>
      {items.map((item) => (
        <View
          key={item.status}
          style={styles.item}
          testID={`pos-table-status-legend-${item.status}`}
          accessibilityLabel={item.label}>
          <Ionicons
            name={POS_TABLE_STATUS_ICONS[item.status]}
            size={14}
            color={POS_TABLE_STATUS_COLORS[item.status]}
          />
          <View style={[styles.swatch, { backgroundColor: POS_TABLE_STATUS_COLORS[item.status] }]} />
          <Text style={styles.label}>{item.label}</Text>
        </View>
      ))}
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
    marginBottom: SoftSpacing.sm,
    alignItems: 'center',
  },
  item: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 4,
    minHeight: 44,
    paddingVertical: 4,
  },
  swatch: {
    width: 10,
    height: 10,
    borderRadius: 5,
  },
  label: {
    ...SoftTypography.caption,
    color: SoftColors.textSecondary,
    fontWeight: '600',
  },
});
