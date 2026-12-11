import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  TextInput,
  Alert,
  ScrollView,
  FlatList,
  Modal,
} from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { Product } from '../services/api/productService';
import { formatUserTime } from '../utils/dateFormatter';

interface OrderItem {
  id: string;
  product: Product;
  quantity: number;
  notes: string;
  status: 'pending' | 'preparing' | 'ready' | 'served' | 'cancelled';
  createdAt: Date;
  updatedAt: Date;
}

interface Order {
  id: string;
  orderNumber: string;
  items: OrderItem[];
  customerName?: string;
  tableNumber?: string;
  status: 'pending' | 'preparing' | 'ready' | 'served' | 'cancelled';
  totalAmount: number;
  notes: string;
  userId?: string; // Siparişi oluşturan kullanıcı
  createdAt: Date;
  updatedAt: Date;
}

interface OrderManagerProps {
  visible: boolean;
  onClose: () => void;
  onOrderComplete: (order: Order) => void;
  onOrderCancel: (orderId: string) => void;
  products: Product[];
  currentUserId?: string;
  currentUserRole?: string;
}

const OrderManager: React.FC<OrderManagerProps> = ({
  visible,
  onClose,
  onOrderComplete,
  onOrderCancel,
  products,
  currentUserId,
  currentUserRole,
}) => {
  const { t } = useTranslation(['orders', 'common', 'products']);
  const theme = useSoftTheme();
  const styles = useMemo(() => composeOrderManagerStyles(theme), [theme]);
  const [orders, setOrders] = useState<Order[]>([]);
  const [selectedOrder, setSelectedOrder] = useState<Order | null>(null);
  const [showNewOrderModal, setShowNewOrderModal] = useState(false);
  const [newOrderItems, setNewOrderItems] = useState<
    { product: Product; quantity: number; notes: string }[]
  >([]);
  const [customerName, setCustomerName] = useState('');
  const [tableNumber, setTableNumber] = useState('');
  const [orderNotes, setOrderNotes] = useState('');

  // Sipariş durumu renkleri
  const getStatusColor = (status: string) => {
    switch (status) {
      case 'pending':
        return theme.warningText;
      case 'preparing':
        return theme.infoText;
      case 'ready':
        return theme.successText;
      case 'served':
        return theme.accentDark;
      case 'cancelled':
        return theme.errorText;
      default:
        return theme.textMuted;
    }
  };

  // Sipariş durumu ikonları
  const getStatusIcon = (status: string) => {
    switch (status) {
      case 'pending':
        return 'time-outline';
      case 'preparing':
        return 'restaurant-outline';
      case 'ready':
        return 'checkmark-circle-outline';
      case 'served':
        return 'checkmark-done-circle-outline';
      case 'cancelled':
        return 'close-circle-outline';
      default:
        return 'help-circle-outline';
    }
  };

  // Yeni sipariş oluştur
  const createNewOrder = () => {
    if (newOrderItems.length === 0) {
      Alert.alert(t('orders:error'), t('orders:no_items'));
      return;
    }

    const newOrder: Order = {
      id: Date.now().toString(),
      orderNumber: `ORD-${Date.now()}`,
      items: newOrderItems.map((item, index) => ({
        id: `${Date.now()}-${index}`,
        product: item.product,
        quantity: item.quantity,
        notes: item.notes,
        status: 'pending',
        createdAt: new Date(),
        updatedAt: new Date(),
      })),
      customerName: customerName || undefined,
      tableNumber: tableNumber || undefined,
      status: 'pending',
      totalAmount: newOrderItems.reduce((sum, item) => sum + item.product.price * item.quantity, 0),
      notes: orderNotes,
      userId: currentUserId, // Siparişi oluşturan kullanıcıyı kaydet
      createdAt: new Date(),
      updatedAt: new Date(),
    };

    setOrders((prev) => [newOrder, ...prev]);
    setShowNewOrderModal(false);
    resetNewOrderForm();
  };

  // Sipariş durumunu güncelle
  const updateOrderStatus = (orderId: string, status: Order['status']) => {
    setOrders((prev) =>
      prev.map((order) => {
        if (order.id === orderId) {
          return {
            ...order,
            status,
            updatedAt: new Date(),
            items: order.items.map((item) => ({
              ...item,
              status: status === 'cancelled' ? 'cancelled' : item.status,
              updatedAt: new Date(),
            })),
          };
        }
        return order;
      })
    );
  };

  // Sipariş öğesi durumunu güncelle
  const updateOrderItemStatus = (orderId: string, itemId: string, status: OrderItem['status']) => {
    setOrders((prev) =>
      prev.map((order) => {
        if (order.id === orderId) {
          return {
            ...order,
            items: order.items.map((item) => {
              if (item.id === itemId) {
                return { ...item, status, updatedAt: new Date() };
              }
              return item;
            }),
            updatedAt: new Date(),
          };
        }
        return order;
      })
    );
  };

  // Siparişi tamamla
  const completeOrder = (order: Order) => {
    Alert.alert(t('orders:complete_title'), t('orders:complete_message'), [
      { text: t('common:cancel'), style: 'cancel' },
      {
        text: t('orders:complete'),
        onPress: () => {
          updateOrderStatus(order.id, 'served');
          onOrderComplete(order);
          setSelectedOrder(null);
        },
      },
    ]);
  };

  // Siparişi iptal et
  const cancelOrder = (orderId: string) => {
    Alert.alert(t('orders:cancel_title'), t('orders:cancel_message'), [
      { text: t('common:cancel'), style: 'cancel' },
      {
        text: t('orders:cancel_confirm'),
        style: 'destructive',
        onPress: () => {
          updateOrderStatus(orderId, 'cancelled');
          onOrderCancel(orderId);
        },
      },
    ]);
  };

  // Yeni sipariş formunu sıfırla
  const resetNewOrderForm = () => {
    setNewOrderItems([]);
    setCustomerName('');
    setTableNumber('');
    setOrderNotes('');
  };

  // Sepete ürün ekle
  const addItemToNewOrder = (product: Product) => {
    const existingItem = newOrderItems.find((item) => item.product.id === product.id);
    if (existingItem) {
      setNewOrderItems((prev) =>
        prev.map((item) =>
          item.product.id === product.id ? { ...item, quantity: item.quantity + 1 } : item
        )
      );
    } else {
      setNewOrderItems((prev) => [...prev, { product, quantity: 1, notes: '' }]);
    }
  };

  // Sepetten ürün çıkar
  const removeItemFromNewOrder = (productId: string) => {
    setNewOrderItems((prev) => prev.filter((item) => item.product.id !== productId));
  };

  // Ürün miktarını güncelle
  const updateItemQuantity = (productId: string, quantity: number) => {
    if (quantity <= 0) {
      removeItemFromNewOrder(productId);
    } else {
      setNewOrderItems((prev) =>
        prev.map((item) => (item.product.id === productId ? { ...item, quantity } : item))
      );
    }
  };

  // Ürün notunu güncelle
  const updateItemNotes = (productId: string, notes: string) => {
    setNewOrderItems((prev) =>
      prev.map((item) => (item.product.id === productId ? { ...item, notes } : item))
    );
  };

  // Sipariş listesi render
  const renderOrderItem = ({ item: order }: { item: Order }) => (
    <TouchableOpacity
      style={styles.orderCard}
      onPress={() => {
        setSelectedOrder(order);
      }}>
      <View style={styles.orderHeader}>
        <Text style={styles.orderNumber}>{order.orderNumber}</Text>
        <View style={[styles.statusBadge, { backgroundColor: getStatusColor(order.status) }]}>
          <Ionicons name={getStatusIcon(order.status)} size={16} color={theme.textInverse} />
          <Text style={styles.statusText}>{t(`orders:status.${order.status}`)}</Text>
        </View>
      </View>

      <View style={styles.orderInfo}>
        <Text style={styles.orderTime}>
          {formatUserTime(order.createdAt) || '—'}
        </Text>
        {order.customerName && <Text style={styles.customerName}>{order.customerName}</Text>}
        {order.tableNumber && (
          <Text style={styles.tableNumber}>
            {t('orders:table')} {order.tableNumber}
          </Text>
        )}
      </View>

      <View style={styles.orderItems}>
        {order.items.slice(0, 2).map((item) => (
          <Text key={item.id} style={styles.orderItemText}>
            {item.quantity}x {item.product.name}
          </Text>
        ))}
        {order.items.length > 2 && (
          <Text style={styles.moreItemsText}>
            +{order.items.length - 2} {t('orders:more_items')}
          </Text>
        )}
      </View>

      <View style={styles.orderFooter}>
        <Text style={styles.orderTotal}>{order.totalAmount.toFixed(2)}€</Text>
        <View style={styles.orderActions}>
          {order.status === 'ready' && (
            <TouchableOpacity
              style={[styles.actionButton, styles.completeButton]}
              onPress={() => {
                completeOrder(order);
              }}>
              <Ionicons name="checkmark" size={16} color={theme.textInverse} />
            </TouchableOpacity>
          )}
          {order.status !== 'cancelled' && order.status !== 'served' && (
            <TouchableOpacity
              style={[styles.actionButton, styles.cancelButton]}
              onPress={() => {
                cancelOrder(order.id);
              }}>
              <Ionicons name="close" size={16} color={theme.textInverse} />
            </TouchableOpacity>
          )}
        </View>
      </View>
    </TouchableOpacity>
  );

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="pageSheet"
      onRequestClose={onClose}>
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <Text style={styles.title}>{t('orders:manager')}</Text>
          <View style={styles.headerActions}>
            <TouchableOpacity
              style={styles.newOrderButton}
              onPress={() => {
                setShowNewOrderModal(true);
              }}>
              <Ionicons name="add" size={20} color={theme.textInverse} />
              <Text style={styles.newOrderButtonText}>{t('orders:new')}</Text>
            </TouchableOpacity>
            <TouchableOpacity onPress={onClose} style={styles.closeButton}>
              <Ionicons name="close" size={24} color={theme.textPrimary} />
            </TouchableOpacity>
          </View>
        </View>

        {/* Sipariş Listesi */}
        <FlatList
          data={orders.filter((order) => {
            // SuperAdmin tüm siparişleri görebilir
            if (currentUserRole === 'admin') {
              return order.status !== 'served';
            }
            // Normal kullanıcı sadece kendi siparişlerini görebilir
            return order.userId === currentUserId && order.status !== 'served';
          })}
          renderItem={renderOrderItem}
          keyExtractor={(item) => item.id}
          style={styles.orderList}
          showsVerticalScrollIndicator={false}
          ListEmptyComponent={
            <View style={styles.emptyState}>
              <Ionicons name="restaurant-outline" size={48} color={theme.textSecondary} />
              <Text style={styles.emptyStateText}>
                {currentUserRole === 'admin' ? t('orders:no_orders') : t('orders:no_my_orders')}
              </Text>
            </View>
          }
        />

        {/* Yeni Sipariş Modal */}
        <Modal visible={showNewOrderModal} animationType="slide" presentationStyle="pageSheet">
          <View style={styles.newOrderContainer}>
            <View style={styles.newOrderHeader}>
              <Text style={styles.newOrderTitle}>{t('orders:create_new')}</Text>
              <TouchableOpacity
                onPress={() => {
                  setShowNewOrderModal(false);
                }}>
                <Ionicons name="close" size={24} color={theme.textPrimary} />
              </TouchableOpacity>
            </View>

            <ScrollView style={styles.newOrderContent}>
              {/* Müşteri Bilgileri */}
              <View style={styles.customerSection}>
                <Text style={styles.sectionTitle}>{t('orders:customer_info')}</Text>
                <TextInput
                  style={styles.input}
                  placeholder={t('orders:customer_name_placeholder')}
                  value={customerName}
                  onChangeText={setCustomerName}
                />
                <TextInput
                  style={styles.input}
                  placeholder={t('orders:table_number_placeholder')}
                  value={tableNumber}
                  onChangeText={setTableNumber}
                  keyboardType="numeric"
                />
              </View>

              {/* Ürün Seçimi */}
              <View style={styles.productsSection}>
                <Text style={styles.sectionTitle}>{t('orders:select_products')}</Text>
                <View style={styles.productsGrid}>
                  {products.map((product) => (
                    <TouchableOpacity
                      key={product.id}
                      style={styles.productButton}
                      onPress={() => {
                        addItemToNewOrder(product);
                      }}>
                      <Text style={styles.productButtonText}>{product.name}</Text>
                      <Text style={styles.productButtonPrice}>{product.price.toFixed(2)}€</Text>
                    </TouchableOpacity>
                  ))}
                </View>
              </View>

              {/* Seçilen Ürünler */}
              {newOrderItems.length > 0 && (
                <View style={styles.selectedItemsSection}>
                  <Text style={styles.sectionTitle}>{t('orders:selected_items')}</Text>
                  {newOrderItems.map((item, index) => (
                    <View key={`${item.product.id}-${index}`} style={styles.selectedItem}>
                      <View style={styles.selectedItemInfo}>
                        <Text style={styles.selectedItemName}>{item.product.name}</Text>
                        <Text style={styles.selectedItemPrice}>
                          {(item.product.price * item.quantity).toFixed(2)}€
                        </Text>
                      </View>
                      <View style={styles.selectedItemActions}>
                        <TouchableOpacity
                          style={styles.quantityButton}
                          onPress={() => {
                            updateItemQuantity(item.product.id, item.quantity - 1);
                          }}>
                          <Ionicons name="remove" size={16} color={theme.textPrimary} />
                        </TouchableOpacity>
                        <Text style={styles.quantityText}>{item.quantity}</Text>
                        <TouchableOpacity
                          style={styles.quantityButton}
                          onPress={() => {
                            updateItemQuantity(item.product.id, item.quantity + 1);
                          }}>
                          <Ionicons name="add" size={16} color={theme.textPrimary} />
                        </TouchableOpacity>
                      </View>
                      <TextInput
                        style={styles.notesInput}
                        placeholder={t('orders:item_notes_placeholder')}
                        value={item.notes}
                        onChangeText={(notes) => {
                          updateItemNotes(item.product.id, notes);
                        }}
                      />
                    </View>
                  ))}
                </View>
              )}

              {/* Sipariş Notları */}
              <View style={styles.notesSection}>
                <Text style={styles.sectionTitle}>{t('orders:order_notes')}</Text>
                <TextInput
                  style={[styles.input, styles.notesTextArea]}
                  placeholder={t('orders:order_notes_placeholder')}
                  value={orderNotes}
                  onChangeText={setOrderNotes}
                  multiline
                  numberOfLines={3}
                />
              </View>
            </ScrollView>

            {/* Onay Butonu */}
            <View style={styles.newOrderFooter}>
              <TouchableOpacity
                style={[
                  styles.createOrderButton,
                  newOrderItems.length === 0 && styles.createOrderButtonDisabled,
                ]}
                onPress={createNewOrder}
                disabled={newOrderItems.length === 0}>
                <Ionicons name="checkmark" size={20} color={theme.textInverse} />
                <Text style={styles.createOrderButtonText}>{t('orders:create')}</Text>
              </TouchableOpacity>
            </View>
          </View>
        </Modal>
      </View>
    </Modal>
  );
};

const orderManagerLayout = StyleSheet.create({
  container: { flex: 1 },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderBottomWidth: 1,
  },
  title: { ...SoftTypography.h2 },
  headerActions: { flexDirection: 'row', alignItems: 'center', gap: SoftSpacing.sm },
  newOrderButton: {
    flexDirection: 'row',
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.xs,
  },
  newOrderButtonText: { ...SoftTypography.label },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    alignItems: 'center',
    justifyContent: 'center',
  },
  orderList: { flex: 1, padding: SoftSpacing.md },
  orderCard: {
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.md,
    borderWidth: 1,
  },
  orderHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
  },
  orderNumber: { ...SoftTypography.h3 },
  statusBadge: {
    flexDirection: 'row',
    alignItems: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    gap: SoftSpacing.xs,
  },
  statusText: { ...SoftTypography.caption, fontWeight: 'bold' },
  orderInfo: { flexDirection: 'row', alignItems: 'center', gap: SoftSpacing.md, marginBottom: SoftSpacing.sm },
  orderTime: { ...SoftTypography.bodySmall },
  customerName: { ...SoftTypography.bodySmall, fontWeight: '600' },
  tableNumber: { ...SoftTypography.bodySmall },
  orderItems: { marginBottom: SoftSpacing.sm },
  orderItemText: { ...SoftTypography.bodySmall },
  moreItemsText: { ...SoftTypography.caption, fontStyle: 'italic' },
  orderFooter: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  orderTotal: { ...SoftTypography.h3, fontWeight: 'bold' },
  orderActions: { flexDirection: 'row', gap: SoftSpacing.xs },
  actionButton: {
    width: SoftPosUi.touchTargetMin,
    height: SoftPosUi.touchTargetMin,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  emptyState: { flex: 1, alignItems: 'center', justifyContent: 'center', paddingVertical: SoftSpacing.xxl },
  emptyStateText: { ...SoftTypography.body, marginTop: SoftSpacing.md },
  newOrderContainer: { flex: 1 },
  newOrderHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderBottomWidth: 1,
  },
  newOrderTitle: { ...SoftTypography.h2 },
  newOrderContent: { flex: 1, padding: SoftSpacing.md },
  newOrderFooter: { padding: SoftSpacing.md, borderTopWidth: 1 },
  customerSection: { marginBottom: SoftSpacing.lg },
  productsSection: { marginBottom: SoftSpacing.lg },
  selectedItemsSection: { marginBottom: SoftSpacing.lg },
  notesSection: { marginBottom: SoftSpacing.lg },
  sectionTitle: { ...SoftTypography.h3, marginBottom: SoftSpacing.sm },
  input: {
    borderWidth: 1,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.h3,
  },
  notesTextArea: { height: 80, textAlignVertical: 'top' },
  productsGrid: { flexDirection: 'row', flexWrap: 'wrap', gap: SoftSpacing.sm },
  productButton: {
    flex: 1,
    minWidth: '45%',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    borderWidth: 1,
    borderRadius: SoftRadius.md,
    alignItems: 'center',
  },
  productButtonText: { ...SoftTypography.body, fontWeight: '600', textAlign: 'center' },
  productButtonPrice: { ...SoftTypography.bodySmall, marginTop: SoftSpacing.xs },
  selectedItem: {
    borderWidth: 1,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
  },
  selectedItemInfo: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
  },
  selectedItemName: { ...SoftTypography.body, fontWeight: '600' },
  selectedItemPrice: { ...SoftTypography.body, fontWeight: 'bold' },
  selectedItemActions: { flexDirection: 'row', alignItems: 'center', gap: SoftSpacing.sm, marginBottom: SoftSpacing.sm },
  quantityButton: {
    width: SoftPosUi.touchTargetMin,
    height: SoftPosUi.touchTargetMin,
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  quantityText: { ...SoftTypography.body, fontWeight: 'bold', minWidth: 30, textAlign: 'center' },
  notesInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.sm,
    ...SoftTypography.priceSmall,
  },
  createOrderButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.sm,
  },
  createOrderButtonText: { ...SoftTypography.label, fontWeight: 'bold' },
});

function createOrderManagerColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { borderBottomColor: theme.border },
    title: { color: theme.textPrimary },
    newOrderButton: { backgroundColor: theme.accentDark },
    newOrderButtonText: { color: theme.textInverse },
    orderCard: { backgroundColor: theme.bgCard, borderColor: theme.border },
    orderNumber: { color: theme.textPrimary },
    statusText: { color: theme.textInverse },
    orderTime: { color: theme.textSecondary },
    customerName: { color: theme.textPrimary },
    tableNumber: { color: theme.textSecondary },
    orderItemText: { color: theme.textPrimary },
    moreItemsText: { color: theme.textSecondary },
    orderTotal: { color: theme.textPrimary },
    completeButton: { backgroundColor: theme.successText },
    cancelButton: { backgroundColor: theme.errorText },
    emptyStateText: { color: theme.textSecondary },
    newOrderContainer: { backgroundColor: theme.bgPrimary },
    newOrderHeader: { borderBottomColor: theme.border },
    newOrderTitle: { color: theme.textPrimary },
    newOrderFooter: { borderTopColor: theme.border },
    sectionTitle: { color: theme.textPrimary },
    input: { borderColor: theme.border, color: theme.textPrimary },
    productButton: { borderColor: theme.border },
    productButtonText: { color: theme.textPrimary },
    productButtonPrice: { color: theme.textSecondary },
    selectedItem: { borderColor: theme.border },
    selectedItemName: { color: theme.textPrimary },
    selectedItemPrice: { color: theme.textPrimary },
    quantityButton: { borderColor: theme.border },
    quantityText: { color: theme.textPrimary },
    notesInput: { borderColor: theme.border, color: theme.textPrimary },
    createOrderButton: { backgroundColor: theme.accentDark },
    createOrderButtonDisabled: { backgroundColor: theme.border },
    createOrderButtonText: { color: theme.textInverse },
  });
}

type OrderManagerColorStyles = ReturnType<typeof createOrderManagerColorStyles>;

function composeOrderManagerStyles(theme: SoftPalette) {
  const colorStyles = createOrderManagerColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(orderManagerLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (orderManagerLayout as Record<string, object>)[key];
    const color = (colorStyles as OrderManagerColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof orderManagerLayout & OrderManagerColorStyles;
}

export default OrderManager;
