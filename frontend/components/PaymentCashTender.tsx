import React from 'react';
import { Pressable, StyleSheet, Text, TextInput, View } from 'react-native';

import { SoftColors, SoftRadius, SoftSpacing, SoftState, SoftTypography } from '../constants/SoftTheme';
import { formatPrice } from '../utils/formatPrice';

export type PaymentCashTenderProps = {
  presets: readonly number[];
  exactAmount: number;
  amountReceived: string;
  onAmountChange: (value: string) => void;
  onPresetPress: (amount: number) => void;
  onExactPress: () => void;
  changeAmount: number | null;
  insufficient: boolean;
  disabled: boolean;
  receivedLabel: string;
  receivedA11y: string;
  placeholder: string;
  optionalHint: string;
  belowTotalMessage: string;
  changeLabel: string;
  exactLabel: string;
};

export function PaymentCashTender({
  presets,
  exactAmount,
  amountReceived,
  onAmountChange,
  onPresetPress,
  onExactPress,
  changeAmount,
  insufficient,
  disabled,
  receivedLabel,
  receivedA11y,
  placeholder,
  optionalHint,
  belowTotalMessage,
  changeLabel,
  exactLabel,
}: PaymentCashTenderProps) {
  const exactSelected = amountReceived === exactAmount.toFixed(2) || amountReceived === exactAmount.toString();

  return (
    <View>
      <View style={styles.presetsContainer}>
        {presets.map((preset) => {
          const isPresetSelected = amountReceived === preset.toString();
          return (
            <Pressable
              key={preset}
              testID={`payment-quick-amount-${preset}`}
              style={({ pressed }) => [
                styles.presetButton,
                isPresetSelected && styles.presetButtonSelected,
                pressed && !disabled && SoftState.pressedScale,
                disabled && styles.disabled,
              ]}
              disabled={disabled}
              onPress={() => onPresetPress(preset)}
              accessibilityRole="button"
              accessibilityState={{ selected: isPresetSelected }}
              accessibilityLabel={`${formatPrice(preset)}${isPresetSelected ? ', ausgewählt' : ''}`}>
              <Text style={[styles.presetButtonText, isPresetSelected && styles.presetButtonTextSelected]}>
                {formatPrice(preset)}
              </Text>
            </Pressable>
          );
        })}
        <Pressable
          testID="payment-quick-amount-exact"
          style={({ pressed }) => [
            styles.presetButton,
            exactSelected && styles.presetButtonSelected,
            pressed && !disabled && SoftState.pressedScale,
            disabled && styles.disabled,
          ]}
          disabled={disabled}
          onPress={onExactPress}
          accessibilityRole="button"
          accessibilityState={{ selected: exactSelected }}
          accessibilityLabel={exactLabel}>
          <Text style={[styles.presetButtonText, exactSelected && styles.presetButtonTextSelected]}>
            {exactLabel}
          </Text>
        </Pressable>
      </View>

      <View style={styles.inputRow}>
        <Text style={styles.label}>{receivedLabel}</Text>
        <TextInput
          testID="payment-cash-amount"
          style={styles.amountInput}
          value={amountReceived}
          onChangeText={onAmountChange}
          placeholder={placeholder}
          keyboardType="decimal-pad"
          editable={!disabled}
          accessibilityLabel={receivedA11y}
          accessibilityHint={optionalHint}
        />
      </View>
      <Text style={styles.optionalHint}>{optionalHint}</Text>
      {insufficient ? (
        <Text style={styles.belowTotalHint} accessibilityRole="alert">
          {belowTotalMessage}
        </Text>
      ) : null}
      {changeAmount != null ? (
        <View style={styles.changeRow}>
          <Text style={styles.changeAmount} testID="payment-wechselgeld" accessibilityRole="text">
            {`${changeLabel} ${formatPrice(changeAmount)}`}
          </Text>
        </View>
      ) : null}
    </View>
  );
}

const styles = StyleSheet.create({
  presetsContainer: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
    marginBottom: SoftSpacing.sm,
  },
  presetButton: {
    paddingVertical: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.md,
    backgroundColor: SoftColors.bgSecondary,
    borderRadius: SoftRadius.md,
    borderWidth: 2,
    borderColor: SoftColors.borderLight,
    minWidth: 72,
    minHeight: 44,
    alignItems: 'center',
    justifyContent: 'center',
    flexGrow: 1,
  },
  presetButtonSelected: {
    borderColor: SoftColors.accent,
    backgroundColor: SoftColors.accentLight,
  },
  presetButtonText: {
    ...SoftTypography.priceSmall,
    color: SoftColors.textSecondary,
  },
  presetButtonTextSelected: {
    color: SoftColors.accentDark,
    fontWeight: '600',
  },
  disabled: {
    opacity: 0.45,
  },
  inputRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
    gap: SoftSpacing.sm,
  },
  label: {
    ...SoftTypography.label,
    color: SoftColors.textPrimary,
  },
  amountInput: {
    borderWidth: 2,
    borderColor: SoftColors.accent,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.sm,
    ...SoftTypography.priceTotal,
    color: SoftColors.textPrimary,
    textAlign: 'right',
    minWidth: 120,
  },
  optionalHint: {
    ...SoftTypography.caption,
    color: SoftColors.textMuted,
    marginTop: 4,
  },
  belowTotalHint: {
    ...SoftTypography.caption,
    color: SoftColors.error,
    marginTop: 4,
  },
  changeRow: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    paddingTop: SoftSpacing.sm,
    marginTop: SoftSpacing.xs,
    borderTopWidth: 1,
    borderTopColor: SoftColors.borderLight,
  },
  changeAmount: {
    ...SoftTypography.priceTotal,
    color: SoftColors.success,
  },
});
