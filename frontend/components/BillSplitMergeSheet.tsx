import { Ionicons } from '@expo/vector-icons';
import React, { useCallback, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Alert, Modal, Pressable, StyleSheet, Text, View } from 'react-native';

import { SoftPosUi, SoftRadius, SoftSpacing, SoftTypography, type SoftPalette } from '../constants/SoftTheme';
import type { CartItem } from '../contexts/CartContext';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { VALID_TABLE_NUMBERS } from '../utils/tableCartUtils';
import { notifyMessage, useNotify } from '../contexts/NotificationContext';
import { useSoftTheme } from '../hooks/useSoftTheme';

type Mode = 'split' | 'merge' | 'move';

export type BillSplitMergeSheetProps = {
  visible: boolean;
  mode: Mode;
  activeTableId: number;
  cartItems: CartItem[];
  occupiedTables?: number[];
  onClose: () => void;
  onSplitItems: (targetTable: number, itemIds: string[]) => Promise<void>;
  onMergeTables: (sourceTable: number, targetTable: number) => Promise<void>;
  onMoveTable?: (sourceTable: number, targetTable: number) => Promise<void>;
};

export function BillSplitMergeSheet({
  visible,
  mode,
  activeTableId,
  cartItems,
  occupiedTables = [],
  onClose,
  onSplitItems,
  onMergeTables,
  onMoveTable,
}: BillSplitMergeSheetProps) {
  const notify = useNotify();
  const { t } = useTranslation(['tables', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createBillSplitMergeSheetStyles(theme), [theme]);
  const [sourceTable, setSourceTable] = useState<number>(activeTableId);
  const [targetTable, setTargetTable] = useState<number | null>(null);
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [sheetOpen, setSheetOpen] = useState(visible);

  if (visible !== sheetOpen) {
    setSheetOpen(visible);
    if (visible) {
      setSourceTable(activeTableId);
      setTargetTable(null);
      setSelectedIds(new Set());
      setBusy(false);
    }
  }

  const occupied = useMemo(() => new Set(occupiedTables), [occupiedTables]);

  const sourceOptions = useMemo(() => [...VALID_TABLE_NUMBERS], []);
  const tableOptions = useMemo(
    () => VALID_TABLE_NUMBERS.filter((n) => n !== sourceTable),
    [sourceTable]
  );

  const toggleItem = useCallback((itemId: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(itemId)) next.delete(itemId);
      else next.add(itemId);
      return next;
    });
  }, []);

  const resolveItemId = (item: CartItem) => item.itemId ?? item.clientId ?? item.productId;

  const handleConfirm = useCallback(async () => {
    if (sourceTable == null) {
      Alert.alert(
        t('tables:billSplitMerge.alerts.hintTitle'),
        t('tables:billSplitMerge.alerts.selectSourceTable')
      );
      return;
    }
    if (targetTable == null) {
      notify.warning(notifyMessage(t('tables:billSplitMerge.alerts.hintTitle'), t('tables:billSplitMerge.alerts.selectTargetTable')));
      return;
    }
    if (mode === 'move' && occupied.has(targetTable)) {
      Alert.alert(
        t('tables:billSplitMerge.alerts.hintTitle'),
        t('tables:billSplitMerge.alerts.targetOccupied')
      );
      return;
    }
    setBusy(true);
    try {
      if (mode === 'split') {
        if (selectedIds.size === 0) {
          notify.warning(notifyMessage(t('tables:billSplitMerge.alerts.hintTitle'), t('tables:billSplitMerge.alerts.selectAtLeastOne')));
          return;
        }
        await onSplitItems(targetTable, Array.from(selectedIds));
      } else if (mode === 'move') {
        await onMoveTable?.(sourceTable, targetTable);
      } else {
        await onMergeTables(sourceTable, targetTable);
      }
      onClose();
    } catch {
      notify.error(notifyMessage(t('tables:billSplitMerge.alerts.errorTitle'), mode === 'split'
          ? t('tables:billSplitMerge.alerts.splitFailed')
          : mode === 'move'
            ? t('tables:billSplitMerge.alerts.moveFailed')
            : t('tables:billSplitMerge.alerts.mergeFailed')
      ));
    } finally {
      setBusy(false);
    }
  }, [
    targetTable,
    sourceTable,
    mode,
    selectedIds,
    occupied,
    onSplitItems,
    onMergeTables,
    onMoveTable,
    onClose,
    notify,
    t,
  ]);

  const title =
    mode === 'split'
      ? t('tables:billSplitMerge.splitTitle')
      : mode === 'move'
        ? t('tables:billSplitMerge.moveTitle')
        : t('tables:billSplitMerge.mergeTitle');
  const subtitle =
    mode === 'split'
      ? t('tables:billSplitMerge.splitSubtitle', { table: sourceTable })
      : mode === 'move'
        ? t('tables:billSplitMerge.moveSubtitle', { table: sourceTable })
        : t('tables:billSplitMerge.mergeSubtitle', { table: sourceTable });

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="pageSheet"
      onRequestClose={onClose}>
      <View style={styles.container} testID="pos-bill-split-merge-sheet">
        <View style={styles.header}>
          <Pressable
            onPress={onClose}
            style={styles.iconBtn}
            accessibilityRole="button"
            accessibilityLabel={t('common:close')}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </Pressable>
          <View style={styles.headerText}>
            <Text style={styles.title}>{title}</Text>
            <Text style={styles.subtitle}>{subtitle}</Text>
          </View>
        </View>

        {mode !== 'split' ? (
          <>
            <Text style={styles.sectionLabel}>{t('tables:billSplitMerge.sourceTable')}</Text>
            <View style={styles.tableRow}>
              {sourceOptions.map((n) => (
                <Pressable
                  key={`source-${n}`}
                  testID={`pos-table-op-source-${n}`}
                  accessibilityRole="button"
                  accessibilityState={{ selected: sourceTable === n }}
                  style={[styles.tableChip, sourceTable === n && styles.tableChipActive]}
                  onPress={() => {
                    setSourceTable(n);
                    if (targetTable === n) setTargetTable(null);
                  }}>
                  <Text style={[styles.tableChipText, sourceTable === n && styles.tableChipTextActive]}>
                    {n}
                  </Text>
                </Pressable>
              ))}
            </View>
          </>
        ) : null}

        <Text style={styles.sectionLabel}>{t('tables:billSplitMerge.targetTable')}</Text>
        <View style={styles.tableRow}>
          {tableOptions.map((n) => (
            <Pressable
              key={n}
              testID={`pos-table-op-target-${n}`}
              accessibilityRole="button"
              accessibilityState={{ selected: targetTable === n }}
              style={[styles.tableChip, targetTable === n && styles.tableChipActive]}
              onPress={() => {
                setTargetTable(n);
              }}>
              <Text style={[styles.tableChipText, targetTable === n && styles.tableChipTextActive]}>
                {n}
              </Text>
            </Pressable>
          ))}
        </View>

        {mode === 'split' ? (
          <>
            <Text style={styles.sectionLabel}>{t('tables:billSplitMerge.positions')}</Text>
            <View style={styles.list}>
              {cartItems.length === 0 ? (
                <Text style={styles.empty}>{t('tables:billSplitMerge.noPositions')}</Text>
              ) : (
                cartItems.map((item) => {
                  const id = resolveItemId(item);
                  const checked = selectedIds.has(id);
                  return (
                    <Pressable
                      key={id}
                      testID={`pos-table-op-item-${id}`}
                      style={styles.lineRow}
                      onPress={() => {
                        toggleItem(id);
                      }}>
                      <Ionicons
                        name={checked ? 'checkbox' : 'square-outline'}
                        size={22}
                        color={checked ? theme.accent : theme.textMuted}
                      />
                      <Text style={styles.lineName} numberOfLines={1}>
                        {item.productName} ×{item.qty}
                      </Text>
                    </Pressable>
                  );
                })
              )}
            </View>
          </>
        ) : null}

        <Pressable
          testID="pos-table-op-confirm"
          style={[styles.confirmBtn, busy && styles.confirmBtnDisabled]}
          onPress={() => void handleConfirm()}
          disabled={busy}>
          {busy ? (
            <WaveLoader size={20} color={theme.textInverse} />
          ) : (
            <Text style={styles.confirmText}>
              {mode === 'split'
                ? t('tables:billSplitMerge.split')
                : mode === 'move'
                  ? t('tables:billSplitMerge.move')
                  : t('tables:billSplitMerge.merge')}
            </Text>
          )}
        </Pressable>
      </View>
    </Modal>
  );
}

function createBillSplitMergeSheetStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { flex: 1, backgroundColor: theme.bgPrimary, padding: SoftSpacing.md },
    header: {
      flexDirection: 'row',
      alignItems: 'flex-start',
      marginBottom: SoftSpacing.md,
      gap: SoftSpacing.sm },
    iconBtn: {
      padding: SoftSpacing.xs,
      minWidth: SoftPosUi.touchTargetMin,
      minHeight: SoftPosUi.touchTargetMin,
      alignItems: 'center',
      justifyContent: 'center',
    },
    headerText: { flex: 1 },
    title: { ...SoftTypography.h2, color: theme.textPrimary },
    subtitle: { ...SoftTypography.caption, color: theme.textMuted, marginTop: 4 },
    sectionLabel: {
      ...SoftTypography.caption,
      color: theme.textSecondary,
      marginBottom: SoftSpacing.xs,
      marginTop: SoftSpacing.sm },
    tableRow: { flexDirection: 'row', flexWrap: 'wrap', gap: SoftSpacing.xs },
    tableChip: {
      minWidth: SoftPosUi.touchTargetMin,
      minHeight: SoftPosUi.touchTargetMin,
      paddingVertical: SoftSpacing.sm,
      paddingHorizontal: SoftSpacing.md,
      borderRadius: SoftRadius.md,
      borderWidth: 1,
      borderColor: theme.border,
      alignItems: 'center',
      justifyContent: 'center' },
    tableChipActive: { backgroundColor: theme.accent, borderColor: theme.accent },
    tableChipText: { fontWeight: '600', color: theme.textPrimary },
    tableChipTextActive: { color: theme.textInverse },
    list: { flex: 1, marginTop: SoftSpacing.xs },
    lineRow: {
      flexDirection: 'row',
      alignItems: 'center',
      gap: SoftSpacing.sm,
      paddingVertical: SoftSpacing.sm,
      borderBottomWidth: 1,
      borderBottomColor: theme.border },
    lineName: { flex: 1, fontSize: 15, color: theme.textPrimary },
    empty: { color: theme.textMuted, textAlign: 'center', marginTop: SoftSpacing.lg },
    confirmBtn: {
      backgroundColor: theme.accent,
      paddingVertical: SoftSpacing.md,
      borderRadius: SoftRadius.md,
      alignItems: 'center',
      justifyContent: 'center',
      minHeight: SoftPosUi.touchTargetMin,
      marginTop: SoftSpacing.md },
    confirmBtnDisabled: { opacity: 0.6 },
    confirmText: { color: theme.textInverse, fontWeight: '700', fontSize: 16 } });
}
