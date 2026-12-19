import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Modal, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';

import { SoftColors, SoftRadius, SoftSpacing, SoftTypography } from '../constants/SoftTheme';

export type ReceiptPreviewActionsProps = {
  qrPayload?: string | null;
  onPrint: () => void;
  onDownload: () => void;
  disabled?: boolean;
};

/** Print, PDF download, and QR payload inspection for a fiscal receipt preview. */
export function ReceiptPreviewActions({
  qrPayload,
  onPrint,
  onDownload,
  disabled = false,
}: ReceiptPreviewActionsProps) {
  const { t } = useTranslation(['receipts']);
  const [qrTestOpen, setQrTestOpen] = useState(false);
  const payload = qrPayload?.trim() || '';

  return (
    <View style={styles.row}>
      <Pressable
        testID="receipt-print-button"
        onPress={onPrint}
        disabled={disabled}
        style={[styles.button, disabled && styles.disabled]}
        accessibilityRole="button"
        accessibilityLabel={t('receipts:printReceipt')}>
        <Text style={styles.buttonText}>{t('receipts:printReceipt')}</Text>
      </Pressable>
      <Pressable
        testID="receipt-download-button"
        onPress={onDownload}
        disabled={disabled}
        style={[styles.button, disabled && styles.disabled]}
        accessibilityRole="button"
        accessibilityLabel={t('receipts:downloadPdf')}>
        <Text style={styles.buttonText}>{t('receipts:downloadPdf')}</Text>
      </Pressable>
      <Pressable
        testID="receipt-qr-test-button"
        onPress={() => setQrTestOpen(true)}
        disabled={disabled}
        style={[styles.secondary, disabled && styles.disabled]}
        accessibilityRole="button"
        accessibilityLabel={t('receipts:qrTest')}>
        <Text style={styles.secondaryText}>{t('receipts:qrTest')}</Text>
      </Pressable>

      <Modal
        visible={qrTestOpen}
        transparent
        animationType="fade"
        onRequestClose={() => setQrTestOpen(false)}>
        <View style={styles.overlay}>
          <View style={styles.card}>
            <Text style={styles.title}>{t('receipts:qrTestTitle')}</Text>
            <ScrollView style={styles.payloadScroll}>
              <Text style={styles.payload} testID="receipt-qr-payload" selectable>
                {payload || t('receipts:qrUnavailable')}
              </Text>
            </ScrollView>
            <Pressable
              onPress={() => setQrTestOpen(false)}
              style={styles.secondary}
              accessibilityRole="button">
              <Text style={styles.secondaryText}>{t('receipts:close')}</Text>
            </Pressable>
          </View>
        </View>
      </Modal>
    </View>
  );
}

const styles = StyleSheet.create({
  row: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
    marginTop: SoftSpacing.sm,
  },
  button: {
    backgroundColor: SoftColors.accentDark,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    minHeight: 40,
    justifyContent: 'center',
  },
  buttonText: {
    color: SoftColors.textInverse,
    fontWeight: '600',
  },
  secondary: {
    borderWidth: 1,
    borderColor: SoftColors.borderLight,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    minHeight: 40,
    justifyContent: 'center',
  },
  secondaryText: {
    color: SoftColors.textPrimary,
    fontWeight: '600',
  },
  disabled: {
    opacity: 0.45,
  },
  overlay: {
    flex: 1,
    backgroundColor: 'rgba(0,0,0,0.45)',
    justifyContent: 'center',
    padding: SoftSpacing.lg,
  },
  card: {
    backgroundColor: SoftColors.bgCard,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.lg,
    maxHeight: '80%',
    gap: SoftSpacing.md,
  },
  title: {
    ...SoftTypography.h2,
    color: SoftColors.textPrimary,
  },
  payloadScroll: {
    maxHeight: 240,
  },
  payload: {
    ...SoftTypography.caption,
    color: SoftColors.textPrimary,
    fontFamily: 'monospace',
  },
});
