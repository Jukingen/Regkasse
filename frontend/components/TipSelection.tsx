import React from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, Text, TextInput, View } from 'react-native';

import { SoftColors, SoftSpacing } from '../constants/SoftTheme';
import { formatPrice } from '../utils/formatPrice';
import { buildTipLine, parseCustomTip, resolveTipEuros } from '../utils/posTip';

type TipSelectionProps = {
  options: number[];
  baseAmount: number;
  selectedPercent: number | null;
  customText: string;
  onSelectPercent: (percent: number | null) => void;
  onCustomText: (text: string) => void;
  disabled?: boolean;
};

export function TipSelection({
  options,
  baseAmount,
  selectedPercent,
  customText,
  onSelectPercent,
  onCustomText,
  disabled = false,
}: TipSelectionProps) {
  const { t } = useTranslation('checkout');
  const customInvalid = customText.trim().length > 0 && parseCustomTip(customText) == null;
  const amount = resolveTipEuros({ baseAmount, selectedPercent, customText });
  const line = buildTipLine(amount);
  const noneSelected = customText.trim().length === 0 && selectedPercent == null;

  return (
    <View style={styles.wrap} testID="tip-selection">
      <Text style={styles.title}>{t('posFlow.payment.tip.title')}</Text>
      <View style={styles.row}>
        {options.map((percent) => {
          const selected = customText.trim().length === 0 && selectedPercent === percent;
          return (
            <Pressable
              key={percent}
              testID={`tip-percent-${percent}`}
              disabled={disabled}
              accessibilityRole="button"
              accessibilityState={{ selected, disabled }}
              accessibilityLabel={t('posFlow.payment.tip.percentA11y', { percent })}
              onPress={() => {
                onCustomText('');
                onSelectPercent(percent);
              }}
              style={[styles.button, selected && styles.buttonSelected]}
            >
              <Text style={[styles.buttonText, selected && styles.buttonTextSelected]}>{`${percent} %`}</Text>
            </Pressable>
          );
        })}
        <Pressable
          testID="tip-none"
          disabled={disabled}
          accessibilityRole="button"
          accessibilityState={{ selected: noneSelected, disabled }}
          accessibilityLabel={t('posFlow.payment.tip.none')}
          onPress={() => {
            onCustomText('');
            onSelectPercent(null);
          }}
          style={[styles.button, noneSelected && styles.buttonSelected]}
        >
          <Text style={[styles.buttonText, noneSelected && styles.buttonTextSelected]}>
            {t('posFlow.payment.tip.none')}
          </Text>
        </Pressable>
      </View>
      <TextInput
        testID="tip-custom"
        value={customText}
        editable={!disabled}
        onChangeText={(text) => {
          onSelectPercent(null);
          onCustomText(text);
        }}
        keyboardType="decimal-pad"
        placeholder={t('posFlow.payment.tip.customPlaceholder')}
        placeholderTextColor={SoftColors.textMuted}
        accessibilityLabel={t('posFlow.payment.tip.customA11y')}
        style={styles.input}
      />
      {customInvalid ? (
        <Text style={styles.invalid} accessibilityRole="alert">
          {t('posFlow.payment.tip.customInvalid')}
        </Text>
      ) : null}
      {line ? (
        <View style={styles.line} testID="tip-line">
          <Text style={styles.lineName}>{line.name}</Text>
          <Text style={styles.lineAmount}>{formatPrice(line.unitPrice)}</Text>
        </View>
      ) : null}
      <Text style={styles.hint}>{t('posFlow.payment.tip.notOnReceipt')}</Text>
    </View>
  );
}

const styles = StyleSheet.create({
  wrap: { marginTop: SoftSpacing.sm },
  title: { color: SoftColors.textPrimary, fontWeight: '600', marginBottom: SoftSpacing.xs },
  row: { flexDirection: 'row', flexWrap: 'wrap', gap: SoftSpacing.xs },
  button: {
    borderWidth: 1,
    borderColor: SoftColors.border,
    borderRadius: 8,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.sm,
    minHeight: 44,
    minWidth: 44,
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: SoftColors.bgCard,
  },
  buttonSelected: { borderColor: SoftColors.accentDark, backgroundColor: SoftColors.accentLight },
  buttonText: { color: SoftColors.textPrimary },
  buttonTextSelected: { fontWeight: '700' },
  input: {
    marginTop: SoftSpacing.sm,
    borderWidth: 1,
    borderColor: SoftColors.border,
    borderRadius: 8,
    paddingHorizontal: 12,
    paddingVertical: 12,
    minHeight: 44,
    color: SoftColors.textPrimary,
  },
  invalid: { color: SoftColors.error, marginTop: SoftSpacing.xs },
  line: {
    marginTop: SoftSpacing.sm,
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  lineName: { color: SoftColors.textPrimary, fontWeight: '600' },
  lineAmount: { color: SoftColors.textPrimary, fontWeight: '600' },
  hint: { color: SoftColors.textMuted, marginTop: SoftSpacing.xs },
});
