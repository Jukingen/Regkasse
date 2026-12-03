import { useFocusEffect } from 'expo-router';
import React, { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Pressable, RefreshControl, ScrollView, StyleSheet, Text, View } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { SoftColors, SoftRadius, SoftShadows, SoftSpacing, SoftTypography } from '../../constants/SoftTheme';
import { usePosRegisterReadiness } from '../../contexts/PosRegisterReadinessContext';
import { usePosStatusOverview } from '../../contexts/PosStatusOverviewContext';
import { fetchPosDailySales, type PosDailySales } from '../../services/api/dailySalesService';
import { WaveLoader } from '../../src/components/common/WaveLoader';
import { formatPrice } from '../../utils/formatPrice';
import { isValidPosCashRegisterId } from '../../utils/posCashRegister';

function resolveRegisterId(readinessId?: string | null, overviewId?: string | null): string | null {
  for (const id of [readinessId, overviewId]) {
    if (isValidPosCashRegisterId(id)) return id!.trim();
  }
  return null;
}

export default function TagesumsatzScreen() {
  const { t } = useTranslation(['reports', 'common']);
  const { data: registerData } = usePosRegisterReadiness();
  const { cashRegister: overviewRegister } = usePosStatusOverview();
  const registerId = resolveRegisterId(
    registerData?.effectiveRegisterId,
    overviewRegister?.effectiveRegisterId
  );
  const [summary, setSummary] = useState<PosDailySales | null>(null);
  const [loading, setLoading] = useState(true);
  const [refreshing, setRefreshing] = useState(false);
  const hasLoadedOnce = useRef(false);

  const load = useCallback(
    async (opts?: { silent?: boolean }) => {
      if (!opts?.silent) setLoading(true);
      try {
        const next = await fetchPosDailySales({ cashRegisterId: registerId });
        setSummary(next);
        hasLoadedOnce.current = true;
      } catch {
        if (!opts?.silent) {
          Alert.alert(t('common:error'), t('reports:tagesumsatz.loadError'));
        }
      } finally {
        setLoading(false);
        setRefreshing(false);
      }
    },
    [registerId, t]
  );

  useFocusEffect(
    useCallback(() => {
      load({ silent: hasLoadedOnce.current }).catch(() => undefined);
    }, [load])
  );

  const onRefresh = useCallback(() => {
    setRefreshing(true);
    load({ silent: true }).catch(() => undefined);
  }, [load]);

  const netTotal = (summary?.vatBreakdown ?? []).reduce((sum, row) => sum + row.net, 0);
  const vatTotal = (summary?.vatBreakdown ?? []).reduce((sum, row) => sum + row.vat, 0);

  return (
    <SafeAreaView style={styles.container} edges={['bottom']}>
      <View style={styles.header}>
        <View style={styles.headerText}>
          <Text style={styles.title}>{t('reports:tagesumsatz.title')}</Text>
          {summary?.businessDate ? <Text style={styles.subtitle}>{summary.businessDate}</Text> : null}
        </View>
        <Pressable
          style={styles.refreshButton}
          onPress={onRefresh}
          accessibilityRole="button"
          accessibilityLabel={t('reports:tagesumsatz.refresh')}>
          <Text style={styles.refreshLabel}>{t('reports:tagesumsatz.refresh')}</Text>
        </Pressable>
      </View>

      {loading && !summary ? (
        <View style={styles.centered}>
          <WaveLoader size={32} color={SoftColors.accent} />
        </View>
      ) : (
        <ScrollView
          contentContainerStyle={styles.content}
          refreshControl={<RefreshControl refreshing={refreshing} onRefresh={onRefresh} />}>
          {!registerId ? <Text style={styles.hint}>{t('reports:tagesumsatz.allRegisters')}</Text> : null}
          <View style={styles.cardRow}>
            <View style={styles.card}>
              <Text style={styles.cardLabel}>{t('reports:tagesumsatz.gross')}</Text>
              <Text style={styles.cardValue}>{formatPrice(summary?.totalSales ?? 0)}</Text>
            </View>
            <View style={styles.card}>
              <Text style={styles.cardLabel}>{t('reports:tagesumsatz.net')}</Text>
              <Text style={styles.cardValue}>{formatPrice(netTotal)}</Text>
            </View>
            <View style={styles.card}>
              <Text style={styles.cardLabel}>{t('reports:tagesumsatz.vat')}</Text>
              <Text style={styles.cardValue}>{formatPrice(vatTotal)}</Text>
            </View>
            <View style={styles.card}>
              <Text style={styles.cardLabel}>{t('reports:tagesumsatz.receiptCount')}</Text>
              <Text style={styles.cardValue}>{summary?.receiptCount ?? 0}</Text>
            </View>
          </View>

          <Text style={styles.section}>{t('reports:tagesumsatz.topProducts')}</Text>
          {(summary?.topProducts.length ?? 0) === 0 ? (
            <Text style={styles.hint}>{t('reports:tagesumsatz.emptyProducts')}</Text>
          ) : (
            summary?.topProducts.map((product) => (
              <View key={product.name} style={styles.row}>
                <View style={styles.rowText}>
                  <Text style={styles.rowTitle}>{product.name}</Text>
                  <Text style={styles.rowMeta}>
                    {t('reports:tagesumsatz.quantity')} {product.quantity}
                  </Text>
                </View>
                <Text style={styles.rowAmount}>{formatPrice(product.gross)}</Text>
              </View>
            ))
          )}

          <Text style={styles.section}>{t('reports:tagesumsatz.vatBreakdown')}</Text>
          {(summary?.vatBreakdown ?? []).map((row) => (
            <View key={row.rateLabel} style={styles.row}>
              <Text style={styles.rowTitle}>
                {t('reports:tagesumsatz.vat')} {row.rateLabel}
              </Text>
              <View style={styles.vatAmounts}>
                <Text style={styles.rowMeta}>
                  {t('reports:tagesumsatz.net')} {formatPrice(row.net)}
                </Text>
                <Text style={styles.rowMeta}>
                  {t('reports:tagesumsatz.vat')} {formatPrice(row.vat)}
                </Text>
                <Text style={styles.rowAmount}>{formatPrice(row.gross)}</Text>
              </View>
            </View>
          ))}
        </ScrollView>
      )}
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: SoftColors.bgPrimary,
  },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: SoftSpacing.md,
    paddingTop: SoftSpacing.sm,
    paddingBottom: SoftSpacing.sm,
    gap: SoftSpacing.sm,
  },
  headerText: {
    flex: 1,
  },
  title: {
    ...SoftTypography.h2,
    color: SoftColors.textPrimary,
  },
  subtitle: {
    ...SoftTypography.caption,
    color: SoftColors.textMuted,
    marginTop: 2,
  },
  refreshButton: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    backgroundColor: SoftColors.accent,
  },
  refreshLabel: {
    ...SoftTypography.label,
    color: SoftColors.textInverse,
    fontWeight: '700',
  },
  content: {
    padding: SoftSpacing.md,
    gap: SoftSpacing.sm,
    paddingBottom: SoftSpacing.xl,
  },
  centered: {
    flex: 1,
    alignItems: 'center',
    justifyContent: 'center',
  },
  hint: {
    ...SoftTypography.body,
    color: SoftColors.textMuted,
  },
  cardRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  card: {
    flexGrow: 1,
    flexBasis: '46%',
    backgroundColor: SoftColors.bgCard,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.md,
    ...SoftShadows.md,
  },
  cardLabel: {
    ...SoftTypography.caption,
    color: SoftColors.textMuted,
  },
  cardValue: {
    ...SoftTypography.h2,
    color: SoftColors.textPrimary,
    marginTop: 4,
  },
  section: {
    ...SoftTypography.label,
    color: SoftColors.textPrimary,
    marginTop: SoftSpacing.md,
  },
  row: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: SoftSpacing.sm,
    paddingVertical: SoftSpacing.sm,
    borderBottomWidth: StyleSheet.hairlineWidth,
    borderBottomColor: SoftColors.border,
  },
  rowText: {
    flex: 1,
  },
  rowTitle: {
    ...SoftTypography.body,
    color: SoftColors.textPrimary,
  },
  rowMeta: {
    ...SoftTypography.caption,
    color: SoftColors.textMuted,
  },
  rowAmount: {
    ...SoftTypography.label,
    color: SoftColors.textPrimary,
    fontWeight: '700',
  },
  vatAmounts: {
    alignItems: 'flex-end',
  },
});
