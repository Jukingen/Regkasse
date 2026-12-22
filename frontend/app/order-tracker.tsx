/**
 * Customer online-order status tracker (public API).
 * Expo route: /order-tracker — React Native UI (not Ant Design).
 */

import { useLocalSearchParams } from 'expo-router';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  ActivityIndicator,
  KeyboardAvoidingView,
  Platform,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  TouchableOpacity,
  View,
} from 'react-native';

import { type SoftPalette } from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useOrderStatus } from '@/hooks/useOrderStatus';
import { normalizeCustomerTenantSlug } from '@/services/customerApp/customerTenantSlug';
import { getEnvDevTenantSlug } from '@/services/tenant/devTenant';
import { formatUserDateTime } from '@/utils/dateFormatter';

const STEP_KEYS = ['pending', 'accepted', 'preparing', 'ready', 'completed'] as const;

function statusColor(status: string, theme: SoftPalette): string {
  switch (status.toLowerCase()) {
    case 'pending':
      return theme.warningText;
    case 'accepted':
      return theme.infoText;
    case 'preparing':
      return theme.accentText;
    case 'ready':
      return theme.successText;
    case 'completed':
      return theme.successText;
    case 'cancelled':
      return theme.errorText;
    default:
      return theme.textSecondary;
  }
}

function stepIndex(status: string): number {
  if (status.toLowerCase() === 'cancelled') return -1;
  const idx = STEP_KEYS.indexOf(status.toLowerCase() as (typeof STEP_KEYS)[number]);
  return idx >= 0 ? idx : 0;
}

function firstParam(value: string | string[] | undefined): string {
  if (Array.isArray(value)) return value[0]?.trim() ?? '';
  return value?.trim() ?? '';
}

export default function OrderTrackerPage() {
  const { t } = useTranslation('orders');
  const theme = useSoftTheme();
  const styles = useMemo(() => createOrderTrackerStyles(theme), [theme]);
  const params = useLocalSearchParams<{
    tenant?: string | string[];
    order?: string | string[];
    orderNumber?: string | string[];
    phone?: string | string[];
  }>();
  const { order, isLoading, error, notFound, fetchOrder } = useOrderStatus();
  const [tenant, setTenant] = useState('');
  const [orderNumber, setOrderNumber] = useState('');
  const [phone, setPhone] = useState('');
  const autoFetched = useRef(false);

  useEffect(() => {
    const fromDeepLink =
      normalizeCustomerTenantSlug(firstParam(params.tenant)) ?? getEnvDevTenantSlug();
    if (fromDeepLink) setTenant(fromDeepLink);

    const fromOrder = firstParam(params.order) || firstParam(params.orderNumber);
    if (fromOrder) setOrderNumber(fromOrder);

    const fromPhone = firstParam(params.phone);
    if (fromPhone) setPhone(fromPhone);
  }, [params.tenant, params.order, params.orderNumber, params.phone]);

  const onSearch = useCallback(() => {
    void fetchOrder(tenant, orderNumber, phone || undefined);
  }, [fetchOrder, tenant, orderNumber, phone]);

  // Deep link / email: auto-fetch when tenant + order are present.
  useEffect(() => {
    if (autoFetched.current) return;
    const tSlug = normalizeCustomerTenantSlug(firstParam(params.tenant));
    const oNum = firstParam(params.order) || firstParam(params.orderNumber);
    const fromPhone = firstParam(params.phone);
    if (!tSlug || !oNum || !fromPhone) return;
    autoFetched.current = true;
    void fetchOrder(tSlug, oNum, fromPhone);
  }, [params.tenant, params.order, params.orderNumber, params.phone, fetchOrder]);

  const currentStep = useMemo(() => (order ? stepIndex(order.orderStatus) : -1), [order]);

  const money = (value: number, currency: string) => {
    try {
      return new Intl.NumberFormat('de-AT', { style: 'currency', currency }).format(value);
    } catch {
      return `€ ${value.toFixed(2)}`;
    }
  };

  const statusLabel = (status: string) => {
    const key = `tracker.status.${status.toLowerCase()}` as const;
    const translated = t(key);
    return translated === key ? status : translated;
  };

  const stepLabel = (step: (typeof STEP_KEYS)[number]) => t(`tracker.steps.${step}`);

  return (
    <KeyboardAvoidingView
      style={styles.flex}
      behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
    <ScrollView contentContainerStyle={styles.container} keyboardShouldPersistTaps="handled">
      <Text style={styles.title}>{t('tracker.title')}</Text>
      <Text style={styles.subtitle}>{t('tracker.subtitle')}</Text>

      <View style={styles.searchContainer}>
        <TextInput
          style={styles.input}
          placeholder={t('tracker.tenantPlaceholder')}
          placeholderTextColor={theme.textMuted}
          autoCapitalize="none"
          autoCorrect={false}
          value={tenant}
          onChangeText={setTenant}
        />
        <TextInput
          style={styles.input}
          placeholder={t('tracker.orderNumberPlaceholder')}
          placeholderTextColor={theme.textMuted}
          autoCapitalize="characters"
          autoCorrect={false}
          value={orderNumber}
          onChangeText={setOrderNumber}
          onSubmitEditing={onSearch}
          returnKeyType="search"
        />
        <TouchableOpacity
          style={[styles.searchButton, isLoading && styles.buttonDisabled]}
          onPress={onSearch}
          disabled={isLoading}
          accessibilityRole="button"
          accessibilityLabel={t('tracker.search')}>
          {isLoading ? (
            <ActivityIndicator color={theme.textInverse} />
          ) : (
            <Text style={styles.searchButtonText}>{t('tracker.search')}</Text>
          )}
        </TouchableOpacity>
      </View>

      <TextInput
        style={styles.input}
        placeholder={t('tracker.phonePlaceholder')}
        placeholderTextColor={theme.textMuted}
        keyboardType="phone-pad"
        value={phone}
        onChangeText={setPhone}
        onSubmitEditing={onSearch}
      />

      {error === 'missing_params' ? (
        <Text style={styles.error}>{t('tracker.missingParams')}</Text>
      ) : null}
      {error === 'fetch_failed' ? (
        <Text style={styles.error}>{t('tracker.fetchFailed')}</Text>
      ) : null}
      {notFound ? (
        <View style={styles.errorBox}>
          <Text style={styles.errorBoxText}>{t('tracker.notFound')}</Text>
        </View>
      ) : null}

      {isLoading && !order ? (
        <View style={styles.loadingContainer}>
          <ActivityIndicator size="large" color={theme.accentDark} />
        </View>
      ) : null}

      {order ? (
        <View style={styles.orderCard}>
          <View style={styles.orderHeader}>
            <Text style={styles.orderNumber}>#{order.orderNumber}</Text>
            <View
              style={[
                styles.statusBadge,
                {
                  backgroundColor:
                    order.orderStatus.toLowerCase() === 'cancelled' ? theme.errorBg : theme.bgSecondary,
                },
              ]}>
              <Text style={[styles.statusBadgeText, { color: statusColor(order.orderStatus, theme) }]}>
                {statusLabel(order.orderStatus)}
              </Text>
            </View>
          </View>

          <View style={styles.orderInfo}>
            <Text style={styles.orderTotal}>
              {t('tracker.total')}: {money(order.total, order.currency)}
            </Text>
            {order.createdAt ? (
              <Text style={styles.orderDate}>
                {formatUserDateTime(order.createdAt) || '—'}
              </Text>
            ) : null}
          </View>

          {order.customerDisplayName ? (
            <View style={styles.customerRow}>
              <Text style={styles.customerLabel}>{t('tracker.customer')}</Text>
              <Text style={styles.customerValue}>{order.customerDisplayName}</Text>
            </View>
          ) : null}

          {currentStep >= 0 ? (
            <View style={styles.stepsContainer}>
              {STEP_KEYS.map((step, index) => {
                const completed = index <= currentStep;
                const current = index === currentStep;
                const showConnector = index < STEP_KEYS.length - 1;
                return (
                  <React.Fragment key={step}>
                    <View style={styles.stepWrapper}>
                      <View
                        style={[
                          styles.stepCircle,
                          completed && styles.stepCompleted,
                          current && styles.stepCurrent,
                        ]}>
                        <Text style={[styles.stepNumber, completed && styles.stepNumberCompleted]}>
                          {completed ? '✓' : String(index + 1)}
                        </Text>
                      </View>
                      <Text
                        style={[styles.stepLabel, completed && styles.stepLabelCompleted]}
                        numberOfLines={2}>
                        {stepLabel(step)}
                      </Text>
                    </View>
                    {showConnector ? (
                      <View
                        style={[
                          styles.stepConnector,
                          index < currentStep && styles.stepConnectorCompleted,
                        ]}
                      />
                    ) : null}
                  </React.Fragment>
                );
              })}
            </View>
          ) : (
            <View
              style={[
                styles.statusBadge,
                { backgroundColor: theme.errorBg, alignSelf: 'flex-start' },
              ]}>
              <Text style={[styles.statusBadgeText, { color: theme.errorText }]}>
                {statusLabel('cancelled')}
              </Text>
            </View>
          )}
        </View>
      ) : null}
    </ScrollView>
    </KeyboardAvoidingView>
  );
}

function createOrderTrackerStyles(theme: SoftPalette) {
  return StyleSheet.create({
    flex: {
      flex: 1,
      backgroundColor: theme.bgPrimary,
    },
    container: {
      padding: 16,
      paddingBottom: 40,
      backgroundColor: theme.bgPrimary,
      flexGrow: 1,
    },
    title: {
      fontSize: 24,
      fontWeight: '700',
      color: theme.textPrimary,
      marginBottom: 8,
    },
    subtitle: {
      fontSize: 14,
      color: theme.textSecondary,
      marginBottom: 16,
    },
    searchContainer: {
      gap: 8,
      marginBottom: 12,
    },
    input: {
      minHeight: 44,
      backgroundColor: theme.bgCard,
      borderWidth: 1,
      borderColor: theme.border,
      borderRadius: 8,
      paddingHorizontal: 14,
      paddingVertical: 12,
      fontSize: 16,
      color: theme.textPrimary,
    },
    searchButton: {
      backgroundColor: theme.accentDark,
      borderRadius: 8,
      paddingVertical: 14,
      paddingHorizontal: 16,
      alignItems: 'center',
      justifyContent: 'center',
      marginBottom: 12,
    },
    buttonDisabled: {
      opacity: 0.7,
    },
    searchButtonText: {
      color: theme.textInverse,
      fontSize: 16,
      fontWeight: '600',
    },
    loadingContainer: {
      alignItems: 'center',
      padding: 32,
    },
    error: {
      color: theme.errorText,
      marginBottom: 12,
    },
    errorBox: {
      backgroundColor: theme.errorBg,
      padding: 12,
      borderRadius: 8,
      marginBottom: 12,
    },
    errorBoxText: {
      color: theme.errorText,
    },
    orderCard: {
      backgroundColor: theme.bgCard,
      borderRadius: 12,
      padding: 16,
      borderWidth: 1,
      borderColor: theme.border,
    },
    orderHeader: {
      flexDirection: 'row',
      justifyContent: 'space-between',
      alignItems: 'center',
      marginBottom: 12,
    },
    orderNumber: {
      fontSize: 18,
      fontWeight: '600',
      color: theme.textPrimary,
    },
    statusBadge: {
      paddingHorizontal: 12,
      paddingVertical: 4,
      borderRadius: 12,
    },
    statusBadgeText: {
      color: theme.textPrimary,
      fontWeight: '600',
      fontSize: 12,
    },
    orderInfo: {
      flexDirection: 'row',
      justifyContent: 'space-between',
      alignItems: 'center',
      marginBottom: 12,
    },
    orderTotal: {
      fontSize: 16,
      fontWeight: '600',
      color: theme.accentText,
    },
    orderDate: {
      fontSize: 14,
      color: theme.textSecondary,
    },
    customerRow: {
      flexDirection: 'row',
      justifyContent: 'space-between',
      marginBottom: 16,
      paddingBottom: 12,
      borderBottomWidth: StyleSheet.hairlineWidth,
      borderBottomColor: theme.border,
    },
    customerLabel: {
      fontSize: 14,
      color: theme.textSecondary,
    },
    customerValue: {
      fontSize: 14,
      color: theme.textPrimary,
    },
    stepsContainer: {
      flexDirection: 'row',
      alignItems: 'flex-start',
      marginTop: 8,
    },
    stepWrapper: {
      alignItems: 'center',
      flex: 1,
    },
    stepCircle: {
      width: 32,
      height: 32,
      borderRadius: 16,
      backgroundColor: theme.bgSecondary,
      justifyContent: 'center',
      alignItems: 'center',
      marginBottom: 6,
    },
    stepCompleted: {
      backgroundColor: theme.accentDark,
    },
    stepCurrent: {
      backgroundColor: theme.accentDark,
    },
    stepNumber: {
      fontSize: 14,
      color: theme.textSecondary,
      fontWeight: '600',
    },
    stepNumberCompleted: {
      color: theme.textInverse,
    },
    stepLabel: {
      fontSize: 10,
      color: theme.textMuted,
      textAlign: 'center',
      paddingHorizontal: 2,
    },
    stepLabelCompleted: {
      color: theme.textPrimary,
      fontWeight: '600',
    },
    stepConnector: {
      width: 12,
      height: 2,
      backgroundColor: theme.border,
      marginTop: 15,
      marginHorizontal: -2,
    },
    stepConnectorCompleted: {
      backgroundColor: theme.successText,
    },
  });
}
