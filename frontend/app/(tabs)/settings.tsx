import { useRouter } from 'expo-router';
import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  KeyboardAvoidingView,
  Platform,
  ScrollView,
  StyleSheet,
  Text,
  TouchableOpacity,
  View,
} from 'react-native';

import { AppUpdateChecker } from '../../components/AppUpdateChecker';
import { CashRegisterSelector } from '../../components/CashRegisterSelector';
// Tagesabschluss UI lives in ShiftManager → DailyClosingModal → dailyClosingService
// (POST /api/pos/shift/daily-closing; requires daily-closing.execute).
import LanguageSelector from '../../components/LanguageSelector';
import ThemeSelector from '../../components/ThemeSelector';
import { LicenseStatusIndicator } from '../../components/LicenseStatusIndicator';
import { LicenseTransferHelpSection } from '../../components/LicenseTransferHelpSection';
import { ShiftManager } from '../../components/ShiftManager';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../../constants/SoftTheme';
import { useAuth } from '../../contexts/AuthContext';
import { notifyMessage, useNotify } from '../../contexts/NotificationContext';
import { useSoftTheme } from '../../hooks/useSoftTheme';
/** Settings sync uses OfflineOrderManager only (legacy offlineOrderQueue removed). */
import { useOfflineOrderManager } from '../../hooks/useOfflineOrderManager';
import { usePosRegisterSelection } from '../../hooks/usePosRegisterSelection';
import { useTimeSyncStatus } from '../../hooks/useTimeSyncStatus';
import { usePosPermissions } from '../../hooks/usePosPermissions';
import { formatUserDateTime } from '../../utils/dateFormatter';
import { isPosTabletWidth } from '../../utils/posResponsiveLayout';
import { usePosWindowWidth } from '../../utils/posWindowWidth';

function formatDeDateTime(iso: string | null | undefined): string {
  if (!iso) return '—';
  const formatted = formatUserDateTime(iso, { includeSeconds: true });
  return formatted || '—';
}

export default function SettingsScreen() {
  const router = useRouter();
  const { t } = useTranslation(['settings', 'auth', 'common', 'license']);
  const { logout } = useAuth();
  const notify = useNotify();
  const { status, loading, error, refetch } = useTimeSyncStatus();
  const { effectiveRegisterId } = usePosRegisterSelection();
  const { canCreateSonderbeleg } = usePosPermissions();
  const { status: offlineStatus, syncNow } = useOfflineOrderManager();
  const [isSyncing, setIsSyncing] = useState(false);
  const theme = useSoftTheme();
  const windowWidth = usePosWindowWidth();
  const tabletColumns = isPosTabletWidth(windowWidth);
  const colorStyles = useMemo(() => createSettingsColorStyles(theme), [theme]);
  const styles = useMemo(() => composeSettingsStyles(colorStyles), [colorStyles]);

  const pendingCount = offlineStatus?.pendingCount ?? 0;
  const syncBusy = isSyncing || Boolean(offlineStatus?.isSyncing);

  const openReceiptList = useCallback(() => {
    if (!effectiveRegisterId) {
      notify.warning(
        notifyMessage(
          t('settings:paymentHistory.noRegisterTitle'),
          t('settings:paymentHistory.noRegisterMessage')
        )
      );
      return;
    }
    router.push('/(tabs)/receipt-list' as const);
  }, [effectiveRegisterId, notify, router, t]);

  const openFiskalyOps = useCallback(() => {
    if (!effectiveRegisterId) {
      notify.warning(
        notifyMessage(
          t('settings:paymentHistory.noRegisterTitle'),
          t('settings:paymentHistory.noRegisterMessage')
        )
      );
      return;
    }
    router.push('/(tabs)/fiskaly-operations' as const);
  }, [effectiveRegisterId, notify, router, t]);

  const openPaymentHistory = useCallback(() => {
    if (!effectiveRegisterId) {
      notify.warning(
        notifyMessage(
          t('settings:paymentHistory.noRegisterTitle'),
          t('settings:paymentHistory.noRegisterMessage')
        )
      );
      return;
    }
    router.push('/(screens)/PaymentHistoryScreen' as const);
  }, [effectiveRegisterId, notify, router, t]);

  const handleOfflineSync = useCallback(async () => {
    if (syncBusy) return;
    if (offlineStatus?.isOnline === false) {
      notify.warning(
        notifyMessage(t('settings:offlineSync.alertTitle'), t('settings:offlineSync.alertOffline'))
      );
      return;
    }
    setIsSyncing(true);
    try {
      const result = await syncNow();
      if (result.errors > 0 && result.synced === 0) {
        notify.error(
          notifyMessage(t('settings:offlineSync.alertTitle'), t('settings:offlineSync.alertFailed'))
        );
        return;
      }
      if (result.errors > 0) {
        notify.warning(
          notifyMessage(
            t('settings:offlineSync.alertTitle'),
            t('settings:offlineSync.alertPartial', {
              synced: result.synced,
              errors: result.errors,
            })
          )
        );
        return;
      }
      notify.success(
        notifyMessage(
          t('settings:offlineSync.alertTitle'),
          result.synced === 1
            ? t('settings:offlineSync.alertSuccessOne')
            : t('settings:offlineSync.alertSuccess', { synced: result.synced })
        )
      );
    } catch {
      notify.error(
        notifyMessage(t('settings:offlineSync.alertTitle'), t('settings:offlineSync.alertFailed'))
      );
    } finally {
      setIsSyncing(false);
    }
  }, [notify, offlineStatus?.isOnline, syncBusy, syncNow, t]);

  // CRITICAL FIX: Translation değerlerini useMemo ile cache'le
  const translations = useMemo(
    () => ({
      settings: t('settings:title'),
      otherSettings: t('settings:other_settings'),
      comingSoon: t('settings:coming_soon'),
      logout: t('auth:logout'),
      offlineQueueTitle: t('settings:offlineQueue.title'),
      offlineQueueDescription: t('settings:offlineQueue.description'),
      offlineQueueOpen: t('settings:offlineQueue.open'),
      offlineSyncTitle: t('settings:offlineSync.title'),
      offlineSyncDescription:
        pendingCount === 0
          ? t('settings:offlineSync.allSynced')
          : pendingCount === 1
            ? t('settings:offlineSync.pendingOne')
            : t('settings:offlineSync.pending', { count: pendingCount }),
      offlineSyncButton: syncBusy
        ? t('settings:offlineSync.syncing')
        : t('settings:offlineSync.syncNow'),
      paymentHistoryTitle: t('settings:paymentHistory.title'),
      paymentHistoryDescription: t('settings:paymentHistory.description'),
      paymentHistoryOpen: t('settings:paymentHistory.open'),
      receiptListTitle: t('settings:receiptList.title'),
      receiptListDescription: t('settings:receiptList.description'),
      receiptListOpen: t('settings:receiptList.open'),
      fiskalyOpsTitle: t('settings:fiskalyOps.title'),
      fiskalyOpsDescription: t('settings:fiskalyOps.description'),
      fiskalyOpsOpen: t('settings:fiskalyOps.open'),
      licenseHeading: t('license:settingsSectionTitle'),
      licenseTransferHeading: t('license:transferSectionTitle'),
      adminMenuTitle: t('settings:adminMenu.title'),
      adminMenuDescription: t('settings:adminMenu.description'),
      adminMenuOpen: t('settings:adminMenu.open'),
      ntpTitle: t('settings:ntp.title'),
      ntpLastSync: t('settings:ntp.lastSync', { time: formatDeDateTime(status?.lastSyncAt) }),
      ntpOffset:
        typeof status?.offsetSeconds === 'number' && Number.isFinite(status.offsetSeconds)
          ? t('settings:ntp.offset', {
              seconds: Math.round(status.offsetSeconds * 10) / 10,
              level: status.warningLevel ?? '—',
            })
          : null,
      ntpLoadError: t('settings:ntp.loadError'),
      ntpRefresh: t('settings:ntp.refresh'),
    }),
    [t, status?.lastSyncAt, status?.offsetSeconds, status?.warningLevel, pendingCount, syncBusy]
  );

  return (
    <KeyboardAvoidingView
      style={styles.container}
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}
      testID="pos-settings-keyboard">
    <ScrollView style={styles.container} keyboardShouldPersistTaps="handled">
      <View style={styles.header}>
        <Text style={styles.title}>{translations.settings}</Text>
      </View>

      <View
        style={[styles.sectionGrid, tabletColumns && styles.sectionGridTablet]}
        testID={tabletColumns ? 'pos-settings-two-column' : 'pos-settings-one-column'}>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <LanguageSelector />
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <ThemeSelector />
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <CashRegisterSelector />
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <ShiftManager />
      </View>

      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.licenseHeading}</Text>
        <LicenseStatusIndicator badgeAlignSelf="stretch" expandedTouchTarget />
        <TouchableOpacity
          style={styles.licenseActivateLink}
          onPress={() => {
            router.push('/(screens)/license-activate');
          }}
          accessibilityRole="button"
          accessibilityLabel={t('license:settingsOpenActivation')}>
          <Text style={styles.licenseActivateLinkText}>{t('license:settingsOpenActivation')}</Text>
        </TouchableOpacity>
      </View>

      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.licenseTransferHeading}</Text>
        <LicenseTransferHelpSection />
      </View>

      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.adminMenuTitle}</Text>
        <Text style={styles.description}>{translations.adminMenuDescription}</Text>
        <TouchableOpacity
          style={styles.queueLinkButton}
          onPress={() => {
            router.push('/(tabs)/admin-menu' as const);
          }}>
          <Text style={styles.queueLinkText}>{translations.adminMenuOpen}</Text>
        </TouchableOpacity>
      </View>

      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.ntpTitle}</Text>
        <Text style={styles.description}>{translations.ntpLastSync}</Text>
        {translations.ntpOffset ? (
          <Text style={styles.descriptionMuted}>{translations.ntpOffset}</Text>
        ) : null}
        {loading ? (
          <ActivityIndicator style={{ marginTop: SoftSpacing.sm }} color={theme.focusRing} />
        ) : error ? (
          <Text style={styles.syncError}>{translations.ntpLoadError}</Text>
        ) : null}
        <TouchableOpacity
          style={styles.queueLinkButton}
          onPress={() => {
            refetch().catch(() => undefined);
          }}>
          <Text style={styles.queueLinkText}>{translations.ntpRefresh}</Text>
        </TouchableOpacity>
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.paymentHistoryTitle}</Text>
        <Text style={styles.description}>{translations.paymentHistoryDescription}</Text>
        <TouchableOpacity style={styles.queueLinkButton} onPress={openPaymentHistory}>
          <Text style={styles.queueLinkText}>{translations.paymentHistoryOpen}</Text>
        </TouchableOpacity>
        {!effectiveRegisterId ? (
          <Text style={styles.descriptionMuted}>{t('settings:paymentHistory.noRegisterHint')}</Text>
        ) : null}
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.receiptListTitle}</Text>
        <Text style={styles.description}>{translations.receiptListDescription}</Text>
        <TouchableOpacity style={styles.queueLinkButton} onPress={openReceiptList}>
          <Text style={styles.queueLinkText}>{translations.receiptListOpen}</Text>
        </TouchableOpacity>
        {!effectiveRegisterId ? (
          <Text style={styles.descriptionMuted}>{t('settings:paymentHistory.noRegisterHint')}</Text>
        ) : null}
      </View>
      {canCreateSonderbeleg ? (
        <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
          <Text style={styles.sectionTitle}>{translations.fiskalyOpsTitle}</Text>
          <Text style={styles.description}>{translations.fiskalyOpsDescription}</Text>
          <TouchableOpacity style={styles.queueLinkButton} onPress={openFiskalyOps}>
            <Text style={styles.queueLinkText}>{translations.fiskalyOpsOpen}</Text>
          </TouchableOpacity>
        </View>
      ) : null}
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.offlineSyncTitle}</Text>
        <Text style={styles.description}>{translations.offlineSyncDescription}</Text>
        <TouchableOpacity
          style={[styles.queueLinkButton, syncBusy && styles.queueLinkButtonDisabled]}
          onPress={() => {
            void handleOfflineSync();
          }}
          disabled={syncBusy}
          accessibilityRole="button"
          accessibilityLabel={translations.offlineSyncButton}>
          <Text style={styles.queueLinkText}>{translations.offlineSyncButton}</Text>
        </TouchableOpacity>
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.offlineQueueTitle}</Text>
        <Text style={styles.description}>{translations.offlineQueueDescription}</Text>
        <TouchableOpacity
          style={styles.queueLinkButton}
          onPress={() => {
            router.push('/(screens)/offline-queue');
          }}>
          <Text style={styles.queueLinkText}>{translations.offlineQueueOpen}</Text>
        </TouchableOpacity>
      </View>
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>
          {t('settings:appUpdate.title', { defaultValue: 'App-Aktualisierung' })}
        </Text>
        <AppUpdateChecker />
      </View>

      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <Text style={styles.sectionTitle}>{translations.otherSettings}</Text>
        <Text style={styles.description}>{translations.comingSoon}</Text>
      </View>
      {/* Çıkış Yap Butonu */}
      <View style={[styles.section, tabletColumns && styles.sectionTablet]}>
        <TouchableOpacity style={styles.logoutButton} onPress={logout}>
          <Text style={styles.logoutButtonText}>{translations.logout}</Text>
        </TouchableOpacity>
      </View>
      </View>
    </ScrollView>
    </KeyboardAvoidingView>
  );
}

const layoutStyles = StyleSheet.create({
  container: { flex: 1 },
  sectionGrid: {
    flexDirection: 'column',
  },
  sectionGridTablet: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    justifyContent: 'space-between',
    paddingHorizontal: SoftSpacing.md,
  },
  sectionTablet: {
    width: '48%',
    marginHorizontal: 0,
  },
  header: {
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
  },
  title: { ...SoftTypography.h1 },
  section: {
    marginTop: SoftSpacing.lg,
    marginHorizontal: SoftSpacing.lg,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.lg,
    ...SoftShadows.sm,
  },
  sectionTitle: {
    ...SoftTypography.h2,
    marginBottom: 10,
  },
  description: {
    ...SoftTypography.body,
    lineHeight: 20,
  },
  descriptionMuted: {
    ...SoftTypography.bodySmall,
    marginTop: 6,
    lineHeight: 18,
  },
  syncError: {
    ...SoftTypography.body,
    marginTop: SoftSpacing.sm,
  },
  queueLinkButton: {
    paddingVertical: 12,
    paddingHorizontal: SoftSpacing.md,
    borderRadius: SoftRadius.sm,
    marginTop: 12,
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center',
  },
  queueLinkButtonDisabled: { opacity: 0.5 },
  queueLinkText: { ...SoftTypography.h3 },
  licenseActivateLink: {
    marginTop: 12,
    paddingVertical: 10,
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
  },
  licenseActivateLinkText: { ...SoftTypography.h3 },
  logoutButton: {
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    alignItems: 'center',
    justifyContent: 'center',
    marginTop: SoftSpacing.lg,
    minHeight: SoftPosUi.touchTargetComfortable,
  },
  logoutButtonText: { ...SoftTypography.h2 },
});

function createSettingsColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { backgroundColor: theme.bgCard, borderBottomColor: theme.border },
    title: { color: theme.textPrimary },
    section: { backgroundColor: theme.bgCard },
    sectionTitle: { color: theme.textPrimary },
    description: { color: theme.textSecondary },
    descriptionMuted: { color: theme.textMuted },
    syncError: { color: theme.errorText },
    queueLinkButton: { backgroundColor: theme.accentDark },
    queueLinkText: { color: theme.textInverse },
    licenseActivateLinkText: { color: theme.infoText },
    logoutButton: { backgroundColor: theme.errorBg, borderColor: theme.errorText },
    logoutButtonText: { color: theme.errorText },
  });
}

type SettingsColorStyles = ReturnType<typeof createSettingsColorStyles>;

function composeSettingsStyles(colorStyles: SettingsColorStyles) {
  return {
    container: [layoutStyles.container, colorStyles.container],
    header: [layoutStyles.header, colorStyles.header],
    title: [layoutStyles.title, colorStyles.title],
    sectionGrid: layoutStyles.sectionGrid,
    sectionGridTablet: layoutStyles.sectionGridTablet,
    sectionTablet: layoutStyles.sectionTablet,
    section: [layoutStyles.section, colorStyles.section],
    sectionTitle: [layoutStyles.sectionTitle, colorStyles.sectionTitle],
    description: [layoutStyles.description, colorStyles.description],
    descriptionMuted: [layoutStyles.descriptionMuted, colorStyles.descriptionMuted],
    syncError: [layoutStyles.syncError, colorStyles.syncError],
    queueLinkButton: [layoutStyles.queueLinkButton, colorStyles.queueLinkButton],
    queueLinkButtonDisabled: layoutStyles.queueLinkButtonDisabled,
    queueLinkText: [layoutStyles.queueLinkText, colorStyles.queueLinkText],
    licenseActivateLink: layoutStyles.licenseActivateLink,
    licenseActivateLinkText: [
      layoutStyles.licenseActivateLinkText,
      colorStyles.licenseActivateLinkText,
    ],
    logoutButton: [layoutStyles.logoutButton, colorStyles.logoutButton],
    logoutButtonText: [layoutStyles.logoutButtonText, colorStyles.logoutButtonText],
  };
}
