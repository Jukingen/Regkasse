import React, { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, Pressable, Platform } from 'react-native';

import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { formatPrice, formatPercent } from '../utils/formatPrice';

export interface CartItemModifier {
  id: string;
  name: string;
  price: number;
  quantity?: number;
}

export interface CartItem {
  id?: string;
  itemId?: string;
  productId: string;
  productName: string;
  quantity?: number;
  qty?: number;
  unitPrice: number;
  totalPrice: number;
  taxType?: string;
  taxRate?: number;
  notes?: string;
  productImage?: string;
  /** Extra Zutaten für diese Zeile */
  modifiers?: CartItemModifier[];
}

interface CartItemRowProps {
  item: CartItem;
  onIncrease?: () => Promise<void>;
  onDecrease?: () => Promise<void>;
  onIncrementModifier?: (modifierId: string) => void;
  onDecrementModifier?: (modifierId: string) => void;
  onRemoveModifier?: (modifier: CartItemModifier) => void;
}

export const CartItemRow: React.FC<CartItemRowProps> = ({
  item,
  onIncrease,
  onDecrease,
  onIncrementModifier,
  onDecrementModifier,
  onRemoveModifier,
}) => {
  const { t } = useTranslation(['cart']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createCartItemRowStyles(theme), [theme]);
  const [updating, setUpdating] = React.useState(false);
  const quantity = item.quantity || item.qty || 0;
  const taxRate = item.taxRate || 0.2;
  const taxLabel = t('cart:itemRow.taxIncluded', { rate: formatPercent(taxRate) });

  return (
    <View style={styles.container}>
      {/* Row 1: Product Name + Total Price */}
      <View style={styles.mainRow}>
        <View style={styles.nameBlock}>
          <Text style={styles.productName} numberOfLines={2}>
            {item.productName || t('cart:itemRow.unknownProduct')}
          </Text>
          {item.modifiers && item.modifiers.length > 0 && (
            <View style={styles.modifiersBlock}>
              {item.modifiers.map((m) => {
                const modQty = m.quantity ?? 1;
                const canChange = Boolean(onIncrementModifier && onDecrementModifier);
                return (
                  <View key={m.id} style={styles.modifierRow}>
                    <Text style={styles.modifierLine} numberOfLines={1}>
                      + {m.name} {formatPrice(m.price * modQty)}
                      {modQty > 1 ? ` (×${modQty})` : ''}
                    </Text>
                    {canChange && (
                      <View style={styles.modifierQtyGroup}>
                        <Pressable
                          onPress={() =>
                            modQty <= 1 ? onRemoveModifier?.(m) : onDecrementModifier?.(m.id)
                          }
                          style={(state) => [
                            styles.modifierQtyBtn,
                            modQty <= 1 && styles.modifierQtyBtnRemove,
                            state.pressed && SoftState.pressed,
                            (state as { focused?: boolean }).focused && SoftState.focusVisible,
                          ]}
                          hitSlop={{ top: 11, bottom: 11, left: 11, right: 11 }}
                          accessibilityLabel={
                            modQty <= 1
                              ? t('cart:itemRow.removeModifierA11y', { name: m.name })
                              : t('cart:itemRow.decreaseModifierA11y', { name: m.name })
                          }
                          accessibilityRole="button">
                          <Text style={styles.modifierQtyBtnText}>−</Text>
                        </Pressable>
                        <Text style={styles.modifierQtyValue}>{modQty}</Text>
                        <Pressable
                          onPress={() => onIncrementModifier?.(m.id)}
                          style={(state) => [
                            styles.modifierQtyBtn,
                            state.pressed && SoftState.pressed,
                            (state as { focused?: boolean }).focused && SoftState.focusVisible,
                          ]}
                          hitSlop={{ top: 11, bottom: 11, left: 11, right: 11 }}
                          accessibilityLabel={t('cart:itemRow.increaseModifierA11y', {
                            name: m.name,
                          })}
                          accessibilityRole="button">
                          <Text style={styles.modifierQtyBtnText}>+</Text>
                        </Pressable>
                      </View>
                    )}
                    {!canChange && onRemoveModifier && (
                      <Pressable
                        onPress={() => {
                          onRemoveModifier(m);
                        }}
                        style={(state) => [
                          styles.removeModifierBtn,
                          state.pressed && styles.removeModifierBtnPressed,
                          (state as { focused?: boolean }).focused && SoftState.focusVisible,
                        ]}
                        hitSlop={{ top: 11, bottom: 11, left: 11, right: 11 }}
                        accessibilityLabel={t('cart:itemRow.removeModifierA11y', { name: m.name })}
                        accessibilityRole="button">
                        <Text style={styles.removeModifierBtnText}>×</Text>
                      </Pressable>
                    )}
                  </View>
                );
              })}
              <Text style={styles.extrasTotal}>
                +{formatPrice(item.modifiers.reduce((s, m) => s + m.price * (m.quantity ?? 1), 0))}
              </Text>
            </View>
          )}
        </View>
        <Text style={styles.totalPrice}>{formatPrice(item.totalPrice)}</Text>
      </View>

      {/* Row 2: Qty Control & Price */}
      <View style={styles.detailsRow}>
        {/* Quantity Control (Antigravity Style) */}
        <View style={styles.qtyContainer}>
          <Pressable
            onPress={async () => {
              if (updating || !onDecrease) return;
              setUpdating(true);
              try {
                await onDecrease();
              } finally {
                setUpdating(false);
              }
            }}
            disabled={!onDecrease || updating}
            style={(state) => [
              styles.qtyBtn,
              (!onDecrease || updating) && styles.qtyBtnDisabled,
              state.pressed && styles.qtyBtnPressed,
              (state as { focused?: boolean }).focused && SoftState.focusVisible,
            ]}
            hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
            accessibilityLabel={t('cart:itemRow.decreaseQtyA11y')}
            accessibilityRole="button">
            <Text style={[styles.qtyBtnText, updating && styles.qtyBtnTextDisabled]}>-</Text>
          </Pressable>

          <View style={styles.qtyValueContainer}>
            {updating ? (
              <WaveLoader size={18} color={theme.accent} />
            ) : (
              <Text style={styles.qtyValue}>{quantity}</Text>
            )}
          </View>

          <Pressable
            onPress={async () => {
              if (updating || !onIncrease) return;
              setUpdating(true);
              try {
                await onIncrease();
              } finally {
                setUpdating(false);
              }
            }}
            disabled={!onIncrease || updating}
            style={(state) => [
              styles.qtyBtn,
              (!onIncrease || updating) && styles.qtyBtnDisabled,
              state.pressed && styles.qtyBtnPressed,
              (state as { focused?: boolean }).focused && SoftState.focusVisible,
            ]}
            hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
            accessibilityLabel={t('cart:itemRow.increaseQtyA11y')}
            accessibilityRole="button">
            <Text
              style={[styles.qtyBtnText, (!onIncrease || updating) && styles.qtyBtnTextDisabled]}>
              +
            </Text>
          </Pressable>
        </View>

        {/* Price Calculation */}
        <View style={styles.priceContainer}>
          <Text style={styles.unitPrice}>
            {formatPrice(item.unitPrice)} {t('cart:itemRow.unitPerPiece')}
          </Text>
          <Text style={styles.taxInfo}>{taxLabel}</Text>
        </View>
      </View>

      {/* Row 3: Notes (if exists) */}
      {item.notes && (
        <Text style={styles.notes} numberOfLines={1}>
          📝 {item.notes}
        </Text>
      )}
    </View>
  );
};

function createCartItemRowStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    paddingVertical: 12,
    paddingHorizontal: 16,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
    backgroundColor: theme.bgCard,
  },
  mainRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-start',
    marginBottom: 4,
  },
  nameBlock: {
    flex: 1,
    marginRight: 12,
  },
  productName: {
    ...SoftTypography.bodySmall,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  modifiersBlock: {
    marginTop: 2,
  },
  modifierRow: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 6,
    marginBottom: 2,
  },
  modifierLine: {
    fontSize: 12,
    color: theme.textSecondary,
    flex: 1,
  },
  removeModifierBtn: {
    width: 20,
    height: 20,
    borderRadius: 10,
    backgroundColor: theme.bgSecondary,
    borderWidth: 1,
    borderColor: theme.borderLight,
    alignItems: 'center',
    justifyContent: 'center',
  },
  removeModifierBtnPressed: {
    backgroundColor: theme.errorBg,
    borderColor: theme.error,
  },
  removeModifierBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: theme.textSecondary,
    lineHeight: 16,
  },
  modifierQtyGroup: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 4,
  },
  modifierQtyBtn: {
    width: 22,
    height: 22,
    borderRadius: 11,
    backgroundColor: theme.bgSecondary,
    borderWidth: 1,
    borderColor: theme.borderLight,
    alignItems: 'center',
    justifyContent: 'center',
  },
  modifierQtyBtnRemove: {
    borderColor: theme.error,
  },
  modifierQtyValue: {
    fontSize: 12,
    fontWeight: '600',
    minWidth: 18,
    textAlign: 'center',
    color: theme.textPrimary,
  },
  modifierQtyBtnText: {
    fontSize: 14,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  extrasTotal: {
    ...SoftTypography.caption,
    fontWeight: '600',
    color: theme.accentDark,
    marginTop: 2,
  },
  totalPrice: {
    ...SoftTypography.priceTotal,
    fontSize: 18,
    color: theme.success,
  },
  detailsRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginTop: SoftSpacing.xs,
  },
  qtyContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: theme.bgSecondary,
    borderRadius: SoftRadius.full,
    padding: 2,
  },
  qtyBtn: {
    minWidth: 36,
    minHeight: 36,
    width: 36,
    height: 36,
    borderRadius: 18,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: theme.bgCard,
    ...SoftShadows.sm,
  },
  qtyBtnPressed: { ...SoftState.pressedScale, backgroundColor: theme.borderLight },
  qtyBtnDisabled: {
    ...SoftState.disabled,
    backgroundColor: 'transparent',
    elevation: 0,
  },
  qtyBtnText: {
    fontSize: 16,
    fontWeight: '600',
    color: theme.textPrimary,
    lineHeight: Platform.OS === 'web' ? 16 : undefined,
  },
  qtyBtnTextDisabled: {
    color: theme.textMuted,
  },
  qtyValueContainer: {
    minWidth: 32,
    alignItems: 'center',
    justifyContent: 'center',
  },
  qtyValue: {
    fontSize: 14,
    fontWeight: '700',
    color: theme.textPrimary,
    textAlign: 'center',
  },
  priceContainer: {
    alignItems: 'flex-end',
  },
  unitPrice: {
    fontSize: 12,
    color: theme.textSecondary,
  },
  taxInfo: {
    fontSize: 10,
    color: theme.textMuted,
    fontStyle: 'italic',
  },
  notes: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginTop: 6,
    fontStyle: 'italic',
    backgroundColor: theme.bgSecondary,
    paddingHorizontal: 8,
    paddingVertical: 2,
    borderRadius: 4,
    alignSelf: 'flex-start',
  },
});
}
