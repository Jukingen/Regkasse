// Compact POS cart display - optimized for speed and minimal space
import React, { useCallback, useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { ActivityIndicator, FlatList, View, Text, Pressable, StyleSheet } from 'react-native';

import { CartItemRow } from './CartItemRow';
import { PosListSkeleton } from './PosListSkeleton';
import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { getCartDisplayTotals } from '../contexts/CartContext';

interface CartItem {
  itemId?: string;
  clientId?: string;
  productId: string;
  productName: string;
  quantity?: number;
  qty?: number;
  unitPrice: number;
  totalPrice: number;
  taxType?: string;
  taxRate?: number;
  notes?: string;
  modifiers?: { id: string; name: string; price: number; quantity?: number }[];
}

interface CartDisplayProps {
  cart: any;
  selectedTable: number;
  showTable?: boolean;
  loading: boolean;
  error: string | null;
  onQuantityUpdate: (itemId: string, action: 'increment' | 'decrement') => void;
  onItemRemove: (itemId: string) => void;
  onClearCart: () => void;
  onRemoveModifier?: (
    itemId: string,
    modifier: { id: string; name: string; price: number; quantity?: number }
  ) => void;
  onIncrementModifier?: (itemId: string, modifierId: string) => void;
  onDecrementModifier?: (itemId: string, modifierId: string) => void;
}

export const CartDisplay: React.FC<CartDisplayProps> = ({
  cart,
  selectedTable,
  showTable = true,
  loading,
  error,
  onQuantityUpdate,
  onItemRemove,
  onClearCart,
  onRemoveModifier,
  onIncrementModifier,
  onDecrementModifier,
}) => {
  const { t } = useTranslation(['cart']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createCartDisplayStyles(theme), [theme]);
  const totals = useMemo(() => getCartDisplayTotals(cart), [cart]);

  const itemCount = totals.itemCount;
  const tableTitle = showTable
    ? t('cart:display.tableTitle', { table: selectedTable })
    : t('cart:display.cartTitle');

  const cartItemKey = useCallback((item: CartItem) => {
    const modifierKey = (item.modifiers ?? [])
      .map((m: { id: string }) => m.id)
      .sort()
      .join(',');
    return item.itemId ?? item.clientId ?? `${item.productId}-${modifierKey || 'base'}`;
  }, []);

  const renderCartItem = useCallback(
    ({ item }: { item: CartItem }) => {
      const safeId = cartItemKey(item);
      return (
        <CartItemRow
          item={item}
          onIncrease={async () => {
            onQuantityUpdate(safeId, 'increment');
          }}
          onDecrease={async () => {
            onQuantityUpdate(safeId, 'decrement');
          }}
          onRemoveModifier={
            onRemoveModifier
              ? (m) => {
                  onRemoveModifier(safeId, m);
                }
              : undefined
          }
          onIncrementModifier={
            onIncrementModifier
              ? (modId) => {
                  onIncrementModifier(safeId, modId);
                }
              : undefined
          }
          onDecrementModifier={
            onDecrementModifier
              ? (modId) => {
                  onDecrementModifier(safeId, modId);
                }
              : undefined
          }
        />
      );
    },
    [
      cartItemKey,
      onDecrementModifier,
      onIncrementModifier,
      onQuantityUpdate,
      onRemoveModifier,
    ]
  );

  // Loading state
  if (loading) {
    return (
      <View style={styles.container}>
        <View style={styles.header}>
          <Text style={styles.headerTitle}>{tableTitle}</Text>
        </View>
        <View
          testID="pos-cart-loading"
          accessibilityLabel={t('cart:display.loading')}
          accessibilityLiveRegion="polite">
          <PosListSkeleton rows={2} testID="pos-cart-skeleton" />
          <View style={styles.loadingRow}>
            <ActivityIndicator size="small" color={theme.accent} />
            <Text style={styles.loadingText}>{t('cart:display.loading')}</Text>
          </View>
        </View>
      </View>
    );
  }

  // Do not render raw API/context errors in cart area (use toast/silent recovery elsewhere)

  // Empty state
  if (!cart?.items || cart.items.length === 0) {
    return (
      <View style={styles.container}>
        <View style={styles.header}>
          <Text style={styles.headerTitle}>{tableTitle}</Text>
          <Text style={styles.emptyBadge}>{t('cart:display.emptyBadge')}</Text>
        </View>
      </View>
    );
  }

  return (
    <View style={styles.container}>
      {/* Compact header with summary */}
      <View style={styles.header}>
        <Text style={styles.headerTitle}>{tableTitle}</Text>
        <View style={styles.headerRight}>
          <Text style={styles.itemCount}>{t('cart:display.itemCount', { count: itemCount })}</Text>
          <Pressable
            onPress={onClearCart}
            style={(state) => [
              styles.clearBtn,
              state.pressed && SoftState.pressed,
              (state as { focused?: boolean }).focused && SoftState.focusVisible,
            ]}
            hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
            accessibilityLabel={t('cart:display.clearCartA11y')}
            accessibilityRole="button">
            <Text style={styles.clearBtnLabel}>{t('cart:display.clearLabel')}</Text>
            <Text style={styles.clearBtnText}>×</Text>
          </Pressable>
        </View>
      </View>

      {/* Virtualized item list with professional CartItemRow */}
      <FlatList
        style={styles.itemList}
        data={cart.items as CartItem[]}
        keyExtractor={cartItemKey}
        renderItem={renderCartItem}
        showsVerticalScrollIndicator
        nestedScrollEnabled
        initialNumToRender={10}
        maxToRenderPerBatch={8}
        windowSize={7}
        updateCellsBatchingPeriod={50}
      />
    </View>
  );
};

const ITEM_HEIGHT = 44;
const MAX_VISIBLE_ITEMS = 4;

function createCartDisplayStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    backgroundColor: theme.bgCard,
    marginHorizontal: SoftSpacing.sm,
    marginBottom: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    ...SoftShadows.sm,
    overflow: 'hidden',
    borderWidth: 1,
    borderColor: theme.borderLight,
  },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  headerTitle: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
  },
  headerRight: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
  },
  itemCount: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
  },
  clearBtn: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.sm,
    minHeight: 44,
    minWidth: 44,
    borderRadius: SoftRadius.sm,
    backgroundColor: theme.bgSecondary,
    borderWidth: 1,
    borderColor: theme.borderLight,
  },
  clearBtnLabel: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
  },
  clearBtnText: {
    ...SoftTypography.h3,
    fontSize: 18,
    color: theme.textSecondary,
  },
  emptyBadge: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    backgroundColor: theme.bgSecondary,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 2,
    borderRadius: SoftRadius.sm,
  },
  itemList: {
    maxHeight: ITEM_HEIGHT * MAX_VISIBLE_ITEMS,
  },
  itemRow: {
    flexDirection: 'row',
    alignItems: 'center',
    height: ITEM_HEIGHT,
    paddingHorizontal: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  qtyGroup: {
    flexDirection: 'row',
    alignItems: 'center',
    marginRight: SoftSpacing.sm,
  },
  qtyBtn: {
    width: 32,
    height: 32,
    borderRadius: 16,
    backgroundColor: theme.bgSecondary,
    alignItems: 'center',
    justifyContent: 'center',
    zIndex: 10,
    elevation: 5,
    borderWidth: 1,
    borderColor: theme.borderLight,
  },
  qtyBtnPressed: {
    backgroundColor: theme.borderLight,
    opacity: 0.8,
  },
  qtyBtnText: {
    fontSize: 18,
    fontWeight: '600',
    color: theme.accent,
    zIndex: -1,
  },
  qtyValue: {
    width: 28,
    textAlign: 'center',
    fontSize: 14,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  itemName: {
    flex: 1,
    fontSize: 13,
    color: theme.textPrimary,
    marginRight: SoftSpacing.sm,
  },
  itemPrice: {
    fontSize: 13,
    fontWeight: '600',
    color: theme.accent,
    minWidth: 60,
    textAlign: 'right',
  },
  loadingRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: SoftSpacing.sm,
  },
  loadingText: {
    padding: SoftSpacing.md,
    ...SoftTypography.bodySmall,
    color: theme.textMuted,
    textAlign: 'center',
  },
  errorText: {
    padding: SoftSpacing.md,
    ...SoftTypography.bodySmall,
    color: theme.error,
  },
});
}
