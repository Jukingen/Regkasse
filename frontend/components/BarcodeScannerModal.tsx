import { Ionicons } from '@expo/vector-icons';
import React, { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Modal, View, Text, StyleSheet, Pressable } from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { PosCameraView } from './camera/PosCameraView';

import { SoftColors, SoftPosUi, SoftRadius, SoftSpacing, SoftTypography } from '../constants/SoftTheme';
import { POS_PRODUCT_BARCODE_TYPES, POS_RETAIL_BARCODE_TYPES } from '../constants/posCameraScan';
import { usePosCameraPermission } from '../hooks/usePosCameraPermission';

export type BarcodeScannerMode = 'ticket' | 'product';

export type BarcodeScannerModalProps = {
  visible: boolean;
  title: string;
  hint?: string;
  /** Ticket keeps the existing symbology list. Product uses EAN-13, EAN-8, Code 128, and QR. */
  mode?: BarcodeScannerMode;
  onClose: () => void;
  onScan: (payload: string) => void;
};

/**
 * Full-screen QR/barcode scanner for POS (customer card, voucher code, product codes).
 * Uses expo-camera on native and web (web BarcodeDetector, with barcode-detector fallback).
 */
export function BarcodeScannerModal({
  visible,
  title,
  hint,
  mode = 'ticket',
  onClose,
  onScan,
}: BarcodeScannerModalProps) {
  const { t } = useTranslation(['common']);
  const insets = useSafeAreaInsets();
  const { ui, requestPermission, openSettings } = usePosCameraPermission(visible);
  const scannedRef = useRef(false);
  const [cameraError, setCameraError] = useState(false);

  React.useEffect(() => {
    if (!visible) {
      scannedRef.current = false;
      setCameraError(false);
    }
  }, [visible]);

  const handleBarcode = useCallback(
    ({ data }: { data: string }) => {
      if (scannedRef.current) return;
      const trimmed = (data ?? '').trim();
      if (!trimmed) return;
      scannedRef.current = true;
      onScan(trimmed);
      onClose();
    },
    [onScan, onClose]
  );

  const renderBody = () => {
    if (ui === 'loading') {
      return (
        <View style={styles.fallback}>
          <Text style={styles.fallbackText}>{t('common:barcodeScanner.loading')}</Text>
        </View>
      );
    }
    if (ui === 'blocked') {
      return (
        <View style={styles.fallback}>
          <Text style={styles.fallbackText}>{t('common:barcodeScanner.permissionBlocked')}</Text>
          <Pressable style={styles.permissionBtn} onPress={openSettings}>
            <Text style={styles.permissionBtnText}>{t('common:barcodeScanner.openSettings')}</Text>
          </Pressable>
        </View>
      );
    }
    if (ui === 'prompt') {
      return (
        <View style={styles.fallback}>
          <Text style={styles.fallbackText}>{t('common:barcodeScanner.cameraRequired')}</Text>
          <Pressable style={styles.permissionBtn} onPress={requestPermission}>
            <Text style={styles.permissionBtnText}>{t('common:barcodeScanner.allowCamera')}</Text>
          </Pressable>
        </View>
      );
    }
    if (cameraError) {
      return (
        <View style={styles.fallback}>
          <Text style={styles.fallbackText}>{t('common:barcodeScanner.cameraUnavailable')}</Text>
        </View>
      );
    }

    // Only mount when modal is visible + permission granted — frees the camera session.
    if (!visible) return null;

    return (
      <PosCameraView
        style={styles.camera}
        facing="back"
        active={visible}
        barcodeScannerSettings={{
          barcodeTypes: [
            ...(mode === 'product' ? POS_RETAIL_BARCODE_TYPES : POS_PRODUCT_BARCODE_TYPES),
          ],
        }}
        onBarcodeScanned={handleBarcode}
        onMountError={() => {
          setCameraError(true);
        }}
      />
    );
  };

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="fullScreen"
      onRequestClose={onClose}>
      <View style={styles.container}>
        <View style={[styles.header, { paddingTop: insets.top + SoftSpacing.sm }]}>
          <Pressable
            onPress={onClose}
            style={styles.closeBtn}
            accessibilityLabel={t('common:barcodeScanner.closeA11y')}>
            <Ionicons name="close" size={28} color={SoftColors.textInverse} />
          </Pressable>
          <Text style={styles.title}>{title}</Text>
          <View style={styles.headerSpacer} />
        </View>

        {renderBody()}

        {hint ? (
          <Text style={[styles.hint, { paddingBottom: insets.bottom + SoftSpacing.md }]}>{hint}</Text>
        ) : (
          <View style={{ height: insets.bottom }} />
        )}
      </View>
    </Modal>
  );
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: '#000',
  },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
    backgroundColor: 'rgba(0,0,0,0.6)',
  },
  closeBtn: {
    padding: SoftSpacing.xs,
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    alignItems: 'center',
    justifyContent: 'center',
  },
  title: {
    ...SoftTypography.h2,
    color: SoftColors.textInverse,
    flex: 1,
    textAlign: 'center',
  },
  headerSpacer: { width: SoftPosUi.touchTargetMin },
  camera: { flex: 1 },
  hint: {
    ...SoftTypography.caption,
    color: SoftColors.textInverse,
    textAlign: 'center',
    padding: SoftSpacing.md,
    backgroundColor: 'rgba(0,0,0,0.5)',
  },
  fallback: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    padding: SoftSpacing.xl,
    gap: SoftSpacing.md,
  },
  fallbackText: {
    ...SoftTypography.body,
    color: SoftColors.textInverse,
    textAlign: 'center',
  },
  permissionBtn: {
    backgroundColor: SoftColors.accent,
    paddingHorizontal: SoftSpacing.lg,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    minHeight: SoftPosUi.touchTargetMin,
    justifyContent: 'center',
  },
  permissionBtnText: {
    color: SoftColors.textInverse,
    fontWeight: '600',
  },
});
