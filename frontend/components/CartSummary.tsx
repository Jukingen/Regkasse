// Professional POS cart summary with subtotal, tax, and grand total breakdown
import React, { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, Pressable, StyleSheet } from 'react-native';

import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { getCartDisplayTotals } from '../utils/tableCartUtils';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { formatPrice } from '../utils/formatPrice';

interface CartSummaryProps {
  cart: any;
  loading: boolean;
  error: string | null;
  paymentProcessing?: boolean;
  preventDoubleClick?: boolean;
  onPayment?: () => void;
}

export const CartSummary: React.FC<CartSummaryProps> = ({
  cart,
  loading,
  error,
  paymentProcessing = false,
  preventDoubleClick = false,
  onPayment,
}) => {
  const { t } = useTranslation('cart');
  const theme = useSoftTheme();
  const styles = useMemo(() => createCartSummaryStyles(theme), [theme]);
  const totals = useMemo(() => getCartDisplayTotals(cart), [cart]);
  const cartItems = Array.isArray(cart?.items) ? cart.items : [];
  const isEmpty = cartItems.length === 0;

  if (loading || error || (isEmpty && !onPayment)) {
    return null;
  }

  const isPaying = paymentProcessing || preventDoubleClick;
  const isDisabled = isPaying || cartItems.length === 0;
  const payLabel = t('payWithAmount', { amount: formatPrice(totals.grandTotalGross) });

  return (
    <View style={styles.container}>
      {/* Breakdown Section — hidden while the cart is empty; the pay button stays visible and disabled. */}
      {!isEmpty && (
      <View style={styles.breakdown}>
        {/* Subtotal */}
        <View style={styles.row}>
          <Text style={styles.label}>
            {t('summarySubtotalWithCount', { count: totals.itemCount })}
          </Text>
          <Text style={styles.value}>{formatPrice(totals.subtotalGross)}</Text>
        </View>

        {/* Tax (embedded in gross - backend'den, FE hesaplamaz) */}
        <View style={styles.row}>
          <Text style={styles.label}>{t('vat')}</Text>
          <Text style={styles.value}>{formatPrice(totals.includedTaxTotal)}</Text>
        </View>

        {/* Divider */}
        <View style={styles.divider} />

        {/* Grand Total */}
        <View style={[styles.row, styles.totalRow]}>
          <Text style={styles.totalLabel}>{t('grandTotal')}</Text>
          <Text style={styles.totalValue}>{formatPrice(totals.grandTotalGross)}</Text>
        </View>
      </View>
      )}

      {/* Payment Button (if onPayment provided) */}
      {onPayment && (
        <Pressable
          style={(state) => [
            styles.payButton,
            isDisabled && styles.payButtonDisabled,
            state.pressed && !isDisabled && styles.payButtonPressed,
            (state as { focused?: boolean }).focused && !isDisabled && SoftState.focusVisible,
          ]}
          onPress={onPayment}
          disabled={isDisabled}
          hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
          accessibilityLabel={payLabel}
          accessibilityRole="button"
          accessibilityState={{ disabled: isDisabled }}>
          {isPaying ? (
            <View style={styles.payContent}>
              <WaveLoader size={18} color={theme.textInverse} />
              <Text style={styles.payText}>{t('processing')}</Text>
            </View>
          ) : (
            <View style={styles.payContent}>
              <Text style={styles.payText}>{payLabel}</Text>
            </View>
          )}
        </Pressable>
      )}
    </View>
  );
};

function createCartSummaryStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    backgroundColor: theme.bgSecondary,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.md,
    borderTopWidth: 1,
    borderTopColor: theme.borderLight,
  },
  breakdown: {
    marginBottom: SoftSpacing.md,
  },
  row: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
  },
  label: {
    ...SoftTypography.bodySmall,
    color: theme.textSecondary,
  },
  value: {
    ...SoftTypography.bodySmall,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  divider: {
    height: 1,
    backgroundColor: theme.borderLight,
    marginVertical: SoftSpacing.sm,
  },
  totalRow: {
    backgroundColor: theme.successBg,
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    marginTop: SoftSpacing.xs,
    marginBottom: 0,
  },
  totalLabel: {
    ...SoftTypography.h3,
    color: theme.success,
  },
  totalValue: {
    ...SoftTypography.priceTotal,
    color: theme.success,
  },
  payButton: {
    backgroundColor: theme.accentDark,
    paddingVertical: SoftSpacing.md,
    minHeight: 48,
    justifyContent: 'center',
    borderRadius: SoftRadius.md,
    alignItems: 'center',
    ...SoftShadows.sm,
  },
  payButtonDisabled: {
    backgroundColor: theme.textMuted,
  },
  payButtonPressed: SoftState.pressedScale,
  payContent: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
  },
  payText: {
    ...SoftTypography.body,
    fontWeight: '700',
    color: theme.textInverse,
  },
});
}
