import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  ScrollView,
  TextInput,
  Alert,
  Animated,
  Vibration,
} from 'react-native';
import { safeLog } from '../utils/loggingUtils';

import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { usePrevious } from '../hooks/usePrevious';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { CartItem } from '../services/api/cartService';

// Türkçe Açıklama: Bu component, sepet (cart) özetini ve ürünlerini gösterir. Tüm hesaplamalar backend tarafından yapılır ve burada sadece gösterilir. CartItem ve Product tipleri backend ile uyumlu.
interface EnhancedCartProps {
  cart: import('../services/api/cartService').Cart;
  onUpdateQuantity: (productId: string, quantity: number) => void;
  onRemoveItem: (productId: string) => void;
  onUpdateNotes: (productId: string, notes: string) => void;
  onApplyDiscount: (productId: string, discount: number) => void;
  onClearCart: () => void;
  onSaveCart: () => void;
  onLoadCart: () => void;
  onBulkAction?: (action: 'increase' | 'decrease' | 'remove', productIds: string[]) => void;
}

const EnhancedCart: React.FC<EnhancedCartProps> = ({
  cart,
  onUpdateQuantity,
  onRemoveItem,
  onUpdateNotes,
  onApplyDiscount,
  onClearCart,
  onSaveCart,
  onLoadCart,
  onBulkAction,
}) => {
  const { t } = useTranslation(['cart', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => composeEnhancedCartStyles(theme), [theme]);
  const [expandedItem, setExpandedItem] = useState<string | null>(null);
  const [showDiscountInput, setShowDiscountInput] = useState<string | null>(null);
  const [discountValue, setDiscountValue] = useState('');
  const [selectedItems, setSelectedItems] = useState<Set<string>>(new Set());
  const [isSelectionMode, setIsSelectionMode] = useState(false);
  const [quickQuantity, setQuickQuantity] = useState<string>('');

  // Animasyon değerleri
  const slideAnimation = useRef(new Animated.Value(0)).current;
  const scaleAnimation = useRef(new Animated.Value(1)).current;
  const itemAnimations = useRef<{ [key: string]: Animated.Value }>({}).current;
  const [highlightedId, setHighlightedId] = useState<string | null>(null);
  const highlightAnim = useRef(new Animated.Value(0)).current;
  const totalAnim = useRef(new Animated.Value(1)).current;
  const prevTotal = usePrevious(cart?.grandTotalGross ?? 0);

  // Hızlı miktar değiştirme
  const quickQuantityOptions = ['1', '2', '3', '5', '10'];

  // Backend'den gelen cart prop'u - gross model (FE hesaplama yapmaz)
  const subtotal = cart?.subtotalGross ?? 0;
  const taxAmount = cart?.includedTaxTotal ?? 0;
  const discountAmount = 0;
  const totalAmount = cart?.grandTotalGross ?? 0;

  // getTaxDetails fonksiyonu backend'den gelen cart objesindeki taxAmount ve varsa tax breakdown ile güncellendi
  const getTaxDetails = () => {
    const taxGroups: { [key: string]: number } = {};

    cart?.items.forEach((item) => {
      const itemTotal = item.unitPrice * item.quantity;
      const taxableAmount = itemTotal;

      let taxRate = 0.2;
      let taxType = 'Standard';

      switch (item.taxType) {
        case 'Reduced':
          taxRate = 0.1;
          taxType = 'Reduced';
          break;
        case 'Special':
          taxRate = 0.13;
          taxType = 'Special';
          break;
      }

      if (!taxGroups[taxType]) {
        taxGroups[taxType] = 0;
      }
      taxGroups[taxType] += taxableAmount * taxRate;
    });

    return Object.entries(taxGroups).map(([type, amount]) => ({
      type,
      amount,
      rate: type === 'Reduced' ? 0.1 : type === 'Special' ? 0.13 : 0.2,
    }));
  };

  const handleDiscountApply = (productId: string) => {
    const discount = parseFloat(discountValue);
    if (isNaN(discount) || discount < 0) {
      Alert.alert(t('cart:invalidDiscount'), t('cart:enterValidAmount'));
      return;
    }

    const item = cart?.items.find((i) => i.productId === productId);
    if (item && discount > item.unitPrice * item.quantity) {
      Alert.alert(t('cart:discountTooHigh'), t('cart:discountExceedsTotal'));
      return;
    }

    onApplyDiscount(productId, discount);
    setShowDiscountInput(null);
    setDiscountValue('');

    // Başarı animasyonu
    Animated.sequence([
      Animated.timing(scaleAnimation, {
        toValue: 1.1,
        duration: 150,
        useNativeDriver: true,
      }),
      Animated.timing(scaleAnimation, {
        toValue: 1,
        duration: 150,
        useNativeDriver: true,
      }),
    ]).start();
  };

  const handleQuickQuantityChange = (productId: string, newQuantity: string) => {
    const quantity = parseInt(newQuantity);
    if (!isNaN(quantity) && quantity > 0) {
      onUpdateQuantity(productId, quantity);
      Vibration.vibrate(50); // Haptic feedback
    }
  };

  const toggleItemSelection = (productId: string) => {
    const newSelection = new Set(selectedItems);
    if (newSelection.has(productId)) {
      newSelection.delete(productId);
    } else {
      newSelection.add(productId);
    }
    setSelectedItems(newSelection);

    if (newSelection.size > 0 && !isSelectionMode) {
      setIsSelectionMode(true);
    } else if (newSelection.size === 0) {
      setIsSelectionMode(false);
    }
  };

  const handleBulkAction = (action: 'increase' | 'decrease' | 'remove') => {
    if (selectedItems.size === 0) return;

    const selectedIds = Array.from(selectedItems);

    switch (action) {
      case 'increase':
        selectedIds.forEach((id) => {
          const item = cart?.items.find((i) => i.productId === id);
          if (item) {
            onUpdateQuantity(id, item.quantity + 1);
          }
        });
        break;
      case 'decrease':
        selectedIds.forEach((id) => {
          const item = cart?.items.find((i) => i.productId === id);
          if (item && item.quantity > 1) {
            onUpdateQuantity(id, item.quantity - 1);
          }
        });
        break;
      case 'remove':
        Alert.alert(
          t('cart:bulkRemoveTitle'),
          t('cart:bulkRemoveMessage', { count: selectedItems.size }),
          [
            { text: t('common.cancel'), style: 'cancel' },
            {
              text: t('cart:remove'),
              style: 'destructive',
              onPress: () => {
                selectedIds.forEach((id) => {
                  onRemoveItem(id);
                });
                setSelectedItems(new Set());
                setIsSelectionMode(false);
              },
            },
          ]
        );
        break;
    }
  };

  const clearSelection = () => {
    setSelectedItems(new Set());
    setIsSelectionMode(false);
  };

  // Satır highlight animasyonu
  const triggerHighlight = (productId: string) => {
    setHighlightedId(productId);
    highlightAnim.setValue(0);
    Animated.timing(highlightAnim, {
      toValue: 1,
      duration: 350,
      useNativeDriver: false,
    }).start(() => {
      setHighlightedId(null);
    });
  };

  // Toplam tutar değiştiğinde scale animasyonu
  useEffect(() => {
    if (prevTotal !== undefined && prevTotal !== totalAmount) {
      totalAnim.setValue(1.1);
      Animated.timing(totalAnim, {
        toValue: 1,
        duration: 250,
        useNativeDriver: true,
      }).start();
    }
  }, [cart]);

  // DEBUG: Cart state değişimini izle
  useEffect(() => {
    safeLog('EnhancedCart - cart state:', cart);
  }, [cart]);

  // Expanded-item slide animation (must run before any early return)
  useEffect(() => {
    Animated.timing(slideAnimation, {
      toValue: 1,
      duration: 300,
      useNativeDriver: true,
    }).start();
  }, [expandedItem, slideAnimation]);

  // Sepet boş kontrolü güçlendirildi
  const hasItems = cart && Array.isArray(cart.items) && cart.items.length > 0;

  if (!hasItems) {
    return (
      <View style={styles.emptyCart}>
        <Animated.View style={{ transform: [{ scale: scaleAnimation }] }}>
          <Ionicons name="cart-outline" size={64} color={theme.textSecondary} />
        </Animated.View>
        <Text style={styles.emptyCartTitle}>{t('cart:emptyCart')}</Text>
        <Text style={styles.emptyCartSubtitle}>{t('cart:addItemsToStart')}</Text>
        <View style={styles.emptyCartActions}>
          <TouchableOpacity style={styles.loadCartButton} onPress={onLoadCart}>
            <Ionicons name="folder-open-outline" size={20} color={theme.accentDark} />
            <Text style={styles.loadCartText}>{t('cart:loadSavedCart')}</Text>
          </TouchableOpacity>
        </View>
      </View>
    );
  }

  const renderCartItem = (item: CartItem, index: number) => {
    const isExpanded = expandedItem === item.productId;
    const isDiscountInputVisible = showDiscountInput === item.productId;
    const isSelected = selectedItems.has(item.productId);
    const isHighlighted = highlightedId === item.productId;
    const animatedStyle = isHighlighted
      ? {
          backgroundColor: highlightAnim.interpolate({
            inputRange: [0, 1],
            outputRange: [theme.bgCard, theme.success],
          }),
        }
      : {};

    // Animasyon değerini sadece bir kez oluştur
    if (!itemAnimations[item.productId]) {
      itemAnimations[item.productId] = new Animated.Value(1);
    }

    const itemAnimation = itemAnimations[item.productId];

    return (
      <Animated.View
        key={item.id}
        style={[
          styles.cartItem,
          isSelected && styles.cartItemSelected,
          animatedStyle,
          {
            transform: [{ scale: itemAnimation }],
            opacity: itemAnimation,
          },
        ]}
        // Animasyon performansını artır
        shouldRasterizeIOS
        renderToHardwareTextureAndroid>
        {/* Seçim Modu Checkbox */}
        {isSelectionMode && (
          <TouchableOpacity
            style={[styles.checkbox, isSelected && styles.checkboxSelected]}
            onPress={() => {
              toggleItemSelection(item.productId);
            }}>
            {isSelected && <Ionicons name="checkmark" size={16} color="white" />}
          </TouchableOpacity>
        )}

        <TouchableOpacity
          style={styles.cartItemHeader}
          onPress={() => {
            setExpandedItem(isExpanded ? null : item.productId);
          }}
          activeOpacity={0.7}>
          <View style={styles.productInfo}>
            <Text style={styles.productName}>{item.productName}</Text>
            <Text style={styles.productPrice}>
              €{(item.unitPrice * item.quantity).toFixed(2)}
            </Text>
            {false && (
              <Text style={styles.discountText}>
                -€{0} {t('cart:discount')}
              </Text>
            )}
          </View>

          <View style={styles.quantityControls}>
            {/* Hızlı Miktar Değiştirme */}
            <View style={styles.quickQuantityContainer}>
              <ScrollView horizontal showsHorizontalScrollIndicator={false}>
                {quickQuantityOptions.map((qty) => (
                  <TouchableOpacity
                    key={qty}
                    style={[
                      styles.quickQuantityButton,
                      item.quantity === parseInt(qty) && styles.quickQuantityButtonActive,
                    ]}
                    onPress={() => {
                      handleQuickQuantityChange(item.productId, qty);
                    }}>
                    <Text
                      style={[
                        styles.quickQuantityText,
                        item.quantity === parseInt(qty) && styles.quickQuantityTextActive,
                      ]}>
                      {qty}
                    </Text>
                  </TouchableOpacity>
                ))}
              </ScrollView>
            </View>

            <View style={styles.quantityRow}>
              <TouchableOpacity
                style={styles.quantityButton}
                onPress={() => {
                  onUpdateQuantity(item.productId, item.quantity - 1);
                  triggerHighlight(item.productId);
                }}>
                <Ionicons name="remove" size={16} color={theme.textPrimary} />
              </TouchableOpacity>
              <Text style={styles.quantityText}>{item.quantity}</Text>
              <TouchableOpacity
                style={styles.quantityButton}
                onPress={() => {
                  onUpdateQuantity(item.productId, item.quantity + 1);
                  triggerHighlight(item.productId);
                }}>
                <Ionicons name="add" size={16} color={theme.textPrimary} />
              </TouchableOpacity>
            </View>

            <TouchableOpacity
              style={styles.expandButton}
              onPress={() => {
                setExpandedItem(isExpanded ? null : item.productId);
              }}>
              <Ionicons
                name={isExpanded ? 'chevron-up' : 'chevron-down'}
                size={20}
                color={theme.textSecondary}
              />
            </TouchableOpacity>
          </View>
        </TouchableOpacity>

        {/* Genişletilmiş Detaylar */}
        {isExpanded && (
          <Animated.View
            style={[
              styles.expandedDetails,
              {
                transform: [
                  {
                    scale: slideAnimation.interpolate({
                      inputRange: [0, 1],
                      outputRange: [0.8, 1],
                    }),
                  },
                ],
                opacity: slideAnimation,
              },
            ]}>
            {/* Notlar */}
            <View style={styles.detailSection}>
              <Text style={styles.detailLabel}>{t('cart:notes')}:</Text>
              <TextInput
                style={styles.notesInput}
                placeholder={t('cart:addNotes')}
                value={item.notes || ''}
                onChangeText={(text) => {
                  onUpdateNotes(item.productId, text);
                }}
                multiline
                maxLength={200}
              />
            </View>

            {/* İndirim */}
            <View style={styles.detailSection}>
              <View style={styles.discountRow}>
                <Text style={styles.detailLabel}>{t('cart:discount')}:</Text>
                <TouchableOpacity
                  style={styles.discountButton}
                  onPress={() => {
                    setShowDiscountInput(isDiscountInputVisible ? null : item.productId);
                  }}>
                  <Ionicons name="pricetag-outline" size={16} color={theme.accentDark} />
                  <Text style={styles.discountButtonText}>
                    {t('cart:addDiscount')}
                  </Text>
                </TouchableOpacity>
              </View>

              {isDiscountInputVisible && (
                <View style={styles.discountInputContainer}>
                  <TextInput
                    style={styles.discountInput}
                    placeholder="0.00"
                    value={discountValue}
                    onChangeText={setDiscountValue}
                    keyboardType="decimal-pad"
                  />
                  <TouchableOpacity
                    style={styles.applyDiscountButton}
                    onPress={() => {
                      handleDiscountApply(item.productId);
                    }}>
                    <Text style={styles.applyDiscountText}>{t('cart:apply')}</Text>
                  </TouchableOpacity>
                </View>
              )}
            </View>

            {/* Ürün Detayları */}
            <View style={styles.productDetails}>
              <Text style={styles.detailText}>
                {t('cart:unitPrice')}: €{item.unitPrice.toFixed(2)}
              </Text>
              <Text style={styles.detailText}>
                {t('cart:tax')}: {t(`tax.${item.taxType}`)} (
                {Math.round(getTaxRate(item.taxType) * 100)}%)
              </Text>
              {/* Stock info intentionally hidden from cashier UI. Stock management is handled in admin panel. Kept in code for potential future POS usage. */}
              {/* <Text style={styles.detailText}>
                {t('cart:stock')}: —
              </Text> */}
            </View>

            {/* Kaldır Butonu */}
            <TouchableOpacity
              style={styles.removeButton}
              onPress={() => {
                Alert.alert(t('cart:removeItem'), t('cart:removeItemConfirm'), [
                  { text: t('common.cancel'), style: 'cancel' },
                  {
                    text: t('cart:remove'),
                    style: 'destructive',
                    onPress: () => {
                      // Kaldırma animasyonu
                      Animated.timing(itemAnimation, {
                        toValue: 0,
                        duration: 300,
                        useNativeDriver: true,
                      }).start(() => {
                        onRemoveItem(item.productId);
                      });
                    },
                  },
                ]);
              }}>
              <Ionicons name="trash-outline" size={16} color={theme.errorText} />
              <Text style={styles.removeButtonText}>{t('cart:removeItem')}</Text>
            </TouchableOpacity>
          </Animated.View>
        )}
      </Animated.View>
    );
  };

  const getTaxRate = (taxType: string) => {
    switch (taxType) {
      case 'Reduced':
        return 0.1;
      case 'Special':
        return 0.13;
      default:
        return 0.2;
    }
  };

  return (
    <View style={styles.container}>
      {/* Seçim Modu Toolbar */}
      {isSelectionMode && (
        <Animated.View
          style={[
            styles.selectionToolbar,
            {
              transform: [
                {
                  translateY: slideAnimation.interpolate({
                    inputRange: [0, 1],
                    outputRange: [-50, 0],
                  }),
                },
              ],
            },
          ]}>
          <View style={styles.selectionInfo}>
            <Text style={styles.selectionText}>
              {selectedItems.size} {t('cart:itemsSelected')}
            </Text>
          </View>

          <View style={styles.selectionActions}>
            <TouchableOpacity
              style={styles.bulkActionButton}
              onPress={() => {
                handleBulkAction('increase');
              }}>
              <Ionicons name="add" size={16} color={theme.accentDark} />
            </TouchableOpacity>

            <TouchableOpacity
              style={styles.bulkActionButton}
              onPress={() => {
                handleBulkAction('decrease');
              }}>
              <Ionicons name="remove" size={16} color={theme.warningText} />
            </TouchableOpacity>

            <TouchableOpacity
              style={styles.bulkActionButton}
              onPress={() => {
                handleBulkAction('remove');
              }}>
              <Ionicons name="trash-outline" size={16} color={theme.errorText} />
            </TouchableOpacity>

            <TouchableOpacity style={styles.bulkActionButton} onPress={clearSelection}>
              <Ionicons name="close" size={16} color={theme.textSecondary} />
            </TouchableOpacity>
          </View>
        </Animated.View>
      )}

      {/* Sepet Başlığı - Kompakt */}
      <View style={styles.cartHeader}>
        <View style={styles.cartTitleContainer}>
          <Ionicons name="cart" size={20} color={theme.accentDark} />
          <Text style={styles.cartTitle}>{t('cart:cart')}</Text>
          <Text style={styles.itemCount}>({cart?.items.length})</Text>
        </View>
      </View>

      {/* Sepet Öğeleri - Genişletilmiş Scroll Alanı */}
      <ScrollView
        style={styles.cartItems}
        showsVerticalScrollIndicator
        contentContainerStyle={styles.cartItemsContent}>
        {cart?.items.map((item, index) => renderCartItem(item, index))}
      </ScrollView>

      {/* Sepet Özeti - Kompakt */}
      <View style={styles.cartSummary}>
        <View style={styles.summaryRow}>
          <Text style={styles.summaryLabel}>{t('cart:summary.subtotal')}</Text>
          <Text style={styles.summaryValue}>€{subtotal.toFixed(2)}</Text>
        </View>

        {/* Toplam İndirim */}
        {discountAmount > 0 && (
          <View style={styles.summaryRow}>
            <Text style={styles.summaryLabel}>{t('cart:summary.discount')}</Text>
            <Text style={styles.summaryDiscount}>-€{discountAmount.toFixed(2)}</Text>
          </View>
        )}

        {getTaxDetails().map((taxDetail, index) => (
          <View key={index} style={styles.summaryRow}>
            <Text style={styles.summaryLabel}>
              {t('cart:summary.vatRate', { rate: Math.round(taxDetail.rate * 100) })}
            </Text>
            <Text style={styles.summaryValue}>€{taxDetail.amount.toFixed(2)}</Text>
          </View>
        ))}

        <View style={styles.summaryDivider} />

        <View style={styles.summaryRow}>
          <Text style={styles.summaryLabel}>{t('cart:summary.grandTotal')}</Text>
          <Animated.Text style={[styles.summaryTotal, { transform: [{ scale: totalAnim }] }]}>
            €{totalAmount.toFixed(2)}
          </Animated.Text>
        </View>
      </View>
    </View>
  );
};

const enhancedCartLayout = StyleSheet.create({
  container: { flex: 1 },
  selectionToolbar: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.xs,
    borderBottomWidth: 1,
  },
  selectionInfo: { flex: 1 },
  selectionText: { ...SoftTypography.caption, fontWeight: '600' },
  selectionActions: { flexDirection: 'row', gap: SoftSpacing.xs },
  bulkActionButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  cartHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.xs,
    borderBottomWidth: 1,
  },
  cartTitleContainer: { flexDirection: 'row', alignItems: 'center', gap: SoftSpacing.xs },
  cartTitle: { ...SoftTypography.caption, fontWeight: '600' },
  itemCount: {
    ...SoftTypography.caption,
    paddingHorizontal: SoftSpacing.xs,
    paddingVertical: 1,
    borderRadius: SoftRadius.sm,
  },
  cartItems: { flex: 1 },
  cartItemsContent: { paddingBottom: SoftSpacing.lg },
  cartItem: {
    marginHorizontal: SoftSpacing.xs,
    marginVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.xs,
    borderWidth: 1,
    ...SoftShadows.sm,
  },
  cartItemHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-start',
    marginBottom: SoftSpacing.xs,
  },
  productInfo: { flex: 1, marginRight: SoftSpacing.xs },
  productName: { ...SoftTypography.caption, fontWeight: '600', marginBottom: SoftSpacing.xs },
  productPrice: { ...SoftTypography.priceSmall, fontWeight: '600' },
  discountText: { ...SoftTypography.caption, fontWeight: '600' },
  quantityControls: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    marginTop: SoftSpacing.xs,
  },
  quickQuantityContainer: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.xs,
    marginBottom: SoftSpacing.xs,
  },
  quickQuantityButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.xs,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    borderWidth: 1,
    alignItems: 'center',
    justifyContent: 'center',
  },
  quickQuantityText: { ...SoftTypography.caption, fontWeight: '600' },
  quantityRow: { flexDirection: 'row', alignItems: 'center', flex: 1 },
  quantityButton: {
    width: SoftPosUi.touchTargetMin,
    height: SoftPosUi.touchTargetMin,
    borderRadius: SoftRadius.sm,
    justifyContent: 'center',
    alignItems: 'center',
    borderWidth: 1,
  },
  quantityText: {
    ...SoftTypography.caption,
    marginHorizontal: SoftSpacing.sm,
    minWidth: 16,
    textAlign: 'center',
  },
  expandButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    alignItems: 'center',
    justifyContent: 'center',
  },
  checkbox: {
    width: SoftPosUi.touchTargetMin,
    height: SoftPosUi.touchTargetMin,
    borderRadius: SoftRadius.sm,
    borderWidth: 2,
    justifyContent: 'center',
    alignItems: 'center',
    marginLeft: SoftSpacing.sm,
  },
  expandedDetails: {
    padding: SoftSpacing.xs,
    borderTopWidth: 1,
    marginTop: SoftSpacing.xs,
  },
  detailSection: { marginBottom: SoftSpacing.xs },
  detailLabel: { ...SoftTypography.caption, marginBottom: SoftSpacing.xs },
  notesInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.xs,
    ...SoftTypography.caption,
    minHeight: SoftPosUi.touchTargetMin,
  },
  discountRow: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  discountButton: {
    flexDirection: 'row',
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    borderWidth: 1,
  },
  discountButtonText: { ...SoftTypography.caption, marginLeft: SoftSpacing.xs },
  discountInputContainer: { flexDirection: 'row', marginTop: SoftSpacing.xs },
  discountInput: {
    flex: 1,
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.xs,
    marginRight: SoftSpacing.xs,
    ...SoftTypography.caption,
  },
  applyDiscountButton: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    justifyContent: 'center',
  },
  applyDiscountText: { ...SoftTypography.caption, fontWeight: '600' },
  productDetails: { marginBottom: SoftSpacing.xs },
  detailText: { ...SoftTypography.caption, marginBottom: SoftSpacing.xs },
  removeButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
  },
  removeButtonText: { ...SoftTypography.caption, marginLeft: SoftSpacing.xs },
  cartSummary: { padding: SoftSpacing.sm, borderTopWidth: 1 },
  summaryRow: { flexDirection: 'row', justifyContent: 'space-between', marginBottom: SoftSpacing.xs },
  summaryLabel: { ...SoftTypography.caption },
  summaryValue: { ...SoftTypography.caption },
  summaryTotal: { ...SoftTypography.price, fontWeight: '600' },
  summaryDiscount: { ...SoftTypography.caption, fontWeight: '600' },
  summaryDivider: { height: 1, marginVertical: SoftSpacing.xs },
  emptyCart: { flex: 1, justifyContent: 'center', alignItems: 'center', padding: SoftSpacing.lg },
  emptyCartTitle: { ...SoftTypography.h3, marginTop: SoftSpacing.md },
  emptyCartSubtitle: { ...SoftTypography.caption, textAlign: 'center', marginTop: SoftSpacing.sm },
  emptyCartActions: { marginTop: SoftSpacing.lg },
  loadCartButton: {
    flexDirection: 'row',
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
  },
  loadCartText: { ...SoftTypography.caption, marginLeft: SoftSpacing.sm },
});

function createEnhancedCartColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgCard },
    selectionToolbar: { backgroundColor: theme.accentLight, borderBottomColor: theme.border },
    selectionText: { color: theme.accentDark },
    bulkActionButton: { backgroundColor: theme.bgPrimary },
    cartHeader: { backgroundColor: theme.bgPrimary, borderBottomColor: theme.border },
    cartTitle: { color: theme.textPrimary },
    itemCount: { color: theme.textSecondary, backgroundColor: theme.accentLight },
    cartItem: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    cartItemSelected: { borderColor: theme.accentDark, backgroundColor: theme.bgAccent },
    checkbox: { borderColor: theme.border },
    checkboxSelected: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    productName: { color: theme.textPrimary },
    productPrice: { color: theme.accentDark },
    discountText: { color: theme.successText },
    quickQuantityButton: { backgroundColor: theme.accentLight, borderColor: theme.accentDark },
    quickQuantityButtonActive: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    quickQuantityText: { color: theme.accentDark },
    quickQuantityTextActive: { color: theme.textInverse },
    quantityButton: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    quantityText: { color: theme.textPrimary },
    expandedDetails: { borderTopColor: theme.border },
    detailLabel: { color: theme.textSecondary },
    notesInput: { borderColor: theme.border, color: theme.textPrimary },
    discountButton: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    discountButtonText: { color: theme.accentDark },
    discountInput: { borderColor: theme.border, color: theme.textPrimary },
    applyDiscountButton: { backgroundColor: theme.accentDark },
    applyDiscountText: { color: theme.textInverse },
    detailText: { color: theme.textSecondary },
    removeButton: { backgroundColor: theme.errorBg },
    removeButtonText: { color: theme.errorText },
    cartSummary: { backgroundColor: theme.bgPrimary, borderTopColor: theme.border },
    summaryLabel: { color: theme.textPrimary },
    summaryValue: { color: theme.textPrimary },
    summaryTotal: { color: theme.textPrimary },
    summaryDiscount: { color: theme.successText },
    summaryDivider: { backgroundColor: theme.border },
    emptyCartTitle: { color: theme.textPrimary },
    emptyCartSubtitle: { color: theme.textSecondary },
    loadCartButton: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    loadCartText: { color: theme.accentDark },
  });
}

type EnhancedCartColorStyles = ReturnType<typeof createEnhancedCartColorStyles>;

function composeEnhancedCartStyles(theme: SoftPalette) {
  const colorStyles = createEnhancedCartColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([
    ...Object.keys(enhancedCartLayout),
    ...Object.keys(colorStyles),
  ]);
  for (const key of keys) {
    const layout = (enhancedCartLayout as Record<string, object>)[key];
    const color = (colorStyles as EnhancedCartColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof enhancedCartLayout & EnhancedCartColorStyles;
}

export default EnhancedCart;
