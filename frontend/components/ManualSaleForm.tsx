import React, { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  KeyboardAvoidingView,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from 'react-native';

import { paymentKeyboardAvoidingBehavior } from '../utils/paymentKeyboard';

export type ManualSaleProductOption = {
  id: string;
  name: string;
};

export type ManualSaleDraft = {
  productId: string;
  quantity: number;
  paymentMethod: 'cash' | 'card';
  manualReceiptNumber: string;
  saleDate: string;
  notes: string;
};

type ManualSaleFormProps = {
  visible: boolean;
  products: ManualSaleProductOption[];
  defaultSaleDate: string;
  submitting?: boolean;
  successMessage?: string | null;
  errorMessage?: string | null;
  onClose: () => void;
  onSubmit: (draft: ManualSaleDraft) => void;
};

export function ManualSaleForm({
  visible,
  products,
  defaultSaleDate,
  submitting = false,
  successMessage,
  errorMessage,
  onClose,
  onSubmit,
}: ManualSaleFormProps) {
  const { t } = useTranslation('checkout');
  const [productId, setProductId] = useState('');
  const [quantityText, setQuantityText] = useState('1');
  const [paymentMethod, setPaymentMethod] = useState<'cash' | 'card'>('cash');
  const [manualReceiptNumber, setManualReceiptNumber] = useState('');
  const [saleDate, setSaleDate] = useState(defaultSaleDate);
  const [notes, setNotes] = useState('');

  const quantity = Number.parseInt(quantityText, 10);
  const canSubmit =
    productId.length > 0 &&
    manualReceiptNumber.trim().length > 0 &&
    saleDate.trim().length > 0 &&
    Number.isFinite(quantity) &&
    quantity >= 1 &&
    !submitting;

  if (!visible) return null;

  return (
    <KeyboardAvoidingView
      style={styles.sheet}
      behavior={paymentKeyboardAvoidingBehavior()}
      testID="manual-sale-form">
      <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={styles.sheetContent}>
        <Text style={styles.title}>{t('posFlow.payment.manualSale.title')}</Text>

        <Text style={styles.label}>{t('posFlow.payment.manualSale.product')}</Text>
        <View style={styles.row}>
          {products.map((product) => {
            const selected = product.id === productId;
            return (
              <Pressable
                key={product.id}
                testID={`manual-sale-product-${product.id}`}
                accessibilityState={{ selected }}
                onPress={() => setProductId(product.id)}
                style={[styles.choice, selected && styles.choiceSelected]}
              >
                <Text>{product.name}</Text>
              </Pressable>
            );
          })}
        </View>

        <Text style={styles.label}>{t('posFlow.payment.manualSale.quantity')}</Text>
        <TextInput
          testID="manual-sale-quantity"
          value={quantityText}
          onChangeText={setQuantityText}
          keyboardType="number-pad"
          style={styles.input}
        />

        <Text style={styles.label}>{t('posFlow.payment.manualSale.paymentMethod')}</Text>
        <View style={styles.row}>
          <Pressable
            testID="manual-sale-cash"
            accessibilityState={{ selected: paymentMethod === 'cash' }}
            onPress={() => setPaymentMethod('cash')}
            style={[styles.choice, paymentMethod === 'cash' && styles.choiceSelected]}
          >
            <Text>{t('posFlow.payment.manualSale.cash')}</Text>
          </Pressable>
          <Pressable
            testID="manual-sale-card"
            accessibilityState={{ selected: paymentMethod === 'card' }}
            onPress={() => setPaymentMethod('card')}
            style={[styles.choice, paymentMethod === 'card' && styles.choiceSelected]}
          >
            <Text>{t('posFlow.payment.manualSale.card')}</Text>
          </Pressable>
        </View>

        <Text style={styles.label}>{t('posFlow.payment.manualSale.paperNumber')}</Text>
        <TextInput
          testID="manual-sale-paper-number"
          value={manualReceiptNumber}
          onChangeText={setManualReceiptNumber}
          style={styles.input}
        />

        <Text style={styles.label}>{t('posFlow.payment.manualSale.saleDate')}</Text>
        <TextInput
          testID="manual-sale-date"
          value={saleDate}
          onChangeText={setSaleDate}
          style={styles.input}
        />

        <Text style={styles.label}>{t('posFlow.payment.manualSale.notes')}</Text>
        <TextInput
          testID="manual-sale-notes"
          value={notes}
          onChangeText={setNotes}
          style={styles.input}
        />

        {successMessage ? (
          <Text testID="manual-sale-success" style={styles.success}>
            {successMessage}
          </Text>
        ) : null}
        {errorMessage ? (
          <Text testID="manual-sale-error" style={styles.error}>
            {errorMessage}
          </Text>
        ) : null}

        <Pressable
          testID="manual-sale-submit"
          disabled={!canSubmit}
          onPress={() =>
            onSubmit({
              productId,
              quantity,
              paymentMethod,
              manualReceiptNumber: manualReceiptNumber.trim(),
              saleDate: saleDate.trim(),
              notes: notes.trim(),
            })
          }
          style={[styles.submit, !canSubmit && styles.submitDisabled]}
        >
          <Text style={styles.submitText}>{t('posFlow.payment.manualSale.submit')}</Text>
        </Pressable>
        <Pressable testID="manual-sale-close" onPress={onClose} style={styles.close}>
          <Text>{t('posFlow.payment.manualSale.close')}</Text>
        </Pressable>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const styles = StyleSheet.create({
  sheet: { flex: 1 },
  sheetContent: { padding: 16, gap: 8 },
  title: { fontSize: 20, fontWeight: '700' },
  label: { fontWeight: '600', marginTop: 8 },
  row: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  choice: { minHeight: 44, paddingHorizontal: 12, justifyContent: 'center', borderWidth: 1, borderColor: '#CCCCCC' },
  choiceSelected: { borderColor: '#1F4B2E', backgroundColor: '#E7F3EA' },
  input: { minHeight: 44, borderWidth: 1, borderColor: '#CCCCCC', paddingHorizontal: 8 },
  submit: { minHeight: 48, backgroundColor: '#1F4B2E', alignItems: 'center', justifyContent: 'center', marginTop: 12 },
  submitDisabled: { opacity: 0.5 },
  submitText: { color: '#FFFFFF', fontWeight: '700' },
  close: { minHeight: 44, alignItems: 'center', justifyContent: 'center' },
  success: { color: '#1F4B2E', fontWeight: '700' },
  error: { color: '#7A1F1F', fontWeight: '700' },
});
