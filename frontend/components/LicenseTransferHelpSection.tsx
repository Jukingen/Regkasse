import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  StyleSheet,
  Text,
  TextInput,
  TouchableOpacity,
  View,
} from 'react-native';

import { API_BASE_URL } from '../config';
import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useLicenseStatus } from '../hooks/useLicenseStatus';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { formatUserDateTime } from '../utils/dateFormatter';

export type LicenseTransferRequestInfoDto = {
  eligible: boolean;
  message: string;
  customerNameMasked: string | null;
  expiryAtUtc: string | null;
  newServerRequiresMachineFingerprint: boolean;
  licenseKeyMasked: string;
};

function formatDeDateTime(iso: string | null | undefined): string {
  if (!iso) return '—';
  return formatUserDateTime(iso, { includeSeconds: true }) || '—';
}

async function fetchTransferRequestInfo(
  licenseKey: string
): Promise<LicenseTransferRequestInfoDto> {
  const base = API_BASE_URL.replace(/\/$/, '');
  const url = `${base}/admin/license/transfer-request/${encodeURIComponent(licenseKey.trim())}`;
  const res = await fetch(url, { method: 'GET', headers: { Accept: 'application/json' } });
  if (res.status === 404) {
    const err = new Error('NOT_FOUND');
    (err as Error & { code?: string }).code = 'NOT_FOUND';
    throw err;
  }
  if (!res.ok) {
    const err = new Error('HTTP');
    (err as Error & { code?: string }).code = 'HTTP';
    throw err;
  }
  return (await res.json()) as LicenseTransferRequestInfoDto;
}

/**
 * Self-service transfer prep: checks server-side eligibility and shows this device's machine hash for support.
 * UI copy is German-first (license namespace).
 */
export function LicenseTransferHelpSection() {
  const { t } = useTranslation('license');
  const { status } = useLicenseStatus();
  const [inputKey, setInputKey] = useState('');
  const [loading, setLoading] = useState(false);
  const [info, setInfo] = useState<LicenseTransferRequestInfoDto | null>(null);
  const [errorKey, setErrorKey] = useState<string | null>(null);

  const machineHash = status?.machineHash?.trim() ?? '';
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createTransferColorStyles(theme), [theme]);
  const styles = useMemo(() => composeTransferStyles(colorStyles), [colorStyles]);

  const onCheck = useCallback(async () => {
    setErrorKey(null);
    setInfo(null);
    const key = inputKey.trim();
    if (!key) {
      setErrorKey('transferErrorKeyRequired');
      return;
    }
    setLoading(true);
    try {
      const dto = await fetchTransferRequestInfo(key);
      setInfo(dto);
    } catch (e) {
      const code =
        typeof e === 'object' && e !== null && 'code' in e
          ? String((e as { code?: string }).code)
          : '';
      if (code === 'NOT_FOUND') setErrorKey('transferErrorNotFound');
      else setErrorKey('transferErrorGeneric');
    } finally {
      setLoading(false);
    }
  }, [inputKey]);

  const detailLines = useMemo(() => {
    if (!info) return null;
    return (
      <View style={styles.detailBlock}>
        <Text style={styles.detailMuted}>
          {t('transferDetailKey')}: {info.licenseKeyMasked}
        </Text>
        {info.customerNameMasked ? (
          <Text style={styles.detailMuted}>
            {t('transferDetailCustomer')}: {info.customerNameMasked}
          </Text>
        ) : null}
        <Text style={styles.detailMuted}>
          {t('transferDetailExpiry')}: {formatDeDateTime(info.expiryAtUtc)}
        </Text>
        <Text style={styles.detailServer}>{info.message}</Text>
      </View>
    );
  }, [info, styles, t]);

  return (
    <View style={styles.wrap}>
      <Text style={styles.intro}>{t('transferSectionIntro')}</Text>
      <TextInput
        style={styles.input}
        value={inputKey}
        onChangeText={setInputKey}
        placeholder={t('transferKeyPlaceholder')}
        placeholderTextColor={theme.textMuted}
        autoCapitalize="characters"
        autoCorrect={false}
      />
      <TouchableOpacity style={styles.button} onPress={() => void onCheck()} disabled={loading}>
        {loading ? (
          <ActivityIndicator color={theme.textInverse} />
        ) : (
          <Text style={styles.buttonText}>{t('transferCheckCta')}</Text>
        )}
      </TouchableOpacity>

      <Text style={styles.machineLabel}>{t('transferMachineLabel')}</Text>
      <Text style={styles.machineValue} selectable>
        {machineHash.length > 0 ? machineHash : t('transferMachineEmpty')}
      </Text>

      {errorKey ? <Text style={styles.errorText}>{t(errorKey)}</Text> : null}

      {info ? (
        <View style={[styles.resultBox, info.eligible ? styles.resultOk : styles.resultWarn]}>
          <Text style={styles.resultTitle}>
            {info.eligible ? t('transferEligibleTitle') : t('transferNotEligibleTitle')}
          </Text>
          {detailLines}
          {info.eligible ? <Text style={styles.nextSteps}>{t('transferNextSteps')}</Text> : null}
        </View>
      ) : null}
    </View>
  );
}

const layoutStyles = StyleSheet.create({
  wrap: { marginTop: SoftSpacing.xs },
  intro: { ...SoftTypography.body, marginBottom: 10, lineHeight: 20 },
  input: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    paddingHorizontal: 12,
    paddingVertical: 10,
    ...SoftTypography.body,
    marginBottom: 10,
    minHeight: SoftPosUi.touchTargetMin,
  },
  button: {
    paddingVertical: 12,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
    marginBottom: SoftSpacing.md,
    minHeight: SoftPosUi.touchTargetMin,
  },
  buttonText: { ...SoftTypography.h3 },
  machineLabel: { ...SoftTypography.label, fontWeight: '600', marginBottom: SoftSpacing.xs },
  machineValue: {
    ...SoftTypography.caption,
    fontFamily: 'monospace',
    marginBottom: SoftSpacing.sm,
  },
  errorText: { ...SoftTypography.bodySmall, marginBottom: SoftSpacing.sm },
  resultBox: { borderRadius: SoftRadius.sm, padding: 12, borderWidth: 1 },
  resultTitle: { ...SoftTypography.body, fontWeight: '700', marginBottom: SoftSpacing.sm },
  detailBlock: { gap: SoftSpacing.xs },
  detailMuted: { ...SoftTypography.bodySmall },
  detailServer: { ...SoftTypography.caption, marginTop: 6, fontStyle: 'italic' },
  nextSteps: { ...SoftTypography.body, marginTop: 10, lineHeight: 20 },
});

function createTransferColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    intro: { color: theme.textSecondary },
    input: { borderColor: theme.border, backgroundColor: theme.bgCard, color: theme.textPrimary },
    button: { backgroundColor: theme.accentDark },
    buttonText: { color: theme.textInverse },
    machineLabel: { color: theme.textPrimary },
    machineValue: { color: theme.textPrimary },
    errorText: { color: theme.errorText },
    resultOk: { backgroundColor: theme.successBg, borderColor: theme.successText },
    resultWarn: { backgroundColor: theme.warningBg, borderColor: theme.warningText },
    resultTitle: { color: theme.textPrimary },
    detailMuted: { color: theme.textSecondary },
    detailServer: { color: theme.textMuted },
    nextSteps: { color: theme.successText },
  });
}

type TransferColorStyles = ReturnType<typeof createTransferColorStyles>;

function composeTransferStyles(colorStyles: TransferColorStyles) {
  return {
    wrap: layoutStyles.wrap,
    intro: [layoutStyles.intro, colorStyles.intro],
    input: [layoutStyles.input, colorStyles.input],
    button: [layoutStyles.button, colorStyles.button],
    buttonText: [layoutStyles.buttonText, colorStyles.buttonText],
    machineLabel: [layoutStyles.machineLabel, colorStyles.machineLabel],
    machineValue: [layoutStyles.machineValue, colorStyles.machineValue],
    errorText: [layoutStyles.errorText, colorStyles.errorText],
    resultBox: layoutStyles.resultBox,
    resultOk: colorStyles.resultOk,
    resultWarn: colorStyles.resultWarn,
    resultTitle: [layoutStyles.resultTitle, colorStyles.resultTitle],
    detailBlock: layoutStyles.detailBlock,
    detailMuted: [layoutStyles.detailMuted, colorStyles.detailMuted],
    detailServer: [layoutStyles.detailServer, colorStyles.detailServer],
    nextSteps: [layoutStyles.nextSteps, colorStyles.nextSteps],
  };
}
