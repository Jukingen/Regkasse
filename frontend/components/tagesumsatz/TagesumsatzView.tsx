import React from 'react';
import { useTranslation } from 'react-i18next';
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';

import {
  SoftColors,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
} from '../../constants/SoftTheme';
import type { DailySalesSummary } from '../../services/api/parseDailySalesSummary';
import { formatPrice } from '../../utils/formatPrice';

type TagesumsatzViewProps = {
  dateLabel: string;
  summary: DailySalesSummary | null;
  loading: boolean;
  error: string | null;
  onRefresh: () => void;
  dateControl: React.ReactNode;
};

export function TagesumsatzView({
  dateLabel,
  summary,
  loading,
  error,
  onRefresh,
  dateControl,
}: TagesumsatzViewProps) {
  const { t } = useTranslation(['reports']);

  return (
    <ScrollView contentContainerStyle={styles.page} testID="tagesumsatz-screen">
      <Text style={styles.title}>{t('reports:tagesumsatz.title')}</Text>
      <Text style={styles.date} accessibilityRole="text">
        {t('reports:tagesumsatz.date')}: {dateLabel}
      </Text>
      <View style={styles.toolbar}>
        {dateControl}
        <Pressable
          onPress={onRefresh}
          disabled={loading}
          accessibilityRole="button"
          accessibilityLabel={t('reports:tagesumsatz.refresh')}
          testID="tagesumsatz-refresh"
          style={({ pressed }) => [styles.refresh, pressed && styles.pressed, loading && styles.disabled]}>
          <Text style={styles.refreshText}>{t('reports:tagesumsatz.refresh')}</Text>
        </Pressable>
      </View>

      {loading && !summary ? <ActivityIndicator color={SoftColors.accentDark} /> : null}
      {error ? <Text style={styles.error}>{error}</Text> : null}

      {summary ? (
        <>
          <View style={styles.cardRow}>
            <Metric label={t('reports:tagesumsatz.gross')} value={formatPrice(summary.gross)} />
            <Metric label={t('reports:tagesumsatz.net')} value={formatPrice(summary.net)} />
            <Metric label={t('reports:tagesumsatz.vat')} value={formatPrice(summary.vat)} />
            <Metric label={t('reports:tagesumsatz.receipts')} value={String(summary.receiptCount)} />
          </View>

          <View style={styles.card}>
            <Text style={styles.section}>{t('reports:tagesumsatz.payments')}</Text>
            {summary.payments.map((row) => (
              <View key={row.label} style={styles.line}>
                <Text style={styles.lineName}>{row.label}</Text>
                <Text style={styles.lineMeta}>
                  {row.count} · {formatPrice(row.amount)}
                </Text>
              </View>
            ))}
          </View>

          <View style={styles.card}>
            <Text style={styles.section}>{t('reports:tagesumsatz.topProducts')}</Text>
            <Text style={styles.hint}>{t('reports:tagesumsatz.topProductsHint')}</Text>
            {summary.topProducts.length === 0 ? (
              <Text style={styles.empty}>{t('reports:tagesumsatz.emptyProducts')}</Text>
            ) : (
              summary.topProducts.map((product, index) => (
                <View key={`${product.name}-${index}`} style={styles.line}>
                  <Text style={styles.lineName}>{`${index + 1}. ${product.name}`}</Text>
                  <Text style={styles.lineMeta}>{product.quantity}</Text>
                </View>
              ))
            )}
          </View>
        </>
      ) : null}
    </ScrollView>
  );
}

function Metric({ label, value }: { label: string; value: string }) {
  return (
    <View style={styles.metric}>
      <Text style={styles.metricLabel}>{label}</Text>
      <Text style={styles.metricValue}>{value}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  page: {
    padding: SoftSpacing.md,
    gap: SoftSpacing.md,
    backgroundColor: SoftColors.bgPrimary,
  },
  title: {
    ...SoftTypography.h2,
    color: SoftColors.textPrimary,
  },
  date: {
    ...SoftTypography.body,
    color: SoftColors.textSecondary,
  },
  toolbar: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
    flexWrap: 'wrap',
  },
  refresh: {
    backgroundColor: SoftColors.accent,
    borderRadius: SoftRadius.full,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    minHeight: 40,
    justifyContent: 'center',
  },
  refreshText: {
    ...SoftTypography.label,
    color: SoftColors.textPrimary,
    fontWeight: '700',
  },
  pressed: { opacity: 0.85 },
  disabled: { opacity: 0.6 },
  error: {
    ...SoftTypography.body,
    color: SoftColors.error,
  },
  cardRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  metric: {
    flexGrow: 1,
    minWidth: 140,
    backgroundColor: SoftColors.bgCard,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    borderWidth: 1,
    borderColor: SoftColors.border,
    ...SoftShadows.md,
  },
  metricLabel: {
    ...SoftTypography.caption,
    color: SoftColors.textSecondary,
  },
  metricValue: {
    ...SoftTypography.h3,
    color: SoftColors.textPrimary,
    marginTop: 4,
  },
  card: {
    backgroundColor: SoftColors.bgCard,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    borderWidth: 1,
    borderColor: SoftColors.border,
    gap: SoftSpacing.xs,
    ...SoftShadows.md,
  },
  section: {
    ...SoftTypography.h3,
    color: SoftColors.textPrimary,
  },
  hint: {
    ...SoftTypography.caption,
    color: SoftColors.textSecondary,
  },
  empty: {
    ...SoftTypography.body,
    color: SoftColors.textSecondary,
  },
  line: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    gap: SoftSpacing.sm,
    paddingVertical: 4,
  },
  lineName: {
    ...SoftTypography.body,
    color: SoftColors.textPrimary,
    flex: 1,
  },
  lineMeta: {
    ...SoftTypography.body,
    color: SoftColors.textSecondary,
  },
});
