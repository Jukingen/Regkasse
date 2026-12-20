import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  Platform,
  StyleSheet,
  Text,
  TouchableOpacity,
  View } from 'react-native';

import {
  AppUpdateError,
  checkForAppUpdate,
  downloadApk,
  launchApkInstaller,
  type AppUpdateCheckResult } from '../services/appUpdate/appUpdateService';
import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { notifyMessage, useNotify } from '../contexts/NotificationContext';

/**
 * Kasa-app güncelleme denetleyicisi (Settings ▸ "App-Aktualisierung" bölümü).
 *
 * Akış (yalnız Android):
 *  1) "Auf Updates prüfen" → backend `GET /api/app/version` çağrılır,
 *  2) Yeni sürüm varsa "Jetzt herunterladen" butonu görünür → APK arka planda indirilir,
 *  3) İndirme bitince sistem yükleyici diyaloğu açılır (kullanıcı "Installieren"e dokunur).
 */
type Phase = 'idle' | 'checking' | 'downloading' | 'ready_to_install' | 'error';

export const AppUpdateChecker: React.FC = () => {
  const notify = useNotify();
  const { t } = useTranslation(['settings', 'common']);
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createUpdateColorStyles(theme), [theme]);
  const styles = useMemo(() => composeUpdateStyles(colorStyles), [colorStyles]);
  const [phase, setPhase] = useState<Phase>('idle');
  const [result, setResult] = useState<AppUpdateCheckResult | null>(null);
  const [downloadedFileUri, setDownloadedFileUri] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const isAndroid = Platform.OS === 'android';
  const tx = (key: string, fallback: string, opts?: Record<string, unknown>) =>
    t(`settings:appUpdate.${key}`, { defaultValue: fallback, ...(opts ?? {}) });

  const runCheck = useCallback(async () => {
    setPhase('checking');
    setErrorMessage(null);
    setDownloadedFileUri(null);
    try {
      const res = await checkForAppUpdate();
      setResult(res);
      setPhase('idle');
    } catch (err) {
      setErrorMessage(err instanceof Error ? err.message : String(err));
      setResult(null);
      setPhase('error');
    }
  }, []);

  const runDownload = useCallback(async () => {
    if (!result?.remote.downloadUrl) return;
    setPhase('downloading');
    setErrorMessage(null);
    try {
      const fileName = `regkasse-${result.remote.latestVersionName || result.remote.latestVersionCode}.apk`;
      const uri = await downloadApk(result.remote.downloadUrl, fileName);
      setDownloadedFileUri(uri);
      setPhase('ready_to_install');
    } catch (err) {
      const message =
        err instanceof AppUpdateError
          ? err.message
          : err instanceof Error
            ? err.message
            : String(err);
      setErrorMessage(message);
      setPhase('error');
    }
  }, [result]);

  const runInstall = useCallback(async () => {
    if (!downloadedFileUri) return;
    try {
      await launchApkInstaller(downloadedFileUri);
    } catch (err) {
      const message =
        err instanceof AppUpdateError
          ? err.message
          : err instanceof Error
            ? err.message
            : String(err);
      notify.error(notifyMessage(tx('installFailedTitle', 'Installation fehlgeschlagen'), message));
    }
  }, [downloadedFileUri, tx]);

  if (!isAndroid) {
    return (
      <View>
        <Text style={styles.description}>
          {tx('androidOnly', 'In-App-Updates sind nur auf Android-Geräten verfügbar.')}
        </Text>
      </View>
    );
  }

  return (
    <View>
      <Text style={styles.description}>
        {tx(
          'description',
          'Prüft, ob eine neuere Version der Regkasse POS App verfügbar ist, lädt die APK herunter und öffnet die Installation.'
        )}
      </Text>

      {result ? (
        <View style={styles.statusBox}>
          <Text style={styles.statusLine}>
            {tx('currentVersion', 'Installierte Version')}:{' '}
            <Text style={styles.statusValue}>
              {result.currentVersionName} (Build {result.currentVersionCode})
            </Text>
          </Text>
          <Text style={styles.statusLine}>
            {tx('latestVersion', 'Aktuellste Version')}:{' '}
            <Text style={styles.statusValue}>
              {result.remote.latestVersionName || '—'} (Build {result.remote.latestVersionCode})
            </Text>
          </Text>
          {result.blocked ? (
            <Text style={styles.blocked}>
              {tx(
                'blocked',
                'Diese Version wird nicht mehr unterstützt. Bitte aktualisieren Sie die App, bevor Sie sie weiter verwenden.'
              )}
            </Text>
          ) : result.mandatory ? (
            <Text style={styles.mandatory}>
              {tx('mandatory', 'Diese Aktualisierung wird vom Anbieter dringend empfohlen.')}
            </Text>
          ) : result.hasUpdate ? (
            <Text style={styles.updateAvailable}>
              {tx('available', 'Eine neuere Version ist verfügbar.')}
            </Text>
          ) : (
            <Text style={styles.upToDate}>
              {tx('upToDate', 'Sie verwenden die neueste Version.')}
            </Text>
          )}
        </View>
      ) : null}

      {errorMessage ? (
        <Text style={styles.errorText}>
          {tx('error', 'Fehler')}: {errorMessage}
        </Text>
      ) : null}

      {phase === 'checking' || phase === 'downloading' ? (
        <View style={styles.spinnerRow}>
          <ActivityIndicator color={theme.focusRing} />
          <Text style={styles.spinnerText}>
            {phase === 'checking'
              ? tx('checking', 'Wird geprüft …')
              : tx('downloading', 'APK wird heruntergeladen …')}
          </Text>
        </View>
      ) : null}

      <View style={styles.actionsRow}>
        <TouchableOpacity
          style={[styles.button, phase === 'checking' && styles.buttonDisabled]}
          disabled={phase === 'checking' || phase === 'downloading'}
          onPress={runCheck}>
          <Text style={styles.buttonText}>{tx('check', 'Auf Updates prüfen')}</Text>
        </TouchableOpacity>

        {result?.hasUpdate && result.remote.downloadUrl && phase !== 'ready_to_install' ? (
          <TouchableOpacity
            style={[
              styles.button,
              styles.buttonPrimary,
              phase === 'downloading' && styles.buttonDisabled,
            ]}
            disabled={phase === 'downloading'}
            onPress={runDownload}>
            <Text style={[styles.buttonText, styles.buttonTextPrimary]}>
              {tx('download', 'Jetzt herunterladen')}
            </Text>
          </TouchableOpacity>
        ) : null}

        {phase === 'ready_to_install' && downloadedFileUri ? (
          <TouchableOpacity style={[styles.button, styles.buttonPrimary]} onPress={runInstall}>
            <Text style={[styles.buttonText, styles.buttonTextPrimary]}>
              {tx('install', 'Installation starten')}
            </Text>
          </TouchableOpacity>
        ) : null}
      </View>

      <Text style={styles.note}>
        {tx(
          'unknownSourcesNote',
          'Hinweis: Auf dem Tablet muss „Installation aus unbekannten Quellen" für die Datei-/Share-App erlaubt sein.'
        )}
      </Text>
    </View>
  );
};

const layoutStyles = StyleSheet.create({
  description: { ...SoftTypography.body, lineHeight: 20 },
  statusBox: { marginTop: 12, padding: 12, borderRadius: SoftRadius.sm },
  statusLine: { ...SoftTypography.bodySmall, marginTop: 2 },
  statusValue: { fontWeight: '600' },
  upToDate: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.sm, fontWeight: '600' },
  updateAvailable: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.sm, fontWeight: '600' },
  mandatory: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.sm, fontWeight: '600' },
  blocked: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.sm, fontWeight: '700' },
  errorText: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.sm },
  spinnerRow: { flexDirection: 'row', alignItems: 'center', marginTop: 12 },
  spinnerText: { ...SoftTypography.bodySmall, marginLeft: SoftSpacing.sm },
  actionsRow: { flexDirection: 'row', flexWrap: 'wrap', gap: 10, marginTop: 12 },
  button: {
    paddingVertical: 12,
    paddingHorizontal: SoftSpacing.md,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
    flexGrow: 1,
    minWidth: 160,
    minHeight: SoftPosUi.touchTargetMin },
  buttonDisabled: { opacity: 0.5 },
  buttonText: { ...SoftTypography.body, fontWeight: '600' },
  note: { ...SoftTypography.caption, marginTop: 12, lineHeight: 16 } });

function createUpdateColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    description: { color: theme.textSecondary },
    statusBox: { backgroundColor: theme.bgSecondary },
    statusLine: { color: theme.textSecondary },
    statusValue: { color: theme.textPrimary },
    upToDate: { color: theme.successText },
    updateAvailable: { color: theme.infoText },
    mandatory: { color: theme.warningText },
    blocked: { color: theme.errorText },
    errorText: { color: theme.errorText },
    spinnerText: { color: theme.textSecondary },
    button: { backgroundColor: theme.bgSecondary },
    buttonPrimary: { backgroundColor: theme.accentDark },
    buttonText: { color: theme.textPrimary },
    buttonTextPrimary: { color: theme.textInverse },
    note: { color: theme.textMuted } });
}

type UpdateColorStyles = ReturnType<typeof createUpdateColorStyles>;

function composeUpdateStyles(colorStyles: UpdateColorStyles) {
  return {
    description: [layoutStyles.description, colorStyles.description],
    statusBox: [layoutStyles.statusBox, colorStyles.statusBox],
    statusLine: [layoutStyles.statusLine, colorStyles.statusLine],
    statusValue: [layoutStyles.statusValue, colorStyles.statusValue],
    upToDate: [layoutStyles.upToDate, colorStyles.upToDate],
    updateAvailable: [layoutStyles.updateAvailable, colorStyles.updateAvailable],
    mandatory: [layoutStyles.mandatory, colorStyles.mandatory],
    blocked: [layoutStyles.blocked, colorStyles.blocked],
    errorText: [layoutStyles.errorText, colorStyles.errorText],
    spinnerRow: layoutStyles.spinnerRow,
    spinnerText: [layoutStyles.spinnerText, colorStyles.spinnerText],
    actionsRow: layoutStyles.actionsRow,
    button: [layoutStyles.button, colorStyles.button],
    buttonPrimary: colorStyles.buttonPrimary,
    buttonDisabled: layoutStyles.buttonDisabled,
    buttonText: [layoutStyles.buttonText, colorStyles.buttonText],
    buttonTextPrimary: colorStyles.buttonTextPrimary,
    note: [layoutStyles.note, colorStyles.note] };
}
