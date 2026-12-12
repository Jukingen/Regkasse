import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  ScrollView,
  Modal,
  Alert,
  Vibration,
  TextInput,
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
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useTableOrdersRecoveryOptimized } from '../hooks/useTableOrdersRecoveryOptimized';
import { formatUserTime } from '../utils/dateFormatter';

interface TableOrder {
  id: string;
  tableNumber: string;
  items: {
    productId: string;
    productName: string;
    quantity: number;
    price: number;
    notes?: string;
  }[];
  total: number;
  status: 'pending' | 'preparing' | 'ready' | 'served';
  createdAt: Date;
  customerName?: string;
  notes?: string;
}

interface Table {
  number: string;
  status: 'empty' | 'occupied' | 'reserved' | 'cleaning';
  currentOrder?: TableOrder;
  customerName?: string;
  startTime?: Date;
  lastOrderTime?: Date;
  totalPaid?: number;
  orderHistory?: TableOrder[];
}

interface TableManagerProps {
  visible: boolean;
  onClose: () => void;
  onTableSelect: (tableNumber: string, tableOrder?: TableOrder) => void;
  onOrderComplete: (orderId: string) => void;
  selectedTable?: string | null;
  tableOrders?: { [tableNumber: string]: any[] }; // Güncel sipariş verileri
}

const TableManager: React.FC<TableManagerProps> = ({
  visible,
  onClose,
  onTableSelect,
  onOrderComplete,
  selectedTable,
  tableOrders = {},
}) => {
  const { t: _t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => composeTableManagerStyles(theme), [theme]);
  const { isRecoveryCompleted, recoveryData, getOrderForTable, hasActiveOrders } =
    useTableOrdersRecoveryOptimized();
  const [tables, setTables] = useState<Table[]>([]);
  const [showCustomerInput, setShowCustomerInput] = useState(false);
  const [editingTable, setEditingTable] = useState<string | null>(null);
  const [customerName, setCustomerName] = useState('');

  // Basit masa durumu yönetimi
  useEffect(() => {
    const demoTables: Table[] = [
      { number: '1', status: 'empty' },
      { number: '2', status: 'empty' },
      {
        number: '3',
        status: 'occupied',
        customerName: 'Maria Schmidt',
        startTime: new Date(Date.now() - 15 * 60 * 1000),
      },
      { number: '4', status: 'reserved', customerName: 'Reserviert' },
      { number: '5', status: 'empty' },
      {
        number: '6',
        status: 'occupied',
        customerName: 'Peter Weber',
        startTime: new Date(Date.now() - 45 * 60 * 1000),
      },
      { number: '7', status: 'empty' },
      {
        number: '8',
        status: 'occupied',
        customerName: 'Anna Fischer',
        startTime: new Date(Date.now() - 20 * 60 * 1000),
      },
      { number: '9', status: 'empty' },
      { number: '10', status: 'reserved', customerName: 'Reserviert' },
    ];

    // Masaları güncel siparişlerle güncelle - önce local tableOrders, sonra recovery data
    const tablesWithOrders = demoTables.map((table) => {
      const currentTableOrders = tableOrders[table.number] || [];
      const tableNum = parseInt(table.number, 10);

      // Local sipariş varsa o öncelikli
      if (currentTableOrders.length > 0) {
        // Güncel siparişlerden toplam hesapla
        const total = currentTableOrders.reduce((sum, item) => {
          const price = item.product?.price ?? item.price;
          return sum + price * item.quantity;
        }, 0);

        safeLog(
          `Masa ${table.number} - Toplam: €${total.toFixed(2)}, Ürün sayısı: ${currentTableOrders.length}`
        );

        const updatedOrder: TableOrder = {
          id: `order-${table.number}`,
          tableNumber: table.number,
          items: currentTableOrders.map((item: any) => ({
            productId: item.product?.id ?? item.productId,
            productName: item.product?.name ?? item.productName,
            quantity: item.quantity,
            price: item.product?.price ?? item.price,
            notes: item.notes,
          })),
          total,
          status: 'pending',
          createdAt: table.startTime || new Date(),
          customerName: table.customerName,
          notes: 'Aktualisiert',
        };

        return {
          ...table,
          currentOrder: updatedOrder,
          status: 'occupied' as const,
        };
      }

      // Recovery data'dan sipariş varsa onu kullan (F5 sonrası)
      if (isRecoveryCompleted && recoveryData) {
        const recoveryOrder = getOrderForTable(tableNum);
        if (recoveryOrder && recoveryOrder.itemCount > 0) {
          safeLog(
            `🔄 Recovery: Masa ${table.number} - Toplam: €${recoveryOrder.totalAmount.toFixed(2)}, Ürün sayısı: ${recoveryOrder.itemCount}`
          );

          const currentOrder: TableOrder = {
            id: recoveryOrder.cartId,
            tableNumber: table.number,
            items: recoveryOrder.items.map(
              (item: {
                productId: string;
                productName: string;
                quantity: number;
                price: number;
                notes?: string;
              }) => ({
                productId: item.productId,
                productName: item.productName,
                quantity: item.quantity,
                price: item.price,
                notes: item.notes,
              })
            ),
            total: recoveryOrder.totalAmount,
            status: 'pending', // Status mapping yapılabilir
            createdAt: new Date(recoveryOrder.createdAt),
            customerName: recoveryOrder.customerName || table.customerName,
            notes: 'Wiederhergestellt nach F5',
          };

          return {
            ...table,
            status: 'occupied' as const,
            currentOrder,
            customerName: recoveryOrder.customerName || table.customerName,
          };
        }
      }

      // Boş masa
      return {
        ...table,
        currentOrder: undefined,
        status: 'empty' as const,
      };
    });

    setTables(tablesWithOrders);

    // Recovery tamamlandığında kullanıcıya bildirim göster
    if (isRecoveryCompleted && hasActiveOrders) {
      safeLog(
        `✅ Recovery completed: ${recoveryData?.totalActiveTables} active table orders restored`
      );
    }
  }, [tableOrders, isRecoveryCompleted, recoveryData, getOrderForTable, hasActiveOrders]);

  const getTableStatusColor = (status: string) => {
    switch (status) {
      case 'empty':
        return theme.successText;
      case 'occupied':
        return theme.warningText;
      case 'reserved':
        return theme.infoText;
      case 'cleaning':
        return theme.textMuted;
      default:
        return theme.textMuted;
    }
  };

  const getTableStatusText = (status: string) => {
    switch (status) {
      case 'empty':
        return 'Frei';
      case 'occupied':
        return 'Besetzt';
      case 'reserved':
        return 'Reserviert';
      case 'cleaning':
        return 'Reinigung';
      default:
        return 'Unbekannt';
    }
  };

  const getOrderStatusColor = (status: string) => {
    switch (status) {
      case 'pending':
        return theme.warningText;
      case 'preparing':
        return theme.infoText;
      case 'ready':
        return theme.successText;
      case 'served':
        return theme.textMuted;
      default:
        return theme.textMuted;
    }
  };

  const getOrderStatusText = (status: string) => {
    switch (status) {
      case 'pending':
        return 'Wartend';
      case 'preparing':
        return 'Zubereitung';
      case 'ready':
        return 'Bereit';
      case 'served':
        return 'Serviert';
      default:
        return 'Unbekannt';
    }
  };

  const handleTablePress = (table: Table) => {
    Vibration.vibrate(25);

    // Eğer masada güncel sipariş varsa onu kullan, yoksa tableOrders'dan al
    if (table.currentOrder) {
      onTableSelect(table.number, table.currentOrder);
    } else {
      // tableOrders'dan güncel siparişleri al
      const currentTableOrders = tableOrders[table.number] || [];
      if (currentTableOrders.length > 0) {
        // CartItem formatından TableOrder formatına dönüştür
        const total = currentTableOrders.reduce((sum, item) => {
          const price = item.product ? item.product.price : item.price;
          return sum + price * item.quantity;
        }, 0);

        const tableOrder: TableOrder = {
          id: `order-${table.number}`,
          tableNumber: table.number,
          items: currentTableOrders.map((item) => ({
            productId: item.product ? item.product.id : item.productId,
            productName: item.product ? item.product.name : item.productName,
            quantity: item.quantity,
            price: item.product ? item.product.price : item.price,
            notes: item.notes,
          })),
          total,
          status: 'pending',
          createdAt: table.startTime || new Date(),
          customerName: table.customerName,
          notes: 'Aktualisiert',
        };

        onTableSelect(table.number, tableOrder);
      } else {
        onTableSelect(table.number, undefined);
      }
    }
  };

  const handleQuickAction = (action: string, tableNumber: string) => {
    Vibration.vibrate(25);

    switch (action) {
      case 'clear':
        Alert.alert(
          'Masa Temizle',
          `Tisch ${tableNumber} temizlendi olarak işaretlemek istediğinizden emin misiniz?`,
          [
            { text: 'İptal', style: 'cancel' },
            {
              text: 'Temizle',
              onPress: () => {
                setTables((prev) =>
                  prev.map((table) =>
                    table.number === tableNumber
                      ? {
                          ...table,
                          status: 'cleaning',
                          customerName: undefined,
                          startTime: undefined,
                          currentOrder: undefined,
                          lastOrderTime: table.lastOrderTime,
                          totalPaid: table.totalPaid,
                          orderHistory: table.orderHistory,
                        }
                      : table
                  )
                );

                // 5 saniye sonra masayı boş olarak işaretle
                setTimeout(() => {
                  setTables((prev) =>
                    prev.map((table) =>
                      table.number === tableNumber ? { ...table, status: 'empty' } : table
                    )
                  );
                }, 5000);
              },
            },
          ]
        );
        break;

      case 'reserve':
        Alert.alert(
          'Rezervasyon',
          `Tisch ${tableNumber} için rezervasyon eklemek istediğinizden emin misiniz?`,
          [
            { text: 'İptal', style: 'cancel' },
            {
              text: 'Rezerve Et',
              onPress: () => {
                setTables((prev) =>
                  prev.map((table) =>
                    table.number === tableNumber
                      ? { ...table, status: 'reserved', customerName: 'Reserviert' }
                      : table
                  )
                );
              },
            },
          ]
        );
        break;

      case 'customer':
        setEditingTable(tableNumber);
        setCustomerName('');
        setShowCustomerInput(true);
        break;

      case 'status':
        Alert.alert('Sipariş Durumu', `Tisch ${tableNumber} sipariş durumunu seçin:`, [
          { text: 'İptal', style: 'cancel' },
          {
            text: 'Wartend',
            onPress: () => {
              updateOrderStatus(tableNumber, 'pending');
            },
          },
          {
            text: 'Zubereitung',
            onPress: () => {
              updateOrderStatus(tableNumber, 'preparing');
            },
          },
          {
            text: 'Bereit',
            onPress: () => {
              updateOrderStatus(tableNumber, 'ready');
            },
          },
          {
            text: 'Serviert',
            onPress: () => {
              updateOrderStatus(tableNumber, 'served');
            },
          },
        ]);
        break;
    }
  };

  const updateOrderStatus = (
    tableNumber: string,
    status: 'pending' | 'preparing' | 'ready' | 'served'
  ) => {
    setTables((prev) =>
      prev.map((table) =>
        table.number === tableNumber && table.currentOrder
          ? {
              ...table,
              currentOrder: {
                ...table.currentOrder,
                status,
              },
            }
          : table
      )
    );
  };

  const handleOrderComplete = (orderId: string) => {
    Alert.alert(
      'Sipariş Tamamlandı',
      'Bu siparişi tamamlandı olarak işaretlemek istediğinizden emin misiniz?',
      [
        { text: 'İptal', style: 'cancel' },
        {
          text: 'Tamamla',
          onPress: () => {
            onOrderComplete(orderId);
            Vibration.vibrate(25);
          },
        },
      ]
    );
  };

  const formatTime = (date: Date) => formatUserTime(date) || '—';

  const getElapsedTime = (startTime: Date) => {
    const elapsed = Date.now() - startTime.getTime();
    const minutes = Math.floor(elapsed / (1000 * 60));
    return `${minutes} Min`;
  };

  const getLastOrderTime = (lastOrderTime: Date) => {
    const elapsed = Date.now() - lastOrderTime.getTime();
    const minutes = Math.floor(elapsed / (1000 * 60));
    return `${minutes} Min`;
  };

  // Müşteri adı kaydetme işlemi
  const handleSaveCustomerName = () => {
    if (customerName && customerName.trim() && editingTable) {
      setTables((prev) =>
        prev.map((table) =>
          table.number === editingTable ? { ...table, customerName: customerName.trim() } : table
        )
      );
    }
    setShowCustomerInput(false);
    setEditingTable(null);
    setCustomerName('');
  };

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="pageSheet"
      onRequestClose={onClose}>
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <Text style={styles.title}>Tisch Verwaltung</Text>
          <TouchableOpacity style={styles.closeButton} onPress={onClose}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </TouchableOpacity>
        </View>

        {/* Masa Grid */}
        <ScrollView style={styles.content}>
          <View style={styles.tableGrid}>
            {tables.map((table) => (
              <View
                key={table.number}
                style={[
                  styles.tableCard,
                  { borderColor: getTableStatusColor(table.status) },
                  selectedTable === table.number && styles.selectedTableCard,
                ]}>
                <TouchableOpacity
                  style={styles.tableContent}
                  onPress={() => {
                    handleTablePress(table);
                  }}>
                  <View style={styles.tableHeader}>
                    <Text style={styles.tableNumber}>Tisch {table.number}</Text>
                    <View
                      style={[
                        styles.statusIndicator,
                        { backgroundColor: getTableStatusColor(table.status) },
                      ]}
                    />
                  </View>

                  <Text style={styles.tableStatus}>{getTableStatusText(table.status)}</Text>

                  {table.customerName && (
                    <Text style={styles.customerName} numberOfLines={1}>
                      {table.customerName}
                    </Text>
                  )}

                  {table.startTime && (
                    <Text style={styles.startTime}>
                      {formatTime(table.startTime)} ({getElapsedTime(table.startTime)})
                    </Text>
                  )}

                  {table.lastOrderTime && (
                    <Text style={styles.lastOrderTime}>
                      Letzte Bestellung: {formatTime(table.lastOrderTime)} (
                      {getLastOrderTime(table.lastOrderTime)})
                    </Text>
                  )}

                  {table.totalPaid && table.totalPaid > 0 && (
                    <Text style={styles.totalPaid}>
                      Gesamt bezahlt: €{table.totalPaid.toFixed(2)}
                    </Text>
                  )}

                  {table.currentOrder && (
                    <View style={styles.tableOrderInfo}>
                      <Text style={styles.tableOrderTotal}>
                        €{table.currentOrder.total.toFixed(2)}
                      </Text>
                      <View
                        style={[
                          styles.orderStatus,
                          { backgroundColor: getOrderStatusColor(table.currentOrder.status) },
                        ]}>
                        <Text style={styles.orderStatusText}>
                          {getOrderStatusText(table.currentOrder.status)}
                        </Text>
                      </View>
                    </View>
                  )}
                </TouchableOpacity>

                {/* Hızlı Aksiyon Butonları */}
                <View style={styles.quickActions}>
                  {/* Masa Temizle */}
                  {table.status === 'occupied' && (
                    <TouchableOpacity
                      style={[styles.quickActionButton, styles.clearButton]}
                      onPress={() => {
                        handleQuickAction('clear', table.number);
                      }}>
                      <Ionicons name="trash-outline" size={16} color={theme.textInverse} />
                    </TouchableOpacity>
                  )}

                  {/* Rezervasyon */}
                  {table.status === 'empty' && (
                    <TouchableOpacity
                      style={[styles.quickActionButton, styles.reserveButton]}
                      onPress={() => {
                        handleQuickAction('reserve', table.number);
                      }}>
                      <Ionicons name="calendar-outline" size={16} color={theme.textInverse} />
                    </TouchableOpacity>
                  )}

                  {/* Müşteri Adı */}
                  {table.status === 'occupied' && (
                    <TouchableOpacity
                      style={[styles.quickActionButton, styles.customerButton]}
                      onPress={() => {
                        handleQuickAction('customer', table.number);
                      }}>
                      <Ionicons name="person-outline" size={16} color={theme.textInverse} />
                    </TouchableOpacity>
                  )}

                  {/* Sipariş Durumu */}
                  {table.currentOrder && (
                    <TouchableOpacity
                      style={[styles.quickActionButton, styles.statusButton]}
                      onPress={() => {
                        handleQuickAction('status', table.number);
                      }}>
                      <Ionicons name="time-outline" size={16} color={theme.textInverse} />
                    </TouchableOpacity>
                  )}
                </View>
              </View>
            ))}
          </View>
        </ScrollView>

        {/* Müşteri Adı Giriş Modal */}
        <Modal
          visible={showCustomerInput}
          transparent
          animationType="fade"
          onRequestClose={() => {
            setShowCustomerInput(false);
          }}>
          <View style={styles.customerInputOverlay}>
            <View style={styles.customerInputContainer}>
              <Text style={styles.customerInputTitle}>Tisch {editingTable} - Müşteri Adı</Text>

              <TextInput
                style={styles.customerInputField}
                placeholder="Müşteri adını girin..."
                value={customerName}
                onChangeText={setCustomerName}
                autoFocus
              />

              <View style={styles.customerInputActions}>
                <TouchableOpacity
                  style={[styles.customerInputButton, styles.cancelButton]}
                  onPress={() => {
                    setShowCustomerInput(false);
                    setEditingTable(null);
                    setCustomerName('');
                  }}>
                  <Text style={styles.cancelButtonText}>İptal</Text>
                </TouchableOpacity>

                <TouchableOpacity
                  style={[styles.customerInputButton, styles.saveButton]}
                  onPress={handleSaveCustomerName}>
                  <Text style={styles.saveButtonText}>Kaydet</Text>
                </TouchableOpacity>
              </View>
            </View>
          </View>
        </Modal>
      </View>
    </Modal>
  );
};

const tableManagerLayout = StyleSheet.create({
  container: { flex: 1 },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
  },
  title: { ...SoftTypography.h2 },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    alignItems: 'center',
    justifyContent: 'center',
  },
  content: { flex: 1, padding: SoftSpacing.md },
  tableGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    justifyContent: 'space-between',
    gap: SoftSpacing.md,
  },
  tableCard: {
    width: '48%',
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    borderWidth: 2,
    minHeight: 140,
    ...SoftShadows.sm,
  },
  tableHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
  },
  tableNumber: { ...SoftTypography.h3, fontWeight: '600' },
  statusIndicator: {
    width: SoftPosUi.statusIndicatorSize,
    height: SoftPosUi.statusIndicatorSize,
    borderRadius: SoftPosUi.statusIndicatorSize / 2,
  },
  tableStatus: { ...SoftTypography.caption, marginBottom: SoftSpacing.xs },
  customerName: { ...SoftTypography.bodySmall, fontWeight: '500', marginBottom: SoftSpacing.xs },
  startTime: { ...SoftTypography.caption, marginBottom: SoftSpacing.sm },
  tableOrderInfo: { flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center' },
  tableOrderTotal: { ...SoftTypography.bodySmall, fontWeight: '600' },
  orderStatus: {
    paddingHorizontal: SoftSpacing.xs,
    paddingVertical: 2,
    borderRadius: SoftRadius.sm,
  },
  orderStatusText: { ...SoftTypography.caption, fontWeight: '600' },
  orderDetailsContainer: { flex: 1 },
  orderDetailsHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
  },
  orderDetailsTitle: { ...SoftTypography.h2 },
  orderDetailsContent: { flex: 1, padding: SoftSpacing.lg },
  orderInfo: { padding: SoftSpacing.md, borderRadius: SoftRadius.md, marginBottom: SoftSpacing.lg },
  orderInfoText: { ...SoftTypography.body, marginBottom: SoftSpacing.xs },
  orderInfoLabel: { fontWeight: '600' },
  orderItems: { padding: SoftSpacing.md, borderRadius: SoftRadius.md, marginBottom: SoftSpacing.lg },
  orderItemsTitle: { ...SoftTypography.h3, marginBottom: SoftSpacing.md },
  orderItem: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingVertical: SoftSpacing.xs,
    borderBottomWidth: 1,
  },
  orderItemInfo: { flex: 1, flexDirection: 'row', alignItems: 'center' },
  orderItemName: { ...SoftTypography.body, flex: 1 },
  orderItemQuantity: { ...SoftTypography.bodySmall, marginLeft: SoftSpacing.sm },
  orderItemPrice: { ...SoftTypography.body, fontWeight: '600' },
  orderDetailsTotal: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.lg,
  },
  orderTotalLabel: { ...SoftTypography.h3 },
  orderTotalAmount: { ...SoftTypography.h2, fontWeight: 'bold' },
  completeOrderButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.lg,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.sm,
  },
  completeOrderButtonText: { ...SoftTypography.label, fontWeight: '600' },
  selectedTableCard: { borderWidth: 3 },
  tableContent: { flex: 1 },
  quickActions: {
    flexDirection: 'row',
    justifyContent: 'space-around',
    paddingTop: SoftSpacing.sm,
    borderTopWidth: 1,
    marginTop: SoftSpacing.sm,
  },
  quickActionButton: {
    width: SoftPosUi.touchTargetMin,
    height: SoftPosUi.touchTargetMin,
    borderRadius: SoftRadius.full,
    justifyContent: 'center',
    alignItems: 'center',
    marginHorizontal: 2,
  },
  customerInputOverlay: { flex: 1, justifyContent: 'center', alignItems: 'center' },
  customerInputContainer: {
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.lg,
    width: '80%',
    maxWidth: 400,
  },
  customerInputTitle: {
    ...SoftTypography.priceTotal,
    marginBottom: SoftSpacing.md,
    textAlign: 'center',
  },
  customerInputField: {
    borderWidth: 1,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.h3,
    marginBottom: SoftSpacing.lg,
  },
  customerInputActions: { flexDirection: 'row', justifyContent: 'space-between', gap: SoftSpacing.md },
  customerInputButton: {
    flex: 1,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    alignItems: 'center',
    justifyContent: 'center',
  },
  cancelButtonText: { ...SoftTypography.h3, fontWeight: '600' },
  saveButtonText: { ...SoftTypography.h3, fontWeight: '600' },
  lastOrderTime: { ...SoftTypography.caption, marginTop: SoftSpacing.xs },
  totalPaid: { ...SoftTypography.caption, fontWeight: '600', marginTop: SoftSpacing.xs },
});

function createTableManagerColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { borderBottomColor: theme.border, backgroundColor: theme.bgCard },
    title: { color: theme.textPrimary },
    tableCard: { backgroundColor: theme.bgCard },
    tableNumber: { color: theme.textPrimary },
    tableStatus: { color: theme.textSecondary },
    customerName: { color: theme.textPrimary },
    startTime: { color: theme.textSecondary },
    tableOrderTotal: { color: theme.accentDark },
    orderStatusText: { color: theme.textInverse },
    orderDetailsContainer: { backgroundColor: theme.bgPrimary },
    orderDetailsHeader: { borderBottomColor: theme.border, backgroundColor: theme.bgCard },
    orderDetailsTitle: { color: theme.textPrimary },
    orderInfo: { backgroundColor: theme.bgCard },
    orderInfoText: { color: theme.textPrimary },
    orderInfoLabel: { color: theme.textSecondary },
    orderItems: { backgroundColor: theme.bgCard },
    orderItemsTitle: { color: theme.textPrimary },
    orderItem: { borderBottomColor: theme.border },
    orderItemName: { color: theme.textPrimary },
    orderItemQuantity: { color: theme.textSecondary },
    orderItemPrice: { color: theme.accentDark },
    orderDetailsTotal: { backgroundColor: theme.accentLight },
    orderTotalLabel: { color: theme.textPrimary },
    orderTotalAmount: { color: theme.accentDark },
    completeOrderButton: { backgroundColor: theme.successText },
    completeOrderButtonText: { color: theme.textInverse },
    selectedTableCard: { backgroundColor: theme.bgAccent },
    quickActions: { borderTopColor: theme.border },
    clearButton: { backgroundColor: theme.errorText },
    reserveButton: { backgroundColor: theme.infoText },
    customerButton: { backgroundColor: theme.accentDark },
    statusButton: { backgroundColor: theme.warningText },
    customerInputOverlay: { backgroundColor: theme.overlay },
    customerInputContainer: { backgroundColor: theme.bgCard },
    customerInputTitle: { color: theme.textPrimary },
    customerInputField: {
      borderColor: theme.border,
      color: theme.textPrimary,
      backgroundColor: theme.bgPrimary,
    },
    cancelButton: { backgroundColor: theme.errorText },
    saveButton: { backgroundColor: theme.accentDark },
    cancelButtonText: { color: theme.textInverse },
    saveButtonText: { color: theme.textInverse },
    lastOrderTime: { color: theme.textSecondary },
    totalPaid: { color: theme.successText },
  });
}

type TableManagerColorStyles = ReturnType<typeof createTableManagerColorStyles>;

function composeTableManagerStyles(theme: SoftPalette) {
  const colorStyles = createTableManagerColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(tableManagerLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (tableManagerLayout as Record<string, object>)[key];
    const color = (colorStyles as TableManagerColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof tableManagerLayout & TableManagerColorStyles;
}

export default TableManager;
