// Türkçe Açıklama: Bu component, sepet için hızlı aksiyonları ve özet bilgileri gösterir. Tüm hesaplamalar backend tarafından yapılır ve burada sadece gösterilir. CartItem ve Product tipleri backend ile uyumlu.
import { Ionicons } from '@expo/vector-icons';
import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  ScrollView,
  Alert,
  Vibration,
} from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { CartItem } from '../types/cart';

interface CartQuickActionsProps {
  cart: CartItem[];
  onClearCart: () => void;
  onSaveCart: () => void;
  onLoadCart: () => void;
  onApplyDiscount: (discountType: string, value: number) => void;
  onSplitBill: () => void;
  onHoldOrder: () => void;
  onPrintReceipt: () => void;
}

const CartQuickActions: React.FC<CartQuickActionsProps> = ({
  cart,
  onClearCart,
  onSaveCart,
  onLoadCart,
  onApplyDiscount,
  onSplitBill,
  onHoldOrder,
  onPrintReceipt,
}) => {
  const { t } = useTranslation(['cart', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => composeCartQuickActionStyles(theme), [theme]);
  const [showDiscountOptions, setShowDiscountOptions] = useState(false);

  const handleClearCart = () => {
    if ((cart?.length ?? 0) === 0) return;

    Alert.alert(
      t('cart:clearCart', 'Sepeti Temizle'),
      t('cart:clearCartConfirm', 'Tüm ürünler sepetten kaldırılacak. Bu işlem geri alınamaz.'),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('cart:clear', 'Temizle'),
          style: 'destructive',
          onPress: () => {
            onClearCart();
            Vibration.vibrate(50);
          },
        },
      ]
    );
  };

  const handleDiscount = (discountType: string) => {
    setShowDiscountOptions(false);
    const discountLabel =
      discountType === 'percentage'
        ? t('cart:percentage')
        : discountType === 'amount'
          ? t('cart:fixedAmount')
          : t('cart:buyOneGetOne');

    Alert.prompt(
      t('cart:applyDiscount'),
      t('cart:enterDiscountValue', { discountType: discountLabel }),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('cart:apply', 'Apply'),
          onPress: (value?: string) => {
            const numValue = parseFloat(value || '0');
            if (!isNaN(numValue) && numValue > 0) {
              onApplyDiscount(discountType, numValue);
              Vibration.vibrate(50);
            }
          },
        },
      ],
      'plain-text'
    );
  };

  const handleSplitBill = () => {
    if ((cart?.length ?? 0) === 0) {
      Alert.alert(
        t('cart:emptyCart', 'Empty Cart'),
        t('cart:emptyCartMsg', 'Cart is empty. Add items first.')
      );
      return;
    }

    Alert.alert(
      t('cart:splitBill', 'Split Bill'),
      t('cart:splitBillHowMany', 'How many ways to split?'),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('cart:split2', '2 Ways'),
          onPress: () => {
            onSplitBill();
          },
        },
        {
          text: t('cart:split3', '3 Ways'),
          onPress: () => {
            onSplitBill();
          },
        },
        {
          text: t('cart:split4', '4 Ways'),
          onPress: () => {
            onSplitBill();
          },
        },
      ]
    );
  };

  const handleHoldOrder = () => {
    if ((cart?.length ?? 0) === 0) {
      Alert.alert(
        t('cart:emptyCart', 'Empty Cart'),
        t('cart:emptyCartMsg', 'Cart is empty. Add items first.')
      );
      return;
    }

    Alert.alert(
      t('cart:holdOrder', 'Hold Order'),
      t('cart:holdOrderMsg', 'This will save the current cart and clear it. Continue?'),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('cart:hold', 'Hold'),
          onPress: () => {
            onHoldOrder();
            Vibration.vibrate(50);
          },
        },
      ]
    );
  };

  const quickActions = [
    {
      id: 'clear',
      icon: 'trash-outline',
      label: t('cart:clear', 'Clear'),
      color: theme.errorText,
      onPress: handleClearCart,
      disabled: (cart?.length ?? 0) === 0,
    },
    {
      id: 'save',
      icon: 'save-outline',
      label: t('cart:save', 'Save'),
      color: theme.accentDark,
      onPress: onSaveCart,
      disabled: (cart?.length ?? 0) === 0,
    },
    {
      id: 'load',
      icon: 'folder-open-outline',
      label: t('cart:load', 'Load'),
      color: theme.accentDark,
      onPress: onLoadCart,
    },
    {
      id: 'discount',
      icon: 'pricetag-outline',
      label: t('cart:discount', 'Discount'),
      color: theme.warningText,
      onPress: () => {
        setShowDiscountOptions(true);
      },
      disabled: (cart?.length ?? 0) === 0,
    },
    {
      id: 'split',
      icon: 'git-branch-outline',
      label: t('cart:split', 'Split'),
      color: theme.infoText,
      onPress: handleSplitBill,
      disabled: (cart?.length ?? 0) === 0,
    },
    {
      id: 'hold',
      icon: 'pause-outline',
      label: t('cart:hold', 'Hold'),
      color: theme.textSecondary,
      onPress: handleHoldOrder,
      disabled: (cart?.length ?? 0) === 0,
    },
    {
      id: 'print',
      icon: 'print-outline',
      label: t('cart:print', 'Print'),
      color: theme.successText,
      onPress: onPrintReceipt,
      disabled: (cart?.length ?? 0) === 0,
    },
  ];

  return (
    <View style={styles.container}>
      {/* Cart Summary */}
      <View style={styles.summaryContainer}>
        <View style={styles.summaryItem}>
          <Text style={styles.summaryLabel}>{t('cart:items', 'Items')}</Text>
          <Text style={styles.summaryValue}>{cart?.length ?? 0}</Text>
        </View>
        <View style={styles.summaryItem}>
          <Text style={styles.summaryLabel}>{t('cart:total', 'Total')}</Text>
          <Text style={styles.summaryValue}>
            €
            {(
              cart?.reduce((sum, item) => sum + (item.totalAmount || 0), 0) ?? 0
            ).toFixed(2)}
          </Text>
        </View>
      </View>

      {/* Quick Actions */}
      <ScrollView
        horizontal
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.actionsContainer}>
        {quickActions.map((action) => (
          <TouchableOpacity
            key={action.id}
            style={[
              styles.actionButton,
              { backgroundColor: action.color },
              action.disabled && styles.actionButtonDisabled,
            ]}
            onPress={action.onPress}
            disabled={action.disabled}>
            <Ionicons name={action.icon as any} size={20} color="white" />
            <Text style={styles.actionLabel}>{action.label}</Text>
          </TouchableOpacity>
        ))}
      </ScrollView>

      {/* Discount Options Modal */}
      {showDiscountOptions && (
        <View style={styles.discountOverlay}>
          <View style={styles.discountModal}>
            <View style={styles.discountHeader}>
              <Text style={styles.discountTitle}>
                {t('cart:selectDiscountType', 'Select Discount Type')}
              </Text>
              <TouchableOpacity
                onPress={() => {
                  setShowDiscountOptions(false);
                }}>
                <Ionicons name="close" size={24} color={theme.textPrimary} />
              </TouchableOpacity>
            </View>

            <View style={styles.discountOptions}>
              <TouchableOpacity
                style={styles.discountOption}
                onPress={() => {
                  handleDiscount('percentage');
                }}>
                <Ionicons name="pricetag-outline" size={24} color={theme.accentDark} />
                <Text style={styles.discountOptionText}>
                  {t('cart:percentage', 'Percentage (%)')}
                </Text>
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.discountOption}
                onPress={() => {
                  handleDiscount('amount');
                }}>
                <Ionicons name="cash" size={24} color={theme.accentDark} />
                <Text style={styles.discountOptionText}>
                  {t('cart:fixedAmount', 'Fixed Amount (€)')}
                </Text>
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.discountOption}
                onPress={() => {
                  handleDiscount('buyOneGetOne');
                }}>
                <Ionicons name="gift" size={24} color={theme.accentDark} />
                <Text style={styles.discountOptionText}>
                  {t('cart:buyOneGetOne', 'Buy 1 Get 1')}
                </Text>
              </TouchableOpacity>
            </View>
          </View>
        </View>
      )}
    </View>
  );
};

const cartQuickLayout = StyleSheet.create({
  container: {
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.md,
  },
  summaryContainer: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    marginBottom: SoftSpacing.md,
    paddingBottom: SoftSpacing.md,
    borderBottomWidth: 1,
  },
  summaryItem: { alignItems: 'center' },
  summaryLabel: { ...SoftTypography.bodySmall, marginBottom: SoftSpacing.xs },
  summaryValue: { ...SoftTypography.h3, fontWeight: '600' },
  actionsContainer: { gap: SoftSpacing.sm },
  actionButton: {
    alignItems: 'center',
    justifyContent: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    minWidth: 80,
    minHeight: SoftPosUi.touchTargetMin,
    gap: SoftSpacing.xs,
  },
  actionButtonDisabled: { opacity: 0.5 },
  actionLabel: { ...SoftTypography.bodySmall, fontWeight: '500', textAlign: 'center' },
  discountOverlay: {
    position: 'absolute',
    top: 0,
    left: 0,
    right: 0,
    bottom: 0,
    justifyContent: 'center',
    alignItems: 'center',
    zIndex: 1000,
  },
  discountModal: {
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.lg,
    width: '80%',
    maxWidth: 400,
  },
  discountHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.lg,
  },
  discountTitle: { ...SoftTypography.h3 },
  discountOptions: { gap: SoftSpacing.md },
  discountOption: {
    flexDirection: 'row',
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.md,
  },
  discountOptionText: { ...SoftTypography.body },
});

function createCartQuickColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgCard },
    summaryContainer: { borderBottomColor: theme.border },
    summaryLabel: { color: theme.textSecondary },
    summaryValue: { color: theme.textPrimary },
    actionLabel: { color: theme.textInverse },
    discountOverlay: { backgroundColor: theme.overlay },
    discountModal: { backgroundColor: theme.bgPrimary },
    discountTitle: { color: theme.textPrimary },
    discountOption: { backgroundColor: theme.bgCard },
    discountOptionText: { color: theme.textPrimary },
  });
}

type CartQuickColorStyles = ReturnType<typeof createCartQuickColorStyles>;

function composeCartQuickActionStyles(theme: SoftPalette) {
  const colorStyles = createCartQuickColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(cartQuickLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (cartQuickLayout as Record<string, object>)[key];
    const color = (colorStyles as CartQuickColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof cartQuickLayout & CartQuickColorStyles;
}

export default CartQuickActions;
