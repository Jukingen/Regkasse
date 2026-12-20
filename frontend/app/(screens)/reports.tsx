// Bu ekran, kasiyerin tek tuşla gün sonu (Tagesende) raporu almasını ve eski raporları görmesini sağlar. Rol bazlı erişim uygulanır.
import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, TouchableOpacity, FlatList, Pressable } from 'react-native';

import { PosLineChart } from '../../components/charts/PosLineChart';
import { type SoftPalette } from '../../constants/SoftTheme';
import { useAuth } from '../../contexts/AuthContext';
import { useNotify } from '../../contexts/NotificationContext';
import { usePosStatusOverview } from '../../contexts/PosStatusOverviewContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { fetchPaymentHistory } from '../../services/api/paymentHistoryService';
import { formatPrice } from '../../utils/formatPrice';
import { isValidPosCashRegisterId } from '../../utils/posCashRegister';
import { buildSalesTrend, type SalesTrendMode } from '../../utils/posChartData';

// Örnek rapor tipi
interface DailyReport {
  id: string;
  date: string;
  cashier: string;
  totalAmount: number;
  status: 'closed' | 'open';
  downloadLinks?: {
    csv?: string;
    pdf?: string;
    json?: string;
  };
}

const DEMO_REPORTS: DailyReport[] = [
  {
    id: '1',
    date: '2024-07-18',
    cashier: 'Kasiyer1',
    totalAmount: 1234.56,
    status: 'closed',
    downloadLinks: {
      csv: '#',
      pdf: '#',
      json: '#',
    },
  },
  {
    id: '2',
    date: '2024-07-17',
    cashier: 'Kasiyer2',
    totalAmount: 987.65,
    status: 'closed',
  },
  {
    id: '3',
    date: '2024-07-16',
    cashier: 'Kasiyer1',
    totalAmount: 1102.4,
    status: 'closed',
  },
  {
    id: '4',
    date: '2024-07-15',
    cashier: 'Kasiyer2',
    totalAmount: 876.2,
    status: 'closed',
  },
  {
    id: '5',
    date: '2024-07-14',
    cashier: 'Kasiyer1',
    totalAmount: 940.15,
    status: 'closed',
  },
  {
    id: '6',
    date: '2024-07-13',
    cashier: 'Kasiyer2',
    totalAmount: 1011.8,
    status: 'closed',
  },
  {
    id: '7',
    date: '2024-07-12',
    cashier: 'Kasiyer1',
    totalAmount: 799.5,
    status: 'closed',
  },
];

const ReportsScreen = () => {
  const { user } = useAuth();
  const { t, i18n } = useTranslation('reports');
  const notify = useNotify();
  const theme = useSoftTheme();
  const styles = useMemo(() => createReportsStyles(theme), [theme]);
  const { cashRegister } = usePosStatusOverview();
  const [reports, setReports] = useState<DailyReport[]>([]);
  const [loading, setLoading] = useState(false);
  const [creating, setCreating] = useState(false);
  const [trendMode, setTrendMode] = useState<SalesTrendMode>('daily');
  const [trendItems, setTrendItems] = useState<
    { createdAt: string; totalAmount: number; isStorno?: boolean; isRefund?: boolean }[]
  >([]);
  const createReportTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // Demo is user flag (IsDemo), not a role name
  const isDemo = user?.isDemo === true;
  const registerId = isValidPosCashRegisterId(cashRegister?.effectiveRegisterId)
    ? cashRegister!.effectiveRegisterId!.trim()
    : null;

  // Raporları getir (örnek veri ile simüle)
  useEffect(() => {
    setLoading(true);
    // Demo users see sample rows. Live cashiers use Tagesabschluss / Tagesumsatz, not placeholder reports.
    const timer = setTimeout(() => {
      setReports(isDemo ? DEMO_REPORTS : []);
      setLoading(false);
    }, 800);
    return () => {
      clearTimeout(timer);
    };
  }, [isDemo]);

  useEffect(() => {
    return () => {
      if (createReportTimerRef.current) {
        clearTimeout(createReportTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    let cancelled = false;
    const language = (i18n.language || 'de').split('-')[0];

    const loadTrend = async () => {
      const demoTrend = DEMO_REPORTS.map((report) => ({
        createdAt: `${report.date}T12:00:00`,
        totalAmount: report.totalAmount,
      }));
      if (!registerId) {
        setTrendItems(isDemo ? demoTrend : []);
        return;
      }
      try {
        const history = await fetchPaymentHistory({
          hours: 168,
          limit: 100,
          language,
          cashRegisterId: registerId,
        });
        if (!cancelled) {
          setTrendItems(history.payments);
        }
      } catch {
        if (!cancelled) {
          setTrendItems(isDemo ? demoTrend : []);
        }
      }
    };

    void loadTrend();
    return () => {
      cancelled = true;
    };
  }, [i18n.language, isDemo, registerId]);

  const trendPoints = useMemo(() => {
    const now = registerId ? new Date() : new Date('2024-07-18T12:00:00');
    return buildSalesTrend(trendItems, trendMode, now);
  }, [registerId, trendItems, trendMode]);

  const trendHasSales = trendPoints.some((point) => point.value > 0);

  // Gün sonu raporu başlat
  const handleCreateReport = () => {
    if (isDemo) {
      notify.warning(t('demoUsersCannotCreate'));
      return;
    }
    setCreating(true);
    // Demo placeholder. Cashiers close the day via Tagesabschluss, not this list.
    if (createReportTimerRef.current) {
      clearTimeout(createReportTimerRef.current);
    }
    createReportTimerRef.current = setTimeout(() => {
      notify.success(t('reportCreated'));
      setCreating(false);
      createReportTimerRef.current = null;
    }, 1200);
  };

  // Rapor satırı
  const renderReport = ({ item }: { item: DailyReport }) => (
    <View style={styles.reportRow}>
      <Text style={styles.reportDate}>{item.date}</Text>
      <Text style={styles.reportCashier}>{item.cashier}</Text>
      <Text style={styles.reportAmount}>{formatPrice(item.totalAmount)}</Text>
      {item.downloadLinks && (
        <View style={styles.downloadRow}>
          {item.downloadLinks.csv && (
            <TouchableOpacity
              style={styles.downloadBtn}
              onPress={() => {
                notify.info(t('csvDownload'));
              }}>
              <Text style={styles.downloadText}>{t('csv')}</Text>
            </TouchableOpacity>
          )}
          {item.downloadLinks.pdf && (
            <TouchableOpacity
              style={styles.downloadBtn}
              onPress={() => {
                notify.info(t('pdfDownload'));
              }}>
              <Text style={styles.downloadText}>{t('pdf')}</Text>
            </TouchableOpacity>
          )}
          {item.downloadLinks.json && (
            <TouchableOpacity
              style={styles.downloadBtn}
              onPress={() => {
                notify.info(t('jsonDownload'));
              }}>
              <Text style={styles.downloadText}>{t('json')}</Text>
            </TouchableOpacity>
          )}
        </View>
      )}
    </View>
  );

  // Yetki mesajı (canonical role names from backend)
  const role = user?.role ?? '';
  const isCashierLike = role === 'Cashier' || role === 'Waiter';
  const isAdminLike = role === 'SuperAdmin' || role === 'Manager';
  let infoMsg = '';
  if (isDemo) infoMsg = t('demoInfo');
  else if (isCashierLike) infoMsg = t('cashierInfo');
  else if (isAdminLike) infoMsg = t('adminInfo');

  return (
    <View style={styles.container}>
      <Text style={styles.title}>{t('dailyClosingTitle')}</Text>
      <Text style={styles.infoMsg}>{infoMsg}</Text>
      <View style={styles.trendCard}>
        <Text style={styles.trendTitle}>{t('trendTitle')}</Text>
        <View style={styles.trendToggle}>
          {(['daily', 'weekly'] as const).map((mode) => {
            const active = trendMode === mode;
            return (
              <Pressable
                key={mode}
                onPress={() => setTrendMode(mode)}
                style={[styles.trendChip, active && styles.trendChipActive]}
                accessibilityRole="button"
                accessibilityState={{ selected: active }}
                accessibilityLabel={mode === 'daily' ? t('trendDaily') : t('trendWeekly')}>
                <Text style={[styles.trendChipText, active && styles.trendChipTextActive]}>
                  {mode === 'daily' ? t('trendDaily') : t('trendWeekly')}
                </Text>
              </Pressable>
            );
          })}
        </View>
        {trendHasSales ? (
          <PosLineChart points={trendPoints} testID="pos-sales-trend-line" />
        ) : (
          <Text style={styles.trendEmpty}>{t('trendEmpty')}</Text>
        )}
      </View>
      {!isDemo && (
        <TouchableOpacity style={styles.createBtn} onPress={handleCreateReport} disabled={creating}>
          <Text style={styles.createBtnText}>{creating ? t('creating') : t('createBtn')}</Text>
        </TouchableOpacity>
      )}
      <FlatList
        data={reports}
        keyExtractor={(item) => item.id}
        renderItem={renderReport}
        initialNumToRender={12}
        maxToRenderPerBatch={8}
        windowSize={7}
        updateCellsBatchingPeriod={50}
        style={styles.list}
        refreshing={loading}
        onRefresh={() => {}}
        ListEmptyComponent={
          loading ? undefined : <Text style={styles.trendEmpty}>{t('emptyReports')}</Text>
        }
      />
    </View>
  );
};

function createReportsStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: {
      flex: 1,
      backgroundColor: theme.bgPrimary,
      padding: 16,
    },
    title: {
      fontSize: 22,
      fontWeight: 'bold',
      marginBottom: 8,
      textAlign: 'center',
      color: theme.textPrimary,
    },
    infoMsg: {
      color: theme.infoText,
      fontSize: 14,
      marginBottom: 12,
      textAlign: 'center',
    },
    trendCard: {
      backgroundColor: theme.bgSecondary,
      borderRadius: 8,
      padding: 12,
      marginBottom: 16,
    },
    trendTitle: {
      fontSize: 16,
      fontWeight: '700',
      marginBottom: 8,
      color: theme.textPrimary,
    },
    trendToggle: {
      flexDirection: 'row',
      gap: 8,
      marginBottom: 8,
    },
    trendChip: {
      paddingHorizontal: 10,
      paddingVertical: 6,
      borderRadius: 16,
      backgroundColor: theme.bgCard,
    },
    trendChipActive: {
      backgroundColor: theme.accentDark,
    },
    trendChipText: {
      color: theme.textPrimary,
      fontWeight: '600',
      fontSize: 13,
    },
    trendChipTextActive: {
      color: theme.textInverse,
    },
    trendEmpty: {
      color: theme.textSecondary,
      fontSize: 13,
      paddingVertical: 12,
    },
    createBtn: {
      backgroundColor: theme.accentDark,
      padding: 12,
      borderRadius: 8,
      marginBottom: 16,
      alignItems: 'center',
    },
    createBtnText: {
      color: theme.textInverse,
      fontWeight: 'bold',
      fontSize: 16,
    },
    list: {
      marginTop: 8,
    },
    reportRow: {
      flexDirection: 'row',
      alignItems: 'center',
      backgroundColor: theme.bgCard,
      borderRadius: 8,
      padding: 10,
      marginBottom: 8,
    },
    reportDate: {
      flex: 1,
      fontWeight: 'bold',
      fontSize: 15,
      color: theme.textPrimary,
    },
    reportCashier: {
      flex: 1,
      fontSize: 14,
      color: theme.textSecondary,
    },
    reportAmount: {
      flex: 1,
      fontSize: 15,
      color: theme.successText,
      fontWeight: 'bold',
    },
    downloadRow: {
      flexDirection: 'row',
      marginLeft: 8,
    },
    downloadBtn: {
      backgroundColor: theme.bgSecondary,
      borderRadius: 6,
      paddingHorizontal: 8,
      paddingVertical: 4,
      marginLeft: 4,
    },
    downloadText: {
      color: theme.infoText,
      fontWeight: 'bold',
      fontSize: 13,
    },
  });
}

export default ReportsScreen;
