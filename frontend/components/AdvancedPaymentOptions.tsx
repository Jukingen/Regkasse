import { Ionicons } from '@expo/vector-icons';
import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  StyleSheet,
  TouchableOpacity,
  Modal,
  TextInput,
  Alert,
  Vibration,
  ScrollView,
} from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';

interface PaymentMethod {
  id: string;
  name: string;
  icon: string;
  color: string;
  requiresAmount: boolean;
  supportsChange: boolean;
  description: string;
}

interface AdvancedPaymentOptionsProps {
  visible: boolean;
  onClose: () => void;
  onPaymentMethodSelect: (method: PaymentMethod, amount?: number) => void;
  totalAmount: number;
}

const PAYMENT_METHODS: PaymentMethod[] = [
  {
    id: 'cash',
    name: 'Bar',
    icon: 'cash-outline',
    color: '',
    requiresAmount: true,
    supportsChange: true,
    description: 'Barzahlung',
  },
  {
    id: 'card',
    name: 'Karte',
    icon: 'card-outline',
    color: '',
    requiresAmount: false,
    supportsChange: false,
    description: 'Kartenzahlung',
  },
  {
    id: 'voucher',
    name: 'Gutschein',
    icon: 'ticket-outline',
    color: '',
    requiresAmount: true,
    supportsChange: false,
    description: 'Gutschein einlösen',
  },
];

const AdvancedPaymentOptions: React.FC<AdvancedPaymentOptionsProps> = ({
  visible,
  onClose,
  onPaymentMethodSelect,
  totalAmount,
}) => {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => composePaymentOptionStyles(theme), [theme]);
  const paymentMethods = useMemo(
    () =>
      PAYMENT_METHODS.map((method) => ({
        ...method,
        color:
          method.id === 'cash'
            ? theme.successText
            : method.id === 'card'
              ? theme.infoText
              : theme.accentDark,
      })),
    [theme]
  );
  const [selectedMethod, setSelectedMethod] = useState<PaymentMethod | null>(null);
  const [paymentAmount, setPaymentAmount] = useState('');
  const [showAmountInput, setShowAmountInput] = useState(false);
  const [changeAmount, setChangeAmount] = useState(0);

  const handleMethodSelect = (method: PaymentMethod) => {
    setSelectedMethod(method);

    if (method.requiresAmount) {
      setShowAmountInput(true);
      setPaymentAmount(totalAmount.toString());
    } else {
      // Direkt ödeme işlemi
      onPaymentMethodSelect(method, totalAmount);
      handleClose();
    }
  };

  const handleAmountConfirm = () => {
    const amount = parseFloat(paymentAmount);

    if (isNaN(amount) || amount < totalAmount) {
      Alert.alert(
        t('payment.invalidAmount', 'Geçersiz Tutar'),
        t('payment.amountTooLow', 'Ödeme tutarı toplamdan az olamaz.'),
        [{ text: t('common.ok', 'Tamam') }]
      );
      return;
    }

    if (selectedMethod) {
      const change = amount - totalAmount;
      setChangeAmount(change);

      Alert.alert(
        'Confirm Payment',
        `Amount: €${amount.toFixed(2)}\nChange: €${change.toFixed(2)}`,
        [
          { text: 'Cancel', style: 'cancel' },
          {
            text: 'Confirm',
            onPress: () => {
              onPaymentMethodSelect(selectedMethod, amount);
              handleClose();
            },
          },
        ]
      );
    }
  };

  const handleClose = () => {
    setSelectedMethod(null);
    setPaymentAmount('');
    setShowAmountInput(false);
    setChangeAmount(0);
    onClose();
  };

  const handleQuickAmount = (multiplier: number) => {
    const amount = totalAmount * multiplier;
    setPaymentAmount(amount.toFixed(2));
  };

  const renderPaymentMethod = (method: PaymentMethod) => (
    <TouchableOpacity
      key={method.id}
      style={[
        styles.paymentMethodButton,
        { borderColor: method.color },
        selectedMethod?.id === method.id && { backgroundColor: method.color + '20' },
      ]}
      onPress={() => {
        handleMethodSelect(method);
      }}>
      <View style={styles.paymentMethodHeader}>
        <View style={[styles.paymentMethodIcon, { backgroundColor: method.color }]}>
          <Ionicons name={method.icon as any} size={24} color={theme.textInverse} />
        </View>
        <View style={styles.paymentMethodInfo}>
          <Text style={styles.paymentMethodName}>{method.name}</Text>
          <Text style={styles.paymentMethodDescription}>{method.description}</Text>
        </View>
        <Ionicons name="chevron-forward" size={20} color={theme.textSecondary} />
      </View>
    </TouchableOpacity>
  );

  return (
    <Modal visible={visible} animationType="slide" onRequestClose={handleClose}>
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <TouchableOpacity style={styles.closeButton} onPress={handleClose}>
            <Ionicons name="close" size={24} color="white" />
          </TouchableOpacity>
          <Text style={styles.headerTitle}>{t('payment.options', 'Payment Options')}</Text>
          <View style={styles.totalContainer}>
            <Text style={styles.totalLabel}>{t('payment.total', 'Total')}</Text>
            <Text style={styles.totalAmount}>€{totalAmount.toFixed(2)}</Text>
          </View>
        </View>

        {/* Payment Methods */}
        <ScrollView style={styles.content} showsVerticalScrollIndicator={false}>
          <View style={styles.paymentMethods}>{paymentMethods.map(renderPaymentMethod)}</View>

          {/* Amount Input */}
          {showAmountInput && selectedMethod && (
            <View style={styles.amountSection}>
              <Text style={styles.amountTitle}>
                {t('payment.enterAmount', 'Enter')} {selectedMethod.name}{' '}
                {t('payment.amount', 'Amount')}
              </Text>

              <View style={styles.amountInputContainer}>
                <Text style={styles.currencySymbol}>€</Text>
                <TextInput
                  style={styles.amountInput}
                  value={paymentAmount}
                  onChangeText={setPaymentAmount}
                  keyboardType="numeric"
                  placeholder="0.00"
                  autoFocus
                />
              </View>

              {/* Quick Amount Buttons */}
              <View style={styles.quickAmounts}>
                <Text style={styles.quickAmountsTitle}>
                  {t('payment.quickAmounts', 'Quick Amounts:')}
                </Text>
                <View style={styles.quickAmountButtons}>
                  {[1, 1.5, 2, 5, 10].map((multiplier) => (
                    <TouchableOpacity
                      key={multiplier}
                      style={styles.quickAmountButton}
                      onPress={() => {
                        handleQuickAmount(multiplier);
                      }}>
                      <Text style={styles.quickAmountText}>
                        {multiplier === 1 ? t('payment.exact', 'Exact') : `${multiplier}x`}
                      </Text>
                    </TouchableOpacity>
                  ))}
                </View>
              </View>

              {/* Change Calculation */}
              {paymentAmount && parseFloat(paymentAmount) > totalAmount && (
                <View style={styles.changeContainer}>
                  <Text style={styles.changeLabel}>{t('payment.change', 'Change:')}</Text>
                  <Text style={styles.changeAmount}>
                    €{(parseFloat(paymentAmount) - totalAmount).toFixed(2)}
                  </Text>
                </View>
              )}

              {/* Confirm Button */}
              <TouchableOpacity
                style={[
                  styles.confirmButton,
                  (!paymentAmount || parseFloat(paymentAmount) < totalAmount) &&
                    styles.confirmButtonDisabled,
                ]}
                onPress={handleAmountConfirm}
                disabled={!paymentAmount || parseFloat(paymentAmount) < totalAmount}>
                <Text style={styles.confirmButtonText}>
                  {t('payment.confirm', 'Confirm Payment')}
                </Text>
              </TouchableOpacity>
            </View>
          )}
        </ScrollView>

        {/* Payment Tips */}
        <View style={styles.tipsContainer}>
          <Text style={styles.tipsTitle}>{t('payment.tipsTitle', 'Payment Tips:')}</Text>
          <Text style={styles.tipsText}>
            • {t('payment.tipCash', 'Cash payments require exact amount entry')}
            {'\n'}• {t('payment.tipCard', 'Card payments are processed automatically')}
            {'\n'}• {t('payment.tipSplit', 'Split payments can be managed separately')}
            {'\n'}• {t('payment.tipRKSV', 'All payments are logged for RKSV compliance')}
          </Text>
        </View>
      </View>
    </Modal>
  );
};

const paymentOptionLayout = StyleSheet.create({
  container: { flex: 1 },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.lg,
    paddingTop: SoftSpacing.xl,
  },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  headerTitle: { ...SoftTypography.h3, fontWeight: '600' },
  totalContainer: { alignItems: 'center' },
  totalLabel: { ...SoftTypography.caption, opacity: 0.8 },
  totalAmount: { ...SoftTypography.h2, fontWeight: 'bold' },
  content: { flex: 1, padding: SoftSpacing.lg },
  paymentMethods: { gap: SoftSpacing.md },
  paymentMethodButton: { borderWidth: 2, borderRadius: SoftRadius.md, padding: SoftSpacing.md },
  paymentMethodHeader: { flexDirection: 'row', alignItems: 'center' },
  paymentMethodIcon: {
    width: SoftPosUi.touchTargetComfortable,
    height: SoftPosUi.touchTargetComfortable,
    borderRadius: SoftRadius.full,
    justifyContent: 'center',
    alignItems: 'center',
    marginRight: SoftSpacing.md,
  },
  paymentMethodInfo: { flex: 1 },
  paymentMethodName: { ...SoftTypography.h3, marginBottom: SoftSpacing.xs },
  paymentMethodDescription: { ...SoftTypography.bodySmall },
  amountSection: { marginTop: SoftSpacing.xl, padding: SoftSpacing.lg, borderRadius: SoftRadius.lg },
  amountTitle: { ...SoftTypography.h3, marginBottom: SoftSpacing.md, textAlign: 'center' },
  amountInputContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    marginBottom: SoftSpacing.lg,
  },
  currencySymbol: { ...SoftTypography.h1, marginRight: SoftSpacing.sm },
  amountInput: { flex: 1, ...SoftTypography.h1, paddingVertical: SoftSpacing.md },
  quickAmounts: { marginBottom: SoftSpacing.lg },
  quickAmountsTitle: { ...SoftTypography.body, marginBottom: SoftSpacing.sm },
  quickAmountButtons: { flexDirection: 'row', flexWrap: 'wrap', gap: SoftSpacing.sm },
  quickAmountButton: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    justifyContent: 'center',
  },
  quickAmountText: { ...SoftTypography.priceSmall, fontWeight: '500' },
  changeContainer: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.lg,
  },
  changeLabel: { ...SoftTypography.body },
  changeAmount: { ...SoftTypography.h3, fontWeight: 'bold' },
  confirmButton: {
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    alignItems: 'center',
    justifyContent: 'center',
  },
  confirmButtonText: { ...SoftTypography.h3, fontWeight: '600' },
  tipsContainer: { padding: SoftSpacing.lg, borderTopWidth: 1 },
  tipsTitle: { ...SoftTypography.body, fontWeight: '600', marginBottom: SoftSpacing.sm },
  tipsText: { ...SoftTypography.bodySmall },
});

function createPaymentOptionColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { backgroundColor: theme.accentDark },
    headerTitle: { color: theme.textInverse },
    totalLabel: { color: theme.textInverse },
    totalAmount: { color: theme.textInverse },
    paymentMethodButton: { backgroundColor: theme.bgCard },
    paymentMethodName: { color: theme.textPrimary },
    paymentMethodDescription: { color: theme.textSecondary },
    amountSection: { backgroundColor: theme.bgCard },
    amountTitle: { color: theme.textPrimary },
    amountInputContainer: { backgroundColor: theme.bgPrimary },
    currencySymbol: { color: theme.textPrimary },
    amountInput: { color: theme.textPrimary },
    quickAmountsTitle: { color: theme.textPrimary },
    quickAmountButton: { backgroundColor: theme.accentDark },
    quickAmountText: { color: theme.textInverse },
    changeContainer: { backgroundColor: theme.successBg },
    changeLabel: { color: theme.textPrimary },
    changeAmount: { color: theme.successText },
    confirmButton: { backgroundColor: theme.accentDark },
    confirmButtonDisabled: { backgroundColor: theme.border },
    confirmButtonText: { color: theme.textInverse },
    tipsContainer: { backgroundColor: theme.bgCard, borderTopColor: theme.border },
    tipsTitle: { color: theme.textPrimary },
    tipsText: { color: theme.textSecondary },
  });
}

type PaymentOptionColorStyles = ReturnType<typeof createPaymentOptionColorStyles>;

function composePaymentOptionStyles(theme: SoftPalette) {
  const colorStyles = createPaymentOptionColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(paymentOptionLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (paymentOptionLayout as Record<string, object>)[key];
    const color = (colorStyles as PaymentOptionColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof paymentOptionLayout & PaymentOptionColorStyles;
}

export default AdvancedPaymentOptions;
