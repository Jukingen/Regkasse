// Sipariş onaylama modal'ı
// Müşteri bilgileri ve sipariş detaylarını gösterir
import React, {useState, useMemo } from 'react';
import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import {
  Modal,
  View,
  Text,
  TextInput,
  TouchableOpacity,
  ScrollView,
  Alert,
  StyleSheet,
} from 'react-native';

import { toAddressPayload, useMobileServiceJob } from '../contexts/MobileServiceJobContext';
import { orderService } from '../services/api/orderService';
import { Cart } from '../services/api/cartService';
import { WaveLoader } from '../src/components/common/WaveLoader';

interface OrderConfirmationModalProps {
  visible: boolean;
  onClose: () => void;
  onSuccess: (orderId: string) => void;
  cart: Cart | null;
  tableNumber: string;
  waiterName: string;
}

export const OrderConfirmationModal: React.FC<OrderConfirmationModalProps> = ({
  visible,
  onClose,
  onSuccess,
  cart,
  tableNumber,
  waiterName,
}) => {
  const [customerName, setCustomerName] = useState('');
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);
  const [customerPhone, setCustomerPhone] = useState('');
  const [notes, setNotes] = useState('');
  const [loading, setLoading] = useState(false);
  const job = useMobileServiceJob();

  const handleConfirmOrder = async () => {
    if (!cart?.items || cart.items.length === 0) {
      Alert.alert('Hata', 'Sepette ürün bulunamadı');
      return;
    }

    if (!customerName.trim()) {
      Alert.alert('Hata', 'Müşteri adı gerekli');
      return;
    }

    setLoading(true);

    try {
      const orderResponse = await orderService.createOrderFromCart(
        tableNumber,
        waiterName,
        cart.items,
        customerName.trim(),
        customerPhone.trim() || undefined,
        notes.trim() || undefined,
        cart.cartId,
        cart.customerId,
        toAddressPayload(job.jobLocation)
      );

      setLoading(false);
      Alert.alert('Başarılı!', `Sipariş oluşturuldu: ${orderResponse.orderId}`, [
        {
          text: 'Tamam',
          onPress: () => {
            onSuccess(orderResponse.orderId);
            onClose();
            // Form'u temizle
            setCustomerName('');
            setCustomerPhone('');
            setNotes('');
          },
        },
      ]);
    } catch (error: any) {
      setLoading(false);
      const errorMessage =
        error.response?.data?.Message || error.message || 'Sipariş oluşturulurken hata oluştu';
      Alert.alert('Hata', errorMessage);
    }
  };

  const calculateTotal = () => {
    if (!cart?.items) return 0;
    return cart.items.reduce((total, item) => total + (item.totalPrice || 0), 0);
  };

  return (
    <Modal visible={visible} animationType="slide" transparent onRequestClose={onClose}>
      <View style={styles.overlay}>
        <View style={styles.modalContainer}>
          <View style={styles.header}>
            <Text style={styles.title}>Sipariş Onayla</Text>
            <TouchableOpacity onPress={onClose} style={styles.closeButton}>
              <Text style={styles.closeButtonText}>✕</Text>
            </TouchableOpacity>
          </View>

          <ScrollView style={styles.content}>
            {/* Müşteri Bilgileri */}
            <View style={styles.section}>
              <Text style={styles.sectionTitle}>Müşteri Bilgileri</Text>
              <TextInput
                style={styles.input}
                placeholder="Müşteri Adı *"
                value={customerName}
                onChangeText={setCustomerName}
                placeholderTextColor={theme.textSecondary}
              />
              <TextInput
                style={styles.input}
                placeholder="Telefon (opsiyonel)"
                value={customerPhone}
                onChangeText={setCustomerPhone}
                placeholderTextColor={theme.textSecondary}
                keyboardType="phone-pad"
              />
              <TextInput
                style={styles.input}
                placeholder="Notlar (opsiyonel)"
                value={notes}
                onChangeText={setNotes}
                placeholderTextColor={theme.textSecondary}
                multiline
                numberOfLines={3}
              />
            </View>

            {/* Sipariş Detayları */}
            <View style={styles.section}>
              <Text style={styles.sectionTitle}>Sipariş Detayları</Text>
              <View style={styles.orderInfo}>
                <Text style={styles.orderInfoText}>Masa: {tableNumber}</Text>
                <Text style={styles.orderInfoText}>Garson: {waiterName}</Text>
                <Text style={styles.orderInfoText}>Ürün Sayısı: {cart?.items?.length || 0}</Text>
              </View>
            </View>

            {/* Ürün Listesi */}
            {cart?.items && cart.items.length > 0 && (
              <View style={styles.section}>
                <Text style={styles.sectionTitle}>Ürünler</Text>
                {cart.items.map((item, index) => (
                  <View key={index} style={styles.itemRow}>
                    <View style={styles.itemInfo}>
                      <Text style={styles.itemName}>{item.productName}</Text>
                      <Text style={styles.itemDetails}>
                        {item.quantity}x {item.unitPrice?.toFixed(2)}€
                      </Text>
                      {item.notes && <Text style={styles.itemNotes}>Not: {item.notes}</Text>}
                    </View>
                    <Text style={styles.itemTotal}>{(item.totalPrice || 0).toFixed(2)}€</Text>
                  </View>
                ))}
              </View>
            )}

            {/* Toplam */}
            <View style={styles.totalSection}>
              <Text style={styles.totalText}>Toplam: {calculateTotal().toFixed(2)}€</Text>
            </View>
          </ScrollView>

          {/* Butonlar */}
          <View style={styles.buttonContainer}>
            <TouchableOpacity
              style={[styles.button, styles.cancelButton]}
              onPress={onClose}
              disabled={loading}>
              <Text style={styles.cancelButtonText}>İptal</Text>
            </TouchableOpacity>

            <TouchableOpacity
              style={[styles.button, styles.confirmButton]}
              onPress={handleConfirmOrder}
              disabled={loading}>
              {loading ? (
                <WaveLoader size={18} color={theme.textInverse} />
              ) : (
                <Text style={styles.confirmButtonText}>Siparişi Onayla</Text>
              )}
            </TouchableOpacity>
          </View>
        </View>
      </View>
    </Modal>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  overlay: {
    flex: 1,
    backgroundColor: 'rgba(0, 0, 0, 0.5)',
    justifyContent: 'center',
    alignItems: 'center',
  },
  modalContainer: {
    backgroundColor: theme.bgPrimary,
    borderRadius: SoftRadius.lg,
    width: '90%',
    maxHeight: '80%',
    padding: 0,
  },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
    borderBottomColor: theme.border,
  },
  title: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
  },
  closeButton: {

    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.sm,
  },
  closeButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    fontSize: 20,
    color: theme.textSecondary,
  },
  content: {
    flex: 1,
    padding: SoftSpacing.lg,
  },
  section: {
    marginBottom: SoftSpacing.lg,
  },
  sectionTitle: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
    marginBottom: SoftSpacing.md,
  },
  input: {
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.md,
    fontSize: 16,
    color: theme.textPrimary,
  },
  orderInfo: {
    backgroundColor: theme.bgSecondary,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
  },
  orderInfoText: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    marginBottom: SoftSpacing.sm,
  },
  itemRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-start',
    paddingVertical: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  itemInfo: {
    flex: 1,
  },
  itemName: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: '600',
  },
  itemDetails: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginTop: 2,
  },
  itemNotes: {
    ...SoftTypography.caption,
    color: theme.accentDark,
    marginTop: 2,
    fontStyle: 'italic',
  },
  itemTotal: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: '600',
  },
  totalSection: {
    alignItems: 'center',
    padding: SoftSpacing.lg,
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.md,
    marginTop: SoftSpacing.md,
  },
  totalText: {
    ...SoftTypography.h2,
    color: theme.textInverse,
    fontWeight: 'bold',
  },
  buttonContainer: {
    flexDirection: 'row',
    padding: SoftSpacing.lg,
    borderTopWidth: 1,
    borderTopColor: theme.border,
    gap: SoftSpacing.md,
  },
  button: {
    flex: 1,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    alignItems: 'center',
    justifyContent: 'center',
  },
  cancelButton: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.bgSecondary,
    borderWidth: 1,
    borderColor: theme.border,
  },
  cancelButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.body,
    color: theme.textSecondary,
    fontWeight: '600',
  },
  confirmButton: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
  },
  confirmButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.body,
    color: theme.textInverse,
    fontWeight: '600',
  },
});
}
