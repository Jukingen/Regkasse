import { Ionicons } from '@expo/vector-icons';
import React, { useMemo } from 'react';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, TouchableOpacity } from 'react-native';

import { useTseStatus } from '../hooks/useTseStatus';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { formatUserDateTime } from '../utils/dateFormatter';
import { TseStatusBadge } from './TseStatusBadge';

interface TseStatusIndicatorProps {
  showDetails?: boolean;
}

export const TseStatusIndicator: React.FC<TseStatusIndicatorProps> = ({
  showDetails = true,
}) => {
  const { t } = useTranslation(['system']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const { status, loading, details, showTestBadge, refetch } = useTseStatus();
  const na = t('system:tse.tooltip.na');
  const statusColor =
    status === 'Inactive'
      ? theme.errorText
      : status === 'Degraded'
        ? theme.warningText
        : theme.successText;

  if (loading && !details.lastCheck) {
    return (
      <View style={styles.container}>
        <WaveLoader size={18} color={theme.accentDark} />
        <Text style={styles.loadingText}>{t('system:tse.indicator.checking')}</Text>
      </View>
    );
  }

  return (
    <View style={[styles.container, { borderColor: statusColor }]}>
      <View style={styles.badgeRow}>
        <TseStatusBadge />
        <TouchableOpacity onPress={() => void refetch()} accessibilityRole="button">
          <Ionicons name="refresh" size={16} color={statusColor} />
        </TouchableOpacity>
      </View>
      {showDetails ? (
        <View style={styles.detailsContainer}>
          <Text style={styles.detailText}>
            {t('system:tse.tooltip.scuId')}: {details.scuId?.trim() || na}
          </Text>
          <Text style={styles.detailText}>
            {t('system:tse.tooltip.lastCheck')}:{' '}
            {formatUserDateTime(details.lastCheck, { includeSeconds: true }) || na}
          </Text>
          <Text style={styles.detailText}>
            {t('system:tse.tooltip.certificateUntil')}:{' '}
            {formatUserDateTime(details.certificateValidUntil) || na}
          </Text>
          <Text style={styles.detailText}>
            {t('system:tse.tooltip.environment')}:{' '}
            {details.environment?.trim() || (showTestBadge ? 'TEST' : na)}
          </Text>
        </View>
      ) : null}
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    padding: SoftSpacing.sm,
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    backgroundColor: theme.bgPrimary,
    marginVertical: SoftSpacing.xs,
  },
  badgeRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: SoftSpacing.xs,
  },
  loadingText: {
    fontSize: 12,
    color: theme.textSecondary,
    marginLeft: SoftSpacing.xs,
  },
  detailsContainer: {
    marginTop: SoftSpacing.xs,
    paddingTop: SoftSpacing.xs,
    borderTopWidth: 1,
    borderTopColor: theme.border,
  },
  detailText: {
    fontSize: 11,
    color: theme.textSecondary,
    marginBottom: 2,
  },
});
}
