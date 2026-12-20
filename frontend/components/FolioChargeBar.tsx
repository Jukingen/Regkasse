import React, { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, Text, View } from 'react-native';

import { SoftColors, SoftRadius, SoftSpacing } from '../constants/SoftTheme';
import { useVerticalFeatures } from '../contexts/VerticalProfileContext';
import { chargeFolio, listFolios, type GuestFolioDto } from '../services/api/lodgingService';
import { notifyMessage, useNotify } from '../contexts/NotificationContext';

export function FolioChargeBar(props: {
  amount: number;
  description?: string;
  /** Undefined lists every open folio. Null means no sale customer, so the action stays hidden. */
  customerId?: string | null;
  onCharged?: () => void;
}) {
  const { profileId } = useVerticalFeatures();
  if (profileId !== 'beherbergung' || props.amount <= 0 || props.customerId === null) {
    return null;
  }
  return <FolioChargeFields {...props} />;
}

function FolioChargeFields({
  amount,
  description,
  customerId,
  onCharged }: {
  amount: number;
  description?: string;
  customerId?: string | null;
  onCharged?: () => void;
}) {
  const { t } = useTranslation('verticalProfiles');
  const notify = useNotify();
  const [folios, setFolios] = useState<GuestFolioDto[]>([]);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const rows = await listFolios(undefined, true);
      const open = rows.filter((row) => row.isOpen);
      setFolios(customerId ? open.filter((row) => row.customerId === customerId) : open);
    } catch {
      setFolios([]);
    }
  }, [customerId]);

  useEffect(() => {
    void load();
  }, [load]);

  if (folios.length === 0) return null;

  const post = async () => {
    if (!selectedId) {
      notify.error(notifyMessage(t('screens.lodging.validationTitle'), t('screens.lodging.folioRequired')));
      return;
    }
    setBusy(true);
    try {
      const updated = await chargeFolio(selectedId, {
        description: description?.trim() || t('screens.lodging.chargeDefault'),
        amount });
      if (updated?.id) {
        setFolios((rows) =>
          rows.map((row) =>
            row.id === updated.id
              ? { ...row, ...updated, balance: Number(updated.balance) }
              : row
          )
        );
        setSelectedId(updated.id);
      }
      notify.success(notifyMessage(t('screens.lodging.chargedTitle'), t('screens.lodging.chargedBalance', {
          amount: Number(updated?.balance ?? 0).toFixed(2) })));
      onCharged?.();
      await load();
    } catch {
      notify.error(notifyMessage(t('screens.lodging.saveFailedTitle'), t('screens.lodging.chargeFailed')));
    } finally {
      setBusy(false);
    }
  };

  return (
    <View style={styles.wrap} accessibilityLabel={t('screens.lodging.chargeTitle')}>
      <Text style={styles.title}>{t('screens.lodging.chargeToRoom')}</Text>
      {folios.map((folio) => (
        <Pressable
          key={folio.id}
          accessibilityRole="button"
          accessibilityLabel={t('screens.lodging.chargeFolio', {
            room: folio.roomNumber ?? folio.id })}
          onPress={() => setSelectedId(folio.id)}
          style={[styles.row, selectedId === folio.id && styles.selected]}
        >
          <Text>
            {folio.roomNumber} · {folio.customerName} · {folio.balance.toFixed(2)}
          </Text>
        </Pressable>
      ))}
      <Pressable
        accessibilityRole="button"
        accessibilityLabel={t('screens.lodging.chargeToRoom')}
        disabled={busy || !selectedId}
        onPress={() => post()}
        style={[styles.button, (busy || !selectedId) && styles.disabled]}
      >
        <Text style={styles.buttonText}>{t('screens.lodging.chargeToRoom')}</Text>
      </Pressable>
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: {
    marginBottom: SoftSpacing.lg,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: SoftColors.border },
  title: { fontWeight: '700', color: SoftColors.textPrimary, marginBottom: SoftSpacing.sm },
  row: {
    minHeight: 44,
    justifyContent: 'center',
    borderWidth: 1,
    borderColor: SoftColors.border,
    borderRadius: SoftRadius.sm,
    paddingHorizontal: SoftSpacing.sm,
    marginBottom: SoftSpacing.sm },
  selected: { borderColor: SoftColors.accent },
  button: {
    minHeight: 44,
    alignItems: 'center',
    justifyContent: 'center',
    borderRadius: SoftRadius.sm,
    backgroundColor: SoftColors.accent },
  buttonText: { color: SoftColors.textInverse, fontWeight: '700' },
  disabled: { opacity: 0.6 } });
