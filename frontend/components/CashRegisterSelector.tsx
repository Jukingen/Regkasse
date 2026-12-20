import React, { useCallback, useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, Text, View } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette } from '../constants/SoftTheme';
import { usePosRegisterSelection } from '../hooks/usePosRegisterSelection';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { isValidPosCashRegisterId } from '../utils/posCashRegister';
import { notifyMessage, useNotify } from '../contexts/NotificationContext';

function formatRegisterLabel(registerNumber: string, location?: string): string {
  const num = registerNumber.trim() || '—';
  const loc = location?.trim();
  return loc ? `${num} – ${loc}` : num;
}

/** POS settings: pick and persist cash register assignment (German UI). */
export function CashRegisterSelector() {
  const notify = useNotify();
  const { t } = useTranslation(['settings']);
  const {
    effectiveRegisterId,
    registers,
    registersLoading,
    registersListFailure,
    isLoading,
    savingRegisterId,
    settingsLoadFailed,
    selectRegister,
    reloadSettings,
    reloadRegisters,
    refreshReadiness } = usePosRegisterSelection();
  const theme = useSoftTheme();
  const colorStyles = useMemo(() => createRegisterColorStyles(theme), [theme]);
  const styles = useMemo(() => composeRegisterStyles(colorStyles), [colorStyles]);

  const handleSelect = useCallback(
    async (registerId: string) => {
      const ok = await selectRegister(registerId);
      if (ok) {
        notify.success(notifyMessage(t('settings:registerAssignment.savedTitle'), t('settings:registerAssignment.savedMessage')));
        return;
      }
      notify.error(notifyMessage(t('settings:registerAssignment.saveErrorTitle'), t('settings:registerAssignment.saveErrorMessage')));
    },
    [selectRegister, t]
  );

  if (isLoading) {
    return (
      <View style={styles.container}>
        <Text style={styles.sectionTitle}>{t('settings:cashRegister.sectionTitle')}</Text>
        <WaveLoader size={28} color={theme.focusRing} style={{ marginVertical: 12 }} />
      </View>
    );
  }

  const selectedRow = registers.find((r) => r.id === effectiveRegisterId);
  const selectedLabel = selectedRow
    ? formatRegisterLabel(selectedRow.registerNumber, selectedRow.location)
    : isValidPosCashRegisterId(effectiveRegisterId)
      ? effectiveRegisterId!.slice(0, 8)
      : null;

  return (
    <View style={styles.container}>
      <Text style={styles.sectionTitle}>{t('settings:cashRegister.sectionTitle')}</Text>
      <Text style={styles.intro}>{t('settings:registerAssignment.intro')}</Text>

      {selectedLabel ? (
        <Text style={styles.assigned}>
          {t('settings:registerAssignment.assignedPrefix')}{' '}
          <Text style={styles.assignedStrong}>{selectedLabel}</Text>
        </Text>
      ) : null}

      {settingsLoadFailed ? (
        <Pressable onPress={() => void reloadSettings()} style={styles.linkButton}>
          <Text style={styles.linkText}>{t('settings:registerAssignment.retry')}</Text>
        </Pressable>
      ) : null}

      {registersLoading ? (
        <WaveLoader size={28} color={theme.focusRing} style={{ marginVertical: SoftSpacing.sm }} />
      ) : null}

      {!registersLoading && registers.length > 0 ? (
        <View style={styles.optionList}>
          {registers.map((register) => {
            const selected = register.id === effectiveRegisterId;
            const inUse = register.isSelectable === false;
            const disabled = Boolean(savingRegisterId) || inUse;
            const inUseLabel = register.statusText?.trim() || t('settings:registerSelect.inUse');
            if (inUse) {
              return (
                <View
                  key={register.id}
                  style={[styles.optionRow, styles.optionRowDisabled]}
                  accessibilityRole="text"
                  accessibilityLabel={inUseLabel}
                  accessibilityHint={t('settings:registerSelect.inUseHint')}>
                  <Text style={styles.optionTextMuted}>
                    {formatRegisterLabel(register.registerNumber, register.location)}
                  </Text>
                  <Text style={styles.optionHint}>{inUseLabel}</Text>
                  <Text style={styles.optionHint}>{t('settings:registerSelect.inUseHint')}</Text>
                </View>
              );
            }
            return (
              <Pressable
                key={register.id}
                disabled={disabled}
                onPress={() => void handleSelect(register.id)}
                style={[
                  styles.optionRow,
                  selected && styles.optionRowSelected,
                  disabled && styles.optionRowDisabled,
                ]}
                accessibilityRole="button"
                accessibilityState={{ selected }}>
                <Text style={[styles.optionText, selected && styles.optionTextSelected]}>
                  {formatRegisterLabel(register.registerNumber, register.location)}
                </Text>
              </Pressable>
            );
          })}
        </View>
      ) : null}

      {!registersLoading &&
      registers.length === 0 &&
      !isValidPosCashRegisterId(effectiveRegisterId) ? (
        <Text style={styles.empty}>{t('settings:cashRegister.noRegistersAvailable')}</Text>
      ) : null}

      {registersListFailure ? (
        <Pressable onPress={reloadRegisters} style={styles.linkButton}>
          <Text style={styles.linkText}>{t('settings:registerAssignment.reloadList')}</Text>
        </Pressable>
      ) : null}

      {!isValidPosCashRegisterId(effectiveRegisterId) ? (
        <Pressable onPress={refreshReadiness} style={styles.linkButton}>
          <Text style={styles.linkText}>{t('settings:registerAssignment.retryReadiness')}</Text>
        </Pressable>
      ) : null}
    </View>
  );
}

const layoutStyles = StyleSheet.create({
  container: { marginTop: SoftSpacing.xs },
  sectionTitle: { ...SoftTypography.h2, marginBottom: SoftSpacing.sm },
  intro: { ...SoftTypography.body, lineHeight: 20, marginBottom: 10 },
  assigned: { ...SoftTypography.body, marginBottom: 10 },
  assignedStrong: { fontWeight: '700' },
  optionList: { gap: SoftSpacing.sm, marginTop: SoftSpacing.xs },
  optionRow: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    paddingVertical: 12,
    paddingHorizontal: 14,
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center' },
  optionRowDisabled: { opacity: 0.55 },
  optionText: { ...SoftTypography.body, fontWeight: '500' },
  optionTextSelected: { fontWeight: '700' },
  optionTextMuted: { ...SoftTypography.body, fontWeight: '500' },
  optionHint: { ...SoftTypography.caption, marginTop: SoftSpacing.xs },
  empty: { ...SoftTypography.body, marginTop: SoftSpacing.sm, fontStyle: 'italic' },
  linkButton: {
    marginTop: 10,
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center' },
  linkText: { ...SoftTypography.label, fontWeight: '600' } });

function createRegisterColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    sectionTitle: { color: theme.textPrimary },
    intro: { color: theme.textSecondary },
    assigned: { color: theme.infoText },
    optionRow: { borderColor: theme.border, backgroundColor: theme.bgCard },
    optionRowSelected: { borderColor: theme.infoText, backgroundColor: theme.infoBg },
    optionText: { color: theme.textPrimary },
    optionTextSelected: { color: theme.infoText },
    optionTextMuted: { color: theme.textMuted },
    optionHint: { color: theme.textSecondary },
    empty: { color: theme.textMuted },
    linkText: { color: theme.infoText } });
}

type RegisterColorStyles = ReturnType<typeof createRegisterColorStyles>;

function composeRegisterStyles(colorStyles: RegisterColorStyles) {
  return {
    container: layoutStyles.container,
    sectionTitle: [layoutStyles.sectionTitle, colorStyles.sectionTitle],
    intro: [layoutStyles.intro, colorStyles.intro],
    assigned: [layoutStyles.assigned, colorStyles.assigned],
    assignedStrong: layoutStyles.assignedStrong,
    optionList: layoutStyles.optionList,
    optionRow: [layoutStyles.optionRow, colorStyles.optionRow],
    optionRowSelected: colorStyles.optionRowSelected,
    optionRowDisabled: layoutStyles.optionRowDisabled,
    optionText: [layoutStyles.optionText, colorStyles.optionText],
    optionTextSelected: [layoutStyles.optionTextSelected, colorStyles.optionTextSelected],
    optionTextMuted: [layoutStyles.optionTextMuted, colorStyles.optionTextMuted],
    optionHint: [layoutStyles.optionHint, colorStyles.optionHint],
    empty: [layoutStyles.empty, colorStyles.empty],
    linkButton: layoutStyles.linkButton,
    linkText: [layoutStyles.linkText, colorStyles.linkText] };
}
