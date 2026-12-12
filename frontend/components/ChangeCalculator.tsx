import { Ionicons } from '@expo/vector-icons';
import React, {useState, useEffect, useMemo } from 'react';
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
  StyleSheet,
  TouchableOpacity,
  TextInput,
  Alert,
  ScrollView,
} from 'react-native';


interface ChangeCalculatorProps {
  total: number;
  onAmountChange: (amount: number) => void;
  onCalculateChange: (change: number) => void;
  onConfirm: () => void;
  visible: boolean;
  onClose: () => void;
}

const ChangeCalculator: React.FC<ChangeCalculatorProps> = ({
  total,
  onAmountChange,
  onCalculateChange,
  onConfirm,
  visible,
  onClose,
}) => {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [amount, setAmount] = useState('');
  const [change, setChange] = useState(0);
  const [quickAmounts, setQuickAmounts] = useState<number[]>([]);

  // Hızlı tutar butonları için tutarları hesapla
  useEffect(() => {
    const amounts = [];
    const roundedTotal = Math.ceil(total);

    // Toplam tutarın üzerindeki yuvarlak tutarlar
    amounts.push(roundedTotal);
    amounts.push(roundedTotal + 5);
    amounts.push(roundedTotal + 10);
    amounts.push(roundedTotal + 20);
    amounts.push(roundedTotal + 50);
    amounts.push(roundedTotal + 100);

    setQuickAmounts(amounts);
  }, [total]);

  // Tutar değiştiğinde para üstünü hesapla
  useEffect(() => {
    const numAmount = parseFloat(amount) || 0;
    const calculatedChange = numAmount - total;
    setChange(calculatedChange >= 0 ? calculatedChange : 0);
    onAmountChange(numAmount);
    onCalculateChange(calculatedChange >= 0 ? calculatedChange : 0);
  }, [amount, total, onAmountChange, onCalculateChange]);

  // Hızlı tutar seçimi
  const handleQuickAmount = (quickAmount: number) => {
    setAmount(quickAmount.toString());
  };

  // Para üstü dağılımını hesapla
  const calculateChangeBreakdown = (changeAmount: number) => {
    const breakdown = {
      '500': 0,
      '200': 0,
      '100': 0,
      '50': 0,
      '20': 0,
      '10': 0,
      '5': 0,
      '2': 0,
      '1': 0,
      '0.50': 0,
      '0.20': 0,
      '0.10': 0,
      '0.05': 0,
      '0.02': 0,
      '0.01': 0,
    };

    let remaining = changeAmount;
    const denominations = [500, 200, 100, 50, 20, 10, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01];

    for (const denom of denominations) {
      if (remaining >= denom) {
        const count = Math.floor(remaining / denom);
        breakdown[denom.toString() as keyof typeof breakdown] = count;
        remaining = Math.round((remaining - count * denom) * 100) / 100;
      }
    }

    return breakdown;
  };

  const changeBreakdown = calculateChangeBreakdown(change);

  return (
    <View style={[styles.container, { display: visible ? 'flex' : 'none' }]}>
      <View style={styles.header}>
        <Text style={styles.title}>{t('change.calculator', 'Para Üstü Hesaplama')}</Text>
        <TouchableOpacity onPress={onClose} style={styles.closeButton}>
          <Ionicons name="close" size={24} color={theme.textPrimary} />
        </TouchableOpacity>
      </View>

      <ScrollView style={styles.content} showsVerticalScrollIndicator={false}>
        {/* Toplam Tutar */}
        <View style={styles.totalSection}>
          <Text style={styles.totalLabel}>{t('change.total_amount', 'Toplam Tutar')}</Text>
          <Text style={styles.totalAmount}>{total.toFixed(2)}€</Text>
        </View>

        {/* Müşteri Verdiği Tutar */}
        <View style={styles.amountSection}>
          <Text style={styles.sectionTitle}>
            {t('change.customer_amount', 'Müşteri Verdiği Tutar')}
          </Text>
          <TextInput
            style={styles.amountInput}
            value={amount}
            onChangeText={setAmount}
            keyboardType="numeric"
            placeholder="0.00"
            placeholderTextColor={theme.textSecondary}
          />
        </View>

        {/* Hızlı Tutar Butonları */}
        <View style={styles.quickAmountsSection}>
          <Text style={styles.sectionTitle}>
            {t('change.quick_amounts', 'Hızlı Tutar Seçenekleri')}
          </Text>
          <View style={styles.quickAmountsGrid}>
            {quickAmounts.map((quickAmount) => (
              <TouchableOpacity
                key={quickAmount}
                style={[
                  styles.quickAmountButton,
                  parseFloat(amount) === quickAmount && styles.quickAmountButtonSelected,
                ]}
                onPress={() => {
                  handleQuickAmount(quickAmount);
                }}>
                <Text
                  style={[
                    styles.quickAmountText,
                    parseFloat(amount) === quickAmount && styles.quickAmountTextSelected,
                  ]}>
                  {quickAmount.toFixed(2)}€
                </Text>
              </TouchableOpacity>
            ))}
          </View>
        </View>

        {/* Para Üstü */}
        <View style={styles.changeSection}>
          <Text style={styles.sectionTitle}>{t('change.change_amount', 'Para Üstü')}</Text>
          <Text style={[styles.changeAmount, change < 0 && styles.changeAmountNegative]}>
            {change >= 0 ? '+' : ''}
            {change.toFixed(2)}€
          </Text>
        </View>

        {/* Para Üstü Dağılımı */}
        {change > 0 && (
          <View style={styles.breakdownSection}>
            <Text style={styles.sectionTitle}>{t('change.breakdown', 'Para Üstü Dağılımı')}</Text>
            <View style={styles.breakdownGrid}>
              {Object.entries(changeBreakdown)
                .filter(([_, count]) => count > 0)
                .map(([denom, count]) => (
                  <View key={denom} style={styles.breakdownItem}>
                    <Text style={styles.denominationText}>{denom}€</Text>
                    <Text style={styles.countText}>x{count}</Text>
                  </View>
                ))}
            </View>
          </View>
        )}

        {/* Uyarı */}
        {change < 0 && (
          <View style={styles.warningSection}>
            <Ionicons name="warning" size={20} color={theme.errorText} />
            <Text style={styles.warningText}>
              {t('change.insufficient_amount', 'Yetersiz Tutar')}
            </Text>
          </View>
        )}
      </ScrollView>

      {/* Onay Butonu */}
      <View style={styles.footer}>
        <TouchableOpacity
          style={[styles.confirmButton, (change < 0 || !amount) && styles.confirmButtonDisabled]}
          onPress={onConfirm}
          disabled={change < 0 || !amount}>
          <Ionicons name="checkmark" size={20} color={theme.textInverse} />
          <Text style={styles.confirmButtonText}>{t('change.confirm', 'Onayla')}</Text>
        </TouchableOpacity>
      </View>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderBottomWidth: 1,
    borderBottomColor: theme.border,
  },
  title: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
  },
  closeButton: {

    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
  },
  content: {
    flex: 1,
    padding: SoftSpacing.md,
  },
  totalSection: {
    alignItems: 'center',
    padding: SoftSpacing.lg,
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.lg,
    marginBottom: SoftSpacing.md,
  },
  totalLabel: {
    ...SoftTypography.body,
    color: theme.textInverse,
    marginBottom: SoftSpacing.xs,
  },
  totalAmount: {
    ...SoftTypography.h1,
    color: theme.textInverse,
    fontWeight: 'bold',
  },
  amountSection: {
    marginBottom: SoftSpacing.lg,
  },
  sectionTitle: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
    marginBottom: SoftSpacing.sm,
  },
  amountInput: {
    borderWidth: 2,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    fontSize: 24,
    textAlign: 'center',
    fontWeight: 'bold',
    color: theme.textPrimary,
  },
  quickAmountsSection: {
    marginBottom: SoftSpacing.lg,
  },
  quickAmountsGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  quickAmountButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flex: 1,
    minWidth: '30%',
    padding: SoftSpacing.md,
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    alignItems: 'center',
  },
  quickAmountButtonSelected: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
    borderColor: theme.accentDark,
  },
  quickAmountText: {
    ...SoftTypography.body,
    color: theme.textPrimary,
  },
  quickAmountTextSelected: {
    color: theme.textInverse,
    fontWeight: 'bold',
  },
  changeSection: {
    alignItems: 'center',
    padding: SoftSpacing.lg,
    backgroundColor: theme.successText,
    borderRadius: SoftRadius.lg,
    marginBottom: SoftSpacing.lg,
  },
  changeAmount: {
    ...SoftTypography.h1,
    color: theme.textInverse,
    fontWeight: 'bold',
  },
  changeAmountNegative: {
    color: theme.errorText,
  },
  breakdownSection: {
    marginBottom: SoftSpacing.lg,
  },
  breakdownGrid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  breakdownItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.sm,
    minWidth: '45%',
  },
  denominationText: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: 'bold',
    marginRight: SoftSpacing.xs,
  },
  countText: {
    ...SoftTypography.body,
    color: theme.textSecondary,
  },
  warningSection: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.errorBg,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.lg,
  },
  warningText: {
    ...SoftTypography.body,
    color: theme.errorText,
    marginLeft: SoftSpacing.sm,
  },
  footer: {
    padding: SoftSpacing.md,
    borderTopWidth: 1,
    borderTopColor: theme.border,
  },
  confirmButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: theme.accentDark,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.sm,
  },
  confirmButtonDisabled: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.border,
  },
  confirmButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.label,
    color: theme.textInverse,
    fontWeight: 'bold',
  },
});
}

export default ChangeCalculator;
