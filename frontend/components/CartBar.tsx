import { safeLog } from '../utils/loggingUtils';
// Bu komponent, sadece backend'den gelen sepet ve hesaplama verilerini gösterir. Local hesaplama yapılmaz.
import { Ionicons } from '@expo/vector-icons';
import React, { useState, useEffect, useCallback, useMemo } from 'react';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  TouchableOpacity,
  ScrollView,
  Alert,
  StyleSheet,
  Dimensions,
  Animated,
} from 'react-native';

import { shadowStyles } from '../utils/shadowUtils';

// COLORS'ı Colors'dan al - light mode varsayılan
// Yeni Cart interface'i ile uyumlu
interface CartItem {
  id: string;
  productId: string;
  productName: string;
  productImage?: string;
  quantity: number;
  unitPrice: number;
  totalPrice: number;
  notes?: string;
  taxType: string;
  taxRate: number;
}

interface Cart {
  cartId: string;
  tableNumber?: number;
  waiterName?: string;
  customerId?: string;
  notes?: string;
  status: string;
  createdAt: string;
  expiresAt: string;
  items: CartItem[];
  totalItems: number;
  subtotalGross: number;
  includedTaxTotal: number;
  grandTotalGross: number;
}

interface CartBarProps {
  cart: Cart | null;
  loading: boolean;
  onRemove: (itemId: string) => void;
  onUpdateQty: (itemId: string, qty: number) => void;
  onClear: () => void;
  onConfirmOrder?: () => void; // Yeni: Sipariş onaylama callback'i
}

// Backend format'ına uygun default cart
const defaultCart: Cart = {
  cartId: '',
  items: [],
  totalItems: 0,
  subtotalGross: 0,
  includedTaxTotal: 0,
  grandTotalGross: 0,
  status: 'Active',
  createdAt: new Date().toISOString(),
  expiresAt: new Date().toISOString(),
};

// Ürün kutusu: memoize edilmiş kart
interface CartItemCardProps {
  item: CartItem;
  isSelected: boolean;
  onUpdateQty: (itemId: string, qty: number) => void;
  onRemove: (itemId: string) => void;
  setSelectedItemId: React.Dispatch<React.SetStateAction<string | null>>;
}

const getItemName = (item: any) => item.productName || item.product?.name || item.name || '';
const getUnitPrice = (item: any) => item.unitPrice ?? item.price ?? 0;

const CartItemCard = React.memo(
  ({ item, isSelected, onUpdateQty, onRemove, setSelectedItemId }: CartItemCardProps) => {
    const { t } = useTranslation(['cart']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

    return (
      <TouchableOpacity
        key={item.id}
        style={[styles.itemBox, isSelected && styles.itemBoxSelected]}
        onPress={() => {
          setSelectedItemId(item.id);
        }}
        activeOpacity={0.85}>
        <View style={styles.itemHeader}>
          <Text style={styles.itemName}>{getItemName(item)}</Text>
          {isSelected && (
            <Ionicons
              name="checkmark-circle"
              size={18}
              color={theme.accentDark}
              style={{ marginLeft: 2 }}
            />
          )}
        </View>
        <Text style={styles.itemPrice}>{Number(getUnitPrice(item)).toFixed(2)} €</Text>
        <View style={styles.qtyRow}>
          <TouchableOpacity
            style={[styles.qtyBtn, isSelected && styles.qtyBtnActive]}
            onPress={() => {
              onUpdateQty(item.id, item.quantity - 1);
            }}
            accessibilityLabel={t('cart:decreaseQuantity')}>
            <Ionicons name="remove-circle-outline" size={22} color={theme.errorText} />
          </TouchableOpacity>
          <Text style={styles.qtyText}>{item.quantity}</Text>
          <TouchableOpacity
            style={[styles.qtyBtn, isSelected && styles.qtyBtnActive]}
            onPress={() => {
              onUpdateQty(item.id, item.quantity + 1);
            }}
            accessibilityLabel={t('cart:increaseQuantity')}>
            <Ionicons name="add-circle-outline" size={22} color={theme.successText} />
          </TouchableOpacity>
          <TouchableOpacity
            style={[styles.removeBtn, isSelected && styles.removeBtnActive]}
            onPress={() => {
              onRemove(item.id);
            }}
            accessibilityLabel={t('cart:removeItem')}>
            <Ionicons name="trash-outline" size={20} color={theme.errorText} />
          </TouchableOpacity>
        </View>
      </TouchableOpacity>
    );
  }
);

const CartBar: React.FC<CartBarProps> = ({
  cart,
  loading,
  onRemove,
  onUpdateQty,
  onClear,
  onConfirmOrder,
}) => {
  const { t } = useTranslation(['cart']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);
  const safeCart = useMemo(() => cart ?? defaultCart, [cart]);
  const [selectedItemId, setSelectedItemId] = useState<string | null>(null);

  // DEBUG: Cart state değişimini izle
  useEffect(() => {
    safeLog('CartBar - cart state:', cart);
  }, [cart]);

  // Sepet değiştiğinde ilk ürünü otomatik seçili yap
  useEffect(() => {
    if (safeCart && safeCart.items.length > 0) {
      setSelectedItemId((prev) =>
        prev && safeCart.items.some((i) => i.id === prev) ? prev : safeCart.items[0].id
      );
    } else {
      setSelectedItemId(null);
    }
  }, [safeCart]);

  const memoOnUpdateQty = useCallback(onUpdateQty, [onUpdateQty]);
  const memoOnRemove = useCallback(onRemove, [onRemove]);

  // Sepet boş kontrolü güçlendirildi
  const hasItems = cart && Array.isArray(cart.items) && cart.items.length > 0;

  if (loading) {
    return null;
  }
  if (!hasItems) {
    return <Text style={styles.emptyText}>{t('cart:empty')}</Text>;
  }

  return (
    <View style={styles.container}>
      <ScrollView
        horizontal
        style={styles.cartList}
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={{ flexDirection: 'row', alignItems: 'center' }}>
        {safeCart.items.map((item) => (
          <CartItemCard
            key={item.id}
            item={item}
            isSelected={selectedItemId === item.id}
            onUpdateQty={memoOnUpdateQty}
            onRemove={memoOnRemove}
            setSelectedItemId={setSelectedItemId}
          />
        ))}
      </ScrollView>
      <View style={styles.summaryRow}>
        <Text style={styles.totalText}>
          {t('cart:items')}: {safeCart.totalItems ?? 0}
        </Text>
        <Text style={styles.totalText}>
          {t('cart:subtotal')}: {Number(safeCart.subtotalGross ?? 0).toFixed(2)} €
        </Text>
        <Text style={styles.totalText}>
          {t('cart:vat')}: {Number(safeCart.includedTaxTotal ?? 0).toFixed(2)} €
        </Text>
        <Text style={styles.totalText}>
          {t('cart:grandTotal')}: {Number(safeCart.grandTotalGross ?? 0).toFixed(2)} €
        </Text>
        <TouchableOpacity
          style={styles.clearBtn}
          onPress={onClear}
          accessibilityLabel={t('cart:bar.clearA11y')}>
          <Ionicons name="trash" size={18} color={theme.textInverse} style={{ marginRight: 4 }} />
          <Text style={styles.clearBtnText}>{t('cart:clear')}</Text>
        </TouchableOpacity>
      </View>

      {/* Siparişi Onayla Butonu */}
      {onConfirmOrder && (
        <View style={styles.orderButtonContainer}>
          <TouchableOpacity
            style={styles.confirmOrderBtn}
            onPress={onConfirmOrder}
            accessibilityLabel={t('cart:bar.confirmOrderA11y')}>
            <Ionicons name="checkmark-circle" size={20} color={theme.textInverse} style={{ marginRight: 8 }} />
            <Text style={styles.confirmOrderBtnText}>{t('cart:confirmOrder')}</Text>
          </TouchableOpacity>
        </View>
      )}
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    backgroundColor: theme.bgPrimary,
    padding: 12,
    borderRadius: 16,
    marginVertical: 8,
    width: '100%',
    alignItems: 'flex-start',
  },
  cartList: {
    minHeight: 60,
    maxHeight: 120,
    width: '100%',
  },
  emptyText: {
    color: theme.textSecondary,
    fontSize: 16,
    marginLeft: 8,
  },
  itemBox: {
    backgroundColor: theme.bgCard,
    borderRadius: 14,
    padding: 10,
    marginRight: 12,
    minWidth: 120,
    alignItems: 'center',
    borderWidth: 2,
    borderColor: 'transparent',
    ...shadowStyles.medium,
  },
  itemBoxSelected: {
    borderColor: theme.accentDark,
    backgroundColor: theme.infoBg,
  },
  itemHeader: { flexDirection: 'row', alignItems: 'center', marginBottom: 2 },
  itemName: { fontWeight: 'bold', fontSize: 15, color: theme.textPrimary },
  itemPrice: { color: theme.accentDark, fontSize: 13, marginBottom: 2 },
  qtyRow: {
    flexDirection: 'row',
    alignItems: 'center',
    marginTop: 4,
  },
  qtyBtn: {
    backgroundColor: theme.bgPrimary,
    borderRadius: 8,
    paddingHorizontal: 8,
    paddingVertical: 2,
    marginHorizontal: 2,
  },
  qtyBtnActive: {
    backgroundColor: theme.infoBg,
  },
  qtyText: {
    fontSize: 15,
    marginHorizontal: 4,
    color: theme.textPrimary,
    fontWeight: 'bold',
  },
  removeBtn: {
    backgroundColor: theme.errorBg,
    borderRadius: 8,
    paddingHorizontal: 8,
    paddingVertical: 2,
    marginLeft: 6,
    flexDirection: 'row',
    alignItems: 'center',
  },
  removeBtnActive: {
    // backgroundColor: theme.errorText, // kaldırıldı, seçili üründe kırmızı kutu olmasın
  },
  removeBtnText: {
    color: theme.textInverse,
    fontWeight: 'bold',
    fontSize: 14,
  },
  summaryRow: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    alignItems: 'center',
    width: '100%',
    marginTop: 8,
    gap: 8,
  },
  totalText: {
    fontSize: 15,
    fontWeight: 'bold',
    color: theme.accentDark,
    marginRight: 8,
  },
  clearBtn: {
    backgroundColor: theme.errorText,
    borderRadius: 8,
    paddingHorizontal: 12,
    paddingVertical: 6,
    marginLeft: 8,
    flexDirection: 'row',
    alignItems: 'center',
  },
  clearBtnText: {
    color: theme.textInverse,
    fontWeight: 'bold',
    fontSize: 15,
  },
  orderButtonContainer: {

    minHeight: SoftPosUi.touchTargetMin,
    width: '100%',
    marginTop: 12,
    alignItems: 'center',
  },
  confirmOrderBtn: {
    backgroundColor: theme.successText,
    borderRadius: 12,
    paddingHorizontal: 20,
    paddingVertical: 12,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minWidth: 200,
    ...shadowStyles.small,
    elevation: 3,
  },
  confirmOrderBtnText: {
    color: theme.textInverse,
    fontWeight: 'bold',
    fontSize: 16,
  },
  selectedBox: {
    backgroundColor: theme.infoBg,
    borderRadius: 16,
    padding: 12,
    marginBottom: 8,
    width: '100%',
    alignItems: 'flex-start',
    borderWidth: 2,
    borderColor: theme.accentDark,
  },
  selectedLabel: { fontSize: 12, color: theme.accentDark, fontWeight: 'bold', marginBottom: 2 },
  selectedName: { fontSize: 18, fontWeight: 'bold', color: theme.textPrimary, marginBottom: 2 },
  selectedDetailsRow: { flexDirection: 'row', flexWrap: 'wrap', marginBottom: 2 },
  selectedDetail: { fontSize: 13, color: theme.textSecondary, marginRight: 12 },
  selectedBold: { fontWeight: 'bold', color: theme.textPrimary },
});
}

export default CartBar;
