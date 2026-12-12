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
  Modal,
  TouchableOpacity,
  TextInput,
  ScrollView,
  Alert,
} from 'react-native';

import { couponService, Coupon, CouponValidationResult } from '../services/api/couponService';
import { WaveLoader } from '../src/components/common/WaveLoader';
import { formatUserDate } from '../utils/dateFormatter';

interface CouponModalProps {
  visible: boolean;
  onClose: () => void;
  onCouponApplied: (coupon: Coupon, discountAmount: number) => void;
  totalAmount: number;
  customerId?: string;
}

export default function CouponModal({
  visible,
  onClose,
  onCouponApplied,
  totalAmount,
  customerId,
}: CouponModalProps) {
  const { t } = useTranslation('cart');
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [couponCode, setCouponCode] = useState('');
  const [activeCoupons, setActiveCoupons] = useState<Coupon[]>([]);
  const [loading, setLoading] = useState(false);
  const [validating, setValidating] = useState(false);
  const [validationResult, setValidationResult] = useState<CouponValidationResult | null>(null);

  useEffect(() => {
    if (visible) {
      loadActiveCoupons();
    }
  }, [visible]);

  const loadActiveCoupons = async () => {
    try {
      setLoading(true);
      const coupons = await couponService.getActiveCoupons();
      setActiveCoupons(coupons);
    } catch (error) {
      console.error('Failed to load active coupons:', error);
      Alert.alert(t('common:error', { defaultValue: 'Fehler' }), t('couponLoadError'));
    } finally {
      setLoading(false);
    }
  };

  const validateCoupon = async () => {
    if (!couponCode.trim()) {
      Alert.alert(t('common:error', { defaultValue: 'Fehler' }), t('invalidCouponCode'));
      return;
    }

    try {
      setValidating(true);
      const result = await couponService.validateCoupon({
        code: couponCode.trim(),
        totalAmount,
        customerId,
      });
      setValidationResult(result);
    } catch (error: unknown) {
      console.error('Failed to validate coupon:', error);
      const message = error instanceof Error ? error.message : t('invalidOrExpiredCoupon');
      Alert.alert(t('common:error', { defaultValue: 'Fehler' }), message);
    } finally {
      setValidating(false);
    }
  };

  const applyCoupon = () => {
    if (validationResult?.isValid && validationResult.coupon) {
      onCouponApplied(validationResult.coupon, validationResult.discountAmount);
      setCouponCode('');
      setValidationResult(null);
      onClose();
    }
  };

  const selectCoupon = (coupon: Coupon) => {
    setCouponCode(coupon.code);
    void validateCoupon();
  };

  const formatDiscountValue = (coupon: Coupon) => {
    switch (coupon.discountType) {
      case 'Percentage':
        return `${coupon.discountValue}%`;
      case 'FixedAmount':
        return `€${coupon.discountValue.toFixed(2)}`;
      case 'BuyOneGetOne':
        return t('buyOneGetOne');
      case 'FreeShipping':
        return t('couponFreeShipping');
      default:
        return '';
    }
  };

  const formatDate = (dateString: string) => formatUserDate(dateString);

  return (
    <Modal visible={visible} animationType="slide" transparent onRequestClose={onClose}>
      <View style={styles.overlay}>
        <View style={styles.container}>
          <View style={styles.header}>
            <Text style={styles.title}>
              <Ionicons name="pricetag" size={24} color={theme.accentDark} />{' '}
              {t('couponModalTitle')}
            </Text>
            <TouchableOpacity style={styles.closeButton} onPress={onClose}>
              <Ionicons name="close" size={24} color={theme.textSecondary} />
            </TouchableOpacity>
          </View>

          <View style={styles.inputSection}>
            <Text style={styles.label}>{t('couponCodeLabel')}</Text>
            <View style={styles.inputContainer}>
              <TextInput
                style={styles.input}
                value={couponCode}
                onChangeText={setCouponCode}
                placeholder={t('couponCodePlaceholder')}
                autoCapitalize="characters"
                autoCorrect={false}
              />
              <TouchableOpacity
                style={[styles.validateButton, validating && styles.validateButtonDisabled]}
                onPress={validateCoupon}
                disabled={validating}>
                {validating ? (
                  <WaveLoader size={18} color={theme.textInverse} />
                ) : (
                  <Ionicons name="checkmark" size={20} color={theme.textInverse} />
                )}
              </TouchableOpacity>
            </View>
          </View>

          {validationResult && (
            <View
              style={[
                styles.validationResult,
                validationResult.isValid ? styles.validResult : styles.invalidResult,
              ]}>
              <Ionicons
                name={validationResult.isValid ? 'checkmark-circle' : 'close-circle'}
                size={24}
                color={validationResult.isValid ? theme.successText : theme.errorText}
              />
              <Text
                style={[
                  styles.validationText,
                  validationResult.isValid ? styles.validText : styles.invalidText,
                ]}>
                {validationResult.isValid
                  ? validationResult.message
                  : validationResult.errorMessage}
              </Text>
              {validationResult.isValid && (
                <Text style={styles.discountAmount}>
                  {t('couponDiscountLabel', {
                    amount: `€${validationResult.discountAmount.toFixed(2)}`,
                  })}
                </Text>
              )}
            </View>
          )}

          {validationResult?.isValid && (
            <TouchableOpacity style={styles.applyButton} onPress={applyCoupon}>
              <Ionicons name="checkmark" size={20} color={theme.textInverse} />
              <Text style={styles.applyButtonText}>{t('applyCoupon')}</Text>
            </TouchableOpacity>
          )}

          <View style={styles.divider}>
            <Text style={styles.dividerText}>{t('activeCoupons')}</Text>
          </View>

          <ScrollView style={styles.couponsList}>
            {loading ? (
              <WaveLoader size={32} color={theme.accentDark} />
            ) : activeCoupons.length === 0 ? (
              <Text style={styles.noCouponsText}>{t('noActiveCoupons')}</Text>
            ) : (
              activeCoupons.map((coupon) => (
                <TouchableOpacity
                  key={coupon.id}
                  style={styles.couponItem}
                  onPress={() => {
                    selectCoupon(coupon);
                  }}>
                  <View style={styles.couponHeader}>
                    <Text style={styles.couponCode}>{coupon.code}</Text>
                    <Text style={styles.couponDiscount}>{formatDiscountValue(coupon)}</Text>
                  </View>
                  <Text style={styles.couponName}>{coupon.name}</Text>
                  {coupon.description && (
                    <Text style={styles.couponDescription}>{coupon.description}</Text>
                  )}
                  <View style={styles.couponDetails}>
                    <Text style={styles.couponDetail}>
                      {t('couponMinAmount', {
                        amount: `€${coupon.minimumAmount.toFixed(2)}`,
                      })}
                    </Text>
                    <Text style={styles.couponDetail}>
                      {t('couponValidity', {
                        from: formatDate(coupon.validFrom),
                        until: formatDate(coupon.validUntil),
                      })}
                    </Text>
                    {coupon.usageLimit > 0 && (
                      <Text style={styles.couponDetail}>
                        {t('couponUsage', {
                          used: coupon.usedCount,
                          limit: coupon.usageLimit,
                        })}
                      </Text>
                    )}
                  </View>
                </TouchableOpacity>
              ))
            )}
          </ScrollView>
        </View>
      </View>
    </Modal>
  );
}

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  overlay: {
    flex: 1,
    backgroundColor: 'rgba(0, 0, 0, 0.5)',
    justifyContent: 'center',
    alignItems: 'center',
  },
  container: {
    width: '90%',
    maxWidth: 500,
    maxHeight: '80%',
    backgroundColor: theme.bgPrimary,
    borderRadius: SoftRadius.lg,
    shadowColor: '#000',
    shadowOffset: {
      width: 0,
      height: 2,
    },
    shadowOpacity: 0.25,
    shadowRadius: 3.84,
    elevation: 5,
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
    fontSize: 20,
    fontWeight: '600',
    color: theme.textPrimary,
    flexDirection: 'row',
    alignItems: 'center',
  },
  closeButton: {

    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
  },
  inputSection: {
    padding: SoftSpacing.lg,
  },
  label: {
    fontSize: 16,
    fontWeight: '500',
    color: theme.textPrimary,
    marginBottom: SoftSpacing.sm,
  },
  inputContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.sm,
  },
  input: {
    flex: 1,
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    fontSize: 16,
    color: theme.textPrimary,
    backgroundColor: theme.bgCard,
  },
  validateButton: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.sm,
    justifyContent: 'center',
    alignItems: 'center',
  },
  validateButtonDisabled: {

    minHeight: SoftPosUi.touchTargetMin,
    opacity: 0.6,
  },
  validationResult: {
    flexDirection: 'row',
    alignItems: 'center',
    marginHorizontal: SoftSpacing.lg,
    marginBottom: SoftSpacing.md,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.sm,
    flexWrap: 'wrap',
  },
  validResult: {
    backgroundColor: theme.successBg,
  },
  invalidResult: {
    backgroundColor: theme.errorBg,
  },
  validationText: {
    flex: 1,
    fontSize: 14,
  },
  validText: {
    color: theme.successText,
  },
  invalidText: {
    color: theme.errorText,
  },
  discountAmount: {
    width: '100%',
    fontSize: 14,
    fontWeight: '600',
    color: theme.successText,
    marginTop: SoftSpacing.xs,
  },
  applyButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    backgroundColor: theme.accentDark,
    marginHorizontal: SoftSpacing.lg,
    marginBottom: SoftSpacing.md,
    paddingVertical: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    gap: SoftSpacing.sm,
  },
  applyButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    color: theme.textInverse,
    fontSize: 16,
    fontWeight: '600',
  },
  divider: {
    paddingHorizontal: SoftSpacing.lg,
    paddingVertical: SoftSpacing.sm,
    borderTopWidth: 1,
    borderTopColor: theme.border,
  },
  dividerText: {
    fontSize: 14,
    fontWeight: '600',
    color: theme.textSecondary,
  },
  couponsList: {
    paddingHorizontal: SoftSpacing.lg,
    paddingBottom: SoftSpacing.lg,
  },
  noCouponsText: {
    textAlign: 'center',
    color: theme.textSecondary,
    paddingVertical: SoftSpacing.lg,
  },
  couponItem: {
    borderWidth: 1,
    borderColor: theme.border,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
  },
  couponHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.xs,
  },
  couponCode: {
    fontSize: 16,
    fontWeight: '700',
    color: theme.accentDark,
  },
  couponDiscount: {
    fontSize: 14,
    fontWeight: '600',
    color: theme.successText,
  },
  couponName: {
    fontSize: 14,
    fontWeight: '500',
    color: theme.textPrimary,
    marginBottom: SoftSpacing.xs,
  },
  couponDescription: {
    fontSize: 12,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.sm,
  },
  couponDetails: {
    gap: 2,
  },
  couponDetail: {
    fontSize: 12,
    color: theme.textSecondary,
  },
});
}
