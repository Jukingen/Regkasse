import { Ionicons } from '@expo/vector-icons';
import React, { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, StyleSheet, TouchableOpacity, TextInput, Alert, Animated } from 'react-native';

import {
  SoftPosUi,
  SoftRadius,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { CartItem } from '../types/cart';

interface PaymentSectionProps {
  cart: CartItem[];
  paymentAmount: string;
  setPaymentAmount: (amount: string) => void;
  selectedPaymentMethod: 'cash' | 'card' | 'voucher' | 'transfer';
  setSelectedPaymentMethod: (method: 'cash' | 'card' | 'voucher' | 'transfer') => void;
  calculateTotal: () => number;
  calculateTax: () => number;
  onPayment: () => void;
  isProcessingPayment: boolean;
  changeAmount: number;
  changeAnimation: Animated.Value;
  showChangeResult: boolean;
  setShowChangeResult: (show: boolean) => void;
  setChangeAmount: (amount: number) => void;
}

const PaymentSection: React.FC<PaymentSectionProps> = ({
  cart,
  paymentAmount,
  setPaymentAmount,
  selectedPaymentMethod,
  setSelectedPaymentMethod,
  calculateTotal,
  calculateTax,
  onPayment,
  isProcessingPayment,
  changeAmount,
  changeAnimation,
  showChangeResult,
  setShowChangeResult,
  setChangeAmount,
}) => {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => composePaymentStyles(theme), [theme]);

  const handleCalculateChange = () => {
    const totalWithTax = calculateTotal() + calculateTax();
    const change = parseFloat(paymentAmount) - totalWithTax;

    if (change >= 0) {
      setChangeAmount(change);
      setShowChangeResult(true);

      changeAnimation.setValue(0);
      Animated.spring(changeAnimation, {
        toValue: 1,
        useNativeDriver: true,
        tension: 200,
        friction: 4,
      }).start();

      setTimeout(() => {
        setShowChangeResult(false);
      }, 1500);
    } else {
      Alert.alert(
        t('payment.invalidAmount', 'Geçersiz Tutar'),
        t('payment.amountTooLow', 'Girilen tutar çok düşük.'),
        [{ text: t('common.ok', 'Tamam') }]
      );
    }
  };

  // ✅ Defensive Check: Prevent crash if cart items are missing
  if (!cart?.length) return null;

  return (
    <View style={styles.paymentSection}>
      <Text style={styles.paymentTitle}>{t('cashRegister.payment')}</Text>

      {/* Ödeme Yöntemi */}
      <View style={styles.paymentMethodContainer}>
        <Text style={styles.paymentLabel}>{t('cashRegister.paymentMethod')}:</Text>
        <View style={styles.paymentMethodButtons}>
          {(['cash', 'card', 'voucher', 'transfer'] as const).map((method) => (
            <TouchableOpacity
              key={method}
              style={[
                styles.paymentMethodButton,
                selectedPaymentMethod === method && styles.paymentMethodButtonActive,
              ]}
              onPress={() => {
                setSelectedPaymentMethod(method);
              }}>
              <Text
                style={[
                  styles.paymentMethodText,
                  selectedPaymentMethod === method && styles.paymentMethodTextActive,
                ]}>
                {t(`payment:methods.${method}`)}
              </Text>
            </TouchableOpacity>
          ))}
        </View>
      </View>

      {/* Ödeme Tutarı */}
      <View style={styles.paymentAmountContainer}>
        <Text style={styles.paymentLabel}>{t('cashRegister.amountReceived')}:</Text>

        <TextInput
          style={styles.paymentAmountInput}
          placeholder="0.00"
          value={paymentAmount}
          onChangeText={(text) => {
            const cleanedText = text.replace(/[^0-9.]/g, '');
            const parts = cleanedText.split('.');
            if (parts.length <= 2) {
              setPaymentAmount(cleanedText);
            }
          }}
          keyboardType="decimal-pad"
          onFocus={() => {
            if (cart.length > 0 && !paymentAmount) {
              const totalWithTax = calculateTotal() + calculateTax();
              setPaymentAmount(totalWithTax.toFixed(2));
            }
          }}
        />

        <View style={styles.quickAmountButtons}>
          <TouchableOpacity
            style={[
              styles.quickAmountButton,
              paymentAmount === '5' && styles.quickAmountButtonActive,
            ]}
            onPress={() => {
              setPaymentAmount('5');
            }}>
            <Text
              style={[
                styles.quickAmountButtonText,
                paymentAmount === '5' && styles.quickAmountButtonTextActive,
              ]}>
              5€
            </Text>
          </TouchableOpacity>

          <TouchableOpacity
            style={[
              styles.quickAmountButton,
              paymentAmount === '10' && styles.quickAmountButtonActive,
            ]}
            onPress={() => {
              setPaymentAmount('10');
            }}>
            <Text
              style={[
                styles.quickAmountButtonText,
                paymentAmount === '10' && styles.quickAmountButtonTextActive,
              ]}>
              10€
            </Text>
          </TouchableOpacity>

          <TouchableOpacity
            style={[
              styles.quickAmountButton,
              paymentAmount === '20' && styles.quickAmountButtonActive,
            ]}
            onPress={() => {
              setPaymentAmount('20');
            }}>
            <Text
              style={[
                styles.quickAmountButtonText,
                paymentAmount === '20' && styles.quickAmountButtonTextActive,
              ]}>
              20€
            </Text>
          </TouchableOpacity>

          <TouchableOpacity
            style={[
              styles.quickAmountButton,
              paymentAmount === '50' && styles.quickAmountButtonActive,
            ]}
            onPress={() => {
              setPaymentAmount('50');
            }}>
            <Text
              style={[
                styles.quickAmountButtonText,
                paymentAmount === '50' && styles.quickAmountButtonTextActive,
              ]}>
              50€
            </Text>
          </TouchableOpacity>

          <TouchableOpacity
            style={styles.quickAmountButton}
            onPress={() => {
              setPaymentAmount('');
            }}>
            <Text style={styles.quickAmountButtonText}>Temizle</Text>
          </TouchableOpacity>
        </View>
      </View>

      {/* Para Üstü Önizleme */}
      {paymentAmount && parseFloat(paymentAmount) > 0 && selectedPaymentMethod === 'cash' && (
        <View style={styles.changePreviewContainer}>
          <Text style={styles.changePreviewLabel}>Para Üstü:</Text>
          <View style={styles.changePreviewValue}>
            {parseFloat(paymentAmount) < calculateTotal() + calculateTax() ? (
              <Ionicons name="alert-circle-outline" size={16} color={theme.errorText} />
            ) : (
              <Ionicons name="checkmark-circle-outline" size={16} color={theme.successText} />
            )}
            <Text
              style={[
                styles.changePreviewAmount,
                parseFloat(paymentAmount) < calculateTotal() + calculateTax() &&
                  styles.changePreviewAmountNegative,
              ]}>
              €{(parseFloat(paymentAmount) - (calculateTotal() + calculateTax())).toFixed(2)}
            </Text>
          </View>
        </View>
      )}

      {/* Para Üstü Hesaplama */}
      {paymentAmount && parseFloat(paymentAmount) > 0 && selectedPaymentMethod === 'cash' && (
        <TouchableOpacity
          style={[
            styles.changeButton,
            parseFloat(paymentAmount) < calculateTotal() + calculateTax() &&
              styles.changeButtonDisabled,
          ]}
          onPress={handleCalculateChange}
          disabled={parseFloat(paymentAmount) < calculateTotal() + calculateTax()}>
          <Ionicons
            name="calculator-outline"
            size={16}
            color={
              parseFloat(paymentAmount) < calculateTotal() + calculateTax()
                ? theme.textSecondary
                : theme.textInverse
            }
          />
          <Text
            style={[
              styles.changeButtonText,
              parseFloat(paymentAmount) < calculateTotal() + calculateTax() &&
                styles.changeButtonTextDisabled,
            ]}>
            {t('cashRegister.calculateChange')}
          </Text>
        </TouchableOpacity>
      )}

      {/* Para Üstü Sonucu */}
      {showChangeResult && (
        <Animated.View
          style={[
            styles.changeResultContainer,
            {
              transform: [
                {
                  scale: changeAnimation.interpolate({
                    inputRange: [0, 1],
                    outputRange: [0.5, 1],
                  }),
                },
              ],
              opacity: changeAnimation,
            },
          ]}>
          <Ionicons name="checkmark-circle" size={32} color={theme.successText} />
          <Text style={styles.changeResultTitle}>{t('cashRegister.change')}</Text>
          <Text style={styles.changeResultAmount}>€{changeAmount.toFixed(2)}</Text>
        </Animated.View>
      )}

      {/* Ödeme Butonu */}
      <TouchableOpacity
        style={[styles.payButton, isProcessingPayment && styles.payButtonProcessing]}
        onPress={onPayment}
        disabled={isProcessingPayment}>
        {isProcessingPayment ? (
          <>
            <Ionicons name="hourglass-outline" size={24} color={theme.textInverse} />
            <Text style={styles.payButtonText}>Verarbeitung...</Text>
          </>
        ) : (
          <>
            <Ionicons name="card-outline" size={24} color={theme.textInverse} />
            <Text style={styles.payButtonText}>{t('cashRegister.processPayment')}</Text>
          </>
        )}
      </TouchableOpacity>
    </View>
  );
};

const paymentLayout = StyleSheet.create({
  paymentSection: {
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    marginTop: SoftSpacing.sm,
  },
  paymentTitle: { ...SoftTypography.caption, marginBottom: SoftSpacing.sm, fontWeight: '600' },
  paymentMethodContainer: { marginBottom: SoftSpacing.sm },
  paymentLabel: { ...SoftTypography.caption, marginBottom: SoftSpacing.xs },
  paymentMethodButtons: { flexDirection: 'row', gap: SoftSpacing.xs },
  paymentMethodButton: {
    flex: 1,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
    borderWidth: 1,
  },
  paymentMethodText: { ...SoftTypography.caption },
  paymentAmountContainer: { marginBottom: SoftSpacing.sm },
  paymentAmountInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    padding: SoftSpacing.sm,
    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.h2,
    textAlign: 'center',
    marginBottom: SoftSpacing.xs,
  },
  quickAmountButtons: {
    flexDirection: 'row',
    justifyContent: 'space-around',
    marginTop: SoftSpacing.xs,
    gap: SoftSpacing.xs,
  },
  quickAmountButton: {
    flex: 1,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  quickAmountButtonText: { ...SoftTypography.caption, fontWeight: '600' },
  quickAmountButtonTextActive: { fontWeight: 'bold' },
  changePreviewContainer: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    marginTop: SoftSpacing.xs,
    borderWidth: 1,
  },
  changePreviewLabel: { ...SoftTypography.caption, fontWeight: '600' },
  changePreviewAmount: { ...SoftTypography.caption, fontWeight: 'bold' },
  changePreviewValue: { flexDirection: 'row', alignItems: 'center', gap: SoftSpacing.xs },
  changeButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    marginBottom: SoftSpacing.xs,
    gap: SoftSpacing.xs,
  },
  changeButtonDisabled: { opacity: 0.6 },
  changeButtonText: { ...SoftTypography.caption, fontWeight: '600' },
  changeResultContainer: {
    alignItems: 'center',
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.sm,
    marginBottom: SoftSpacing.sm,
  },
  changeResultTitle: { ...SoftTypography.caption, marginTop: SoftSpacing.xs },
  changeResultAmount: { ...SoftTypography.priceSmall, fontWeight: 'bold' },
  payButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.sm,
    gap: SoftSpacing.xs,
  },
  payButtonText: { ...SoftTypography.caption, fontWeight: '600' },
});

function createPaymentColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    paymentSection: { backgroundColor: theme.bgCard },
    paymentTitle: { color: theme.textPrimary },
    paymentLabel: { color: theme.textPrimary },
    paymentMethodButton: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    paymentMethodButtonActive: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    paymentMethodText: { color: theme.textPrimary },
    paymentMethodTextActive: { color: theme.textInverse },
    paymentAmountInput: { borderColor: theme.border, color: theme.textPrimary },
    quickAmountButton: { backgroundColor: theme.infoText },
    quickAmountButtonActive: { backgroundColor: theme.accentDark },
    quickAmountButtonText: { color: theme.textInverse },
    quickAmountButtonTextActive: { color: theme.textInverse },
    changePreviewContainer: { backgroundColor: theme.bgCard, borderColor: theme.border },
    changePreviewLabel: { color: theme.textPrimary },
    changePreviewAmount: { color: theme.successText },
    changePreviewAmountNegative: { color: theme.errorText },
    changeButton: { backgroundColor: theme.infoText },
    changeButtonDisabled: { backgroundColor: theme.textMuted },
    changeButtonText: { color: theme.textInverse },
    changeButtonTextDisabled: { color: theme.textSecondary },
    changeResultContainer: { backgroundColor: theme.successBg },
    changeResultTitle: { color: theme.successText },
    changeResultAmount: { color: theme.successText },
    payButton: { backgroundColor: theme.accentDark },
    payButtonProcessing: { backgroundColor: theme.warningText },
    payButtonText: { color: theme.textInverse },
  });
}

type PaymentColorStyles = ReturnType<typeof createPaymentColorStyles>;

function composePaymentStyles(theme: SoftPalette) {
  const colorStyles = createPaymentColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(paymentLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (paymentLayout as Record<string, object>)[key];
    const color = (colorStyles as PaymentColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof paymentLayout & PaymentColorStyles;
}

export default PaymentSection;
