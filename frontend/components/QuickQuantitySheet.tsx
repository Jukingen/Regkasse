/**
 * POS: long-press quantity picker (1–10) for a product card.
 * Confirm calls onConfirm(quantity); cancel closes without adding.
 */
import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Modal, Pressable, StyleSheet, Text, View } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useProductDisplayLocale } from '../hooks/useProductDisplayLocale';
import type { Product } from '../services/api/productService';
import { formatPrice } from '../utils/formatPrice';
import { resolveProductDisplayName } from '../utils/productLocalization';

export const QUICK_QUANTITY_MIN = 1;
export const QUICK_QUANTITY_MAX = 10;

const QUANTITY_OPTIONS = Array.from(
  { length: QUICK_QUANTITY_MAX - QUICK_QUANTITY_MIN + 1 },
  (_, index) => QUICK_QUANTITY_MIN + index
);

export interface QuickQuantitySheetProps {
  visible: boolean;
  product: Product | null;
  isFavorite?: boolean;
  onToggleFavorite?: () => void;
  onClose: () => void;
  onConfirm: (quantity: number) => void;
}

export function QuickQuantitySheet({
  visible,
  product,
  isFavorite = false,
  onToggleFavorite,
  onClose,
  onConfirm,
}: QuickQuantitySheetProps) {
  const { t } = useTranslation(['checkout']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createQuickQuantitySheetStyles(theme), [theme]);
  const displayLocale = useProductDisplayLocale();
  const [quantity, setQuantity] = useState(QUICK_QUANTITY_MIN);

  useEffect(() => {
    if (visible) setQuantity(QUICK_QUANTITY_MIN);
  }, [visible, product?.id]);

  if (!product) return null;

  const displayName = resolveProductDisplayName(product, displayLocale);
  const priceLabel = formatPrice(product.price);

  return (
    <Modal visible={visible} transparent animationType="slide" onRequestClose={onClose}>
      <Pressable
        style={styles.overlay}
        onPress={onClose}
        accessibilityRole="button"
        accessibilityLabel={t('checkout:quickQuantity.cancel')}>
        <Pressable
          testID="quick-quantity-sheet"
          style={styles.sheet}
          onPress={(event) => {
            event.stopPropagation();
          }}>
          <View style={styles.handle} />
          <Text style={styles.title}>{t('checkout:quickQuantity.title')}</Text>
          <View style={styles.header}>
            <Text testID="quick-quantity-product-name" style={styles.productName} numberOfLines={2}>
              {displayName}
            </Text>
            <Text testID="quick-quantity-product-price" style={styles.productPrice}>
              {priceLabel}
            </Text>
          </View>

          <View style={styles.quantityGrid}>
            {QUANTITY_OPTIONS.map((option) => {
              const selected = option === quantity;
              return (
                <Pressable
                  key={option}
                  testID={`quick-quantity-option-${option}`}
                  style={({ pressed }) => [
                    styles.quantityButton,
                    selected && styles.quantityButtonSelected,
                    pressed && styles.quantityButtonPressed,
                  ]}
                  onPress={() => {
                    setQuantity(option);
                  }}
                  accessibilityRole="button"
                  accessibilityState={{ selected }}
                  accessibilityLabel={t('checkout:quickQuantity.pieces', { count: option })}>
                  <Text
                    style={[styles.quantityButtonText, selected && styles.quantityButtonTextSelected]}>
                    {option}
                  </Text>
                </Pressable>
              );
            })}
          </View>

          {onToggleFavorite ? (
            <Pressable
              testID="quick-quantity-favorite"
              style={({ pressed }) => [styles.favoriteButton, pressed && styles.favoriteButtonPressed]}
              onPress={onToggleFavorite}
              accessibilityRole="button"
              accessibilityLabel={
                isFavorite
                  ? t('checkout:quickQuantity.favoriteRemove')
                  : t('checkout:quickQuantity.favoriteAdd')
              }>
              <Text style={styles.favoriteButtonText}>
                {isFavorite
                  ? t('checkout:quickQuantity.favoriteRemove')
                  : t('checkout:quickQuantity.favoriteAdd')}
              </Text>
            </Pressable>
          ) : null}

          <View style={styles.footer}>
            <Pressable
              testID="quick-quantity-cancel"
              style={({ pressed }) => [styles.cancelButton, pressed && styles.cancelButtonPressed]}
              onPress={onClose}
              accessibilityRole="button"
              accessibilityLabel={t('checkout:quickQuantity.cancel')}>
              <Text style={styles.cancelButtonText}>{t('checkout:quickQuantity.cancel')}</Text>
            </Pressable>
            <Pressable
              testID="quick-quantity-add"
              style={({ pressed }) => [styles.addButton, pressed && styles.addButtonPressed]}
              onPress={() => {
                onConfirm(quantity);
              }}
              accessibilityRole="button"
              accessibilityLabel={t('checkout:quickQuantity.add')}>
              <Text style={styles.addButtonText}>{t('checkout:quickQuantity.add')}</Text>
            </Pressable>
          </View>
        </Pressable>
      </Pressable>
    </Modal>
  );
}

function createQuickQuantitySheetStyles(theme: SoftPalette) {
  return StyleSheet.create({
    overlay: {
      flex: 1,
      backgroundColor: theme.overlay,
      justifyContent: 'flex-end',
    },
    sheet: {
      backgroundColor: theme.bgCard,
      borderTopLeftRadius: SoftRadius.xl,
      borderTopRightRadius: SoftRadius.xl,
      paddingHorizontal: SoftSpacing.lg,
      paddingBottom: SoftSpacing.lg,
      ...SoftShadows.md,
    },
    handle: {
      width: 40,
      height: 4,
      backgroundColor: theme.border,
      borderRadius: 2,
      alignSelf: 'center',
      marginTop: SoftSpacing.sm,
      marginBottom: SoftSpacing.md,
    },
    title: {
      ...SoftTypography.caption,
      color: theme.textMuted,
      textTransform: 'uppercase',
      marginBottom: SoftSpacing.sm,
    },
    header: {
      flexDirection: 'row',
      justifyContent: 'space-between',
      alignItems: 'center',
      paddingBottom: SoftSpacing.md,
      borderBottomWidth: 1,
      borderBottomColor: theme.borderLight,
      marginBottom: SoftSpacing.md,
      gap: SoftSpacing.sm,
    },
    productName: {
      ...SoftTypography.h3,
      color: theme.textPrimary,
      flex: 1,
    },
    productPrice: {
      ...SoftTypography.h3,
      color: theme.accentDark,
    },
    quantityGrid: {
      flexDirection: 'row',
      flexWrap: 'wrap',
      gap: SoftSpacing.sm,
      marginBottom: SoftSpacing.md,
    },
    quantityButton: {
      minWidth: SoftPosUi.touchTargetMin,
      minHeight: SoftPosUi.touchTargetMin,
      width: '18%',
      flexGrow: 1,
      borderRadius: SoftRadius.md,
      borderWidth: 1,
      borderColor: theme.borderLight,
      backgroundColor: theme.bgSecondary,
      alignItems: 'center',
      justifyContent: 'center',
    },
    quantityButtonSelected: {
      backgroundColor: theme.accent,
      borderColor: theme.accent,
    },
    quantityButtonPressed: SoftState.pressed,
    quantityButtonText: {
      ...SoftTypography.body,
      fontWeight: '700',
      color: theme.textPrimary,
    },
    quantityButtonTextSelected: {
      color: theme.textInverse,
    },
    favoriteButton: {
      minHeight: SoftPosUi.touchTargetMin,
      alignItems: 'center',
      justifyContent: 'center',
      marginBottom: SoftSpacing.md,
    },
    favoriteButtonPressed: SoftState.pressed,
    favoriteButtonText: {
      ...SoftTypography.body,
      color: theme.accentText,
      fontWeight: '600',
    },
    footer: {
      flexDirection: 'row',
      gap: SoftSpacing.sm,
    },
    cancelButton: {
      flex: 1,
      minHeight: SoftPosUi.touchTargetMin,
      borderRadius: SoftRadius.md,
      borderWidth: 1,
      borderColor: theme.border,
      alignItems: 'center',
      justifyContent: 'center',
      backgroundColor: theme.bgSecondary,
    },
    cancelButtonPressed: SoftState.pressed,
    cancelButtonText: {
      ...SoftTypography.body,
      fontWeight: '600',
      color: theme.textPrimary,
    },
    addButton: {
      flex: 1,
      minHeight: SoftPosUi.touchTargetMin,
      borderRadius: SoftRadius.md,
      alignItems: 'center',
      justifyContent: 'center',
      backgroundColor: theme.accent,
    },
    addButtonPressed: SoftState.pressed,
    addButtonText: {
      ...SoftTypography.body,
      fontWeight: '700',
      color: theme.textInverse,
    },
  });
}
