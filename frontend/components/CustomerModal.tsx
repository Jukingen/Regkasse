import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useState } from 'react';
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

import {
  SoftPosUi,
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { customerService, Customer } from '../services/api/customerService';
import { WaveLoader } from '../src/components/common/WaveLoader';

interface CustomerModalProps {
  visible: boolean;
  onClose: () => void;
  onCustomerSelected: (customer: Customer) => void;
  selectedCustomer?: Customer;
}

export default function CustomerModal({
  visible,
  onClose,
  onCustomerSelected,
  selectedCustomer,
}: CustomerModalProps) {
  const { t } = useTranslation(['customers', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => composeCustomerModalStyles(theme), [theme]);
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [filteredCustomers, setFilteredCustomers] = useState<Customer[]>([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [loading, setLoading] = useState(false);
  const [selectedCategory, setSelectedCategory] = useState<'Regular' | 'Premium' | 'VIP' | 'all'>(
    'all'
  );

  useEffect(() => {
    if (visible) {
      loadCustomers();
    }
  }, [visible]);

  useEffect(() => {
    filterCustomers();
  }, [customers, searchQuery, selectedCategory]);

  const loadCustomers = async () => {
    try {
      setLoading(true);
      const allCustomers = await customerService.getAll();
      setCustomers(allCustomers);
    } catch (error) {
      console.error('Failed to load customers:', error);
      Alert.alert(t('common:error'), t('customers:errorLoading'));
    } finally {
      setLoading(false);
    }
  };

  const filterCustomers = () => {
    let filtered = customers;

    // Kategori filtresi
    if (selectedCategory !== 'all') {
      filtered = filtered.filter((customer) => customer.category === selectedCategory);
    }

    // Arama filtresi
    if (searchQuery.trim()) {
      const query = searchQuery.toLowerCase();
      filtered = filtered.filter(
        (customer) =>
          customer.name.toLowerCase().includes(query) ||
          customer.email?.toLowerCase().includes(query) ||
          customer.phone?.includes(query)
      );
    }

    setFilteredCustomers(filtered);
  };

  const handleCustomerSelect = (customer: Customer) => {
    onCustomerSelected(customer);
    onClose();
  };

  const getCategoryDisplayName = (category: string) => {
    switch (category) {
      case 'Regular':
        return t('customers:regular');
      case 'VIP':
        return t('customers:vip');
      case 'Premium':
        return t('customers:premium');
      default:
        return category;
    }
  };

  const getCategoryColor = (category: string) => {
    switch (category) {
      case 'VIP':
        return theme.warningText;
      case 'Premium':
        return theme.accentDark;
      default:
        return theme.successText;
    }
  };

  const formatCurrency = (amount: number) => {
    return `€${amount.toFixed(2)}`;
  };

  return (
    <Modal visible={visible} animationType="slide" transparent onRequestClose={onClose}>
      <View style={styles.overlay}>
        <View style={styles.container}>
          <View style={styles.header}>
            <Text style={styles.title}>
              <Ionicons name="people" size={24} color={theme.accentDark} />{' '}
              {t('customers:selectionTitle')}
            </Text>
            <TouchableOpacity style={styles.closeButton} onPress={onClose}>
              <Ionicons name="close" size={24} color={theme.textSecondary} />
            </TouchableOpacity>
          </View>

          <View style={styles.searchSection}>
            <TextInput
              style={styles.searchInput}
              value={searchQuery}
              onChangeText={setSearchQuery}
              placeholder={t('customers:searchPlaceholder')}
              autoCapitalize="none"
              autoCorrect={false}
            />
          </View>

          <ScrollView
            horizontal
            style={styles.categoryFilter}
            showsHorizontalScrollIndicator={false}>
            <TouchableOpacity
              style={[styles.categoryChip, selectedCategory === 'all' && styles.categoryChipActive]}
              onPress={() => {
                setSelectedCategory('all');
              }}>
              <Text
                style={[
                  styles.categoryChipText,
                  selectedCategory === 'all' && styles.categoryChipTextActive,
                ]}>
                {t('customers:all')}
              </Text>
            </TouchableOpacity>
            {(['Regular', 'Premium', 'VIP'] as const).map((category) => (
              <TouchableOpacity
                key={category}
                style={[
                  styles.categoryChip,
                  selectedCategory === category && styles.categoryChipActive,
                ]}
                onPress={() => {
                  setSelectedCategory(category);
                }}>
                <Text
                  style={[
                    styles.categoryChipText,
                    selectedCategory === category && styles.categoryChipTextActive,
                  ]}>
                  {getCategoryDisplayName(category)}
                </Text>
              </TouchableOpacity>
            ))}
          </ScrollView>

          <ScrollView style={styles.customersList}>
            {loading ? (
              <WaveLoader size={32} color={theme.accentDark} />
            ) : filteredCustomers.length === 0 ? (
              <Text style={styles.noCustomersText}>
                {searchQuery.trim() ? t('customers:noSearchResults') : t('customers:noResults')}
              </Text>
            ) : (
              filteredCustomers.map((customer) => (
                <TouchableOpacity
                  key={customer.id}
                  style={[
                    styles.customerItem,
                    selectedCustomer?.id === customer.id && styles.customerItemSelected,
                  ]}
                  onPress={() => {
                    handleCustomerSelect(customer);
                  }}>
                  <View style={styles.customerHeader}>
                    <View style={styles.customerInfo}>
                      <Text style={styles.customerName}>{customer.name}</Text>
                      <View style={styles.customerBadges}>
                        <View
                          style={[
                            styles.categoryBadge,
                            { backgroundColor: getCategoryColor(customer.category) + '20' },
                          ]}>
                          <Text
                            style={[
                              styles.categoryBadgeText,
                              { color: getCategoryColor(customer.category) },
                            ]}>
                            {getCategoryDisplayName(customer.category)}
                          </Text>
                        </View>
                        {customer.discountPercentage > 0 && (
                          <View
                            style={[
                              styles.categoryBadge,
                              { backgroundColor: theme.successBg },
                            ]}>
                            <Text
                              style={[styles.categoryBadgeText, { color: theme.successText }]}>
                              %{customer.discountPercentage} {t('customers:discount')}
                            </Text>
                          </View>
                        )}
                      </View>
                    </View>
                  </View>

                  <View style={styles.customerDetails}>
                    {customer.email && (
                      <Text style={styles.customerDetail}>
                        <Ionicons name="mail" size={14} color={theme.textSecondary} />{' '}
                        {customer.email}
                      </Text>
                    )}
                    {customer.phone && (
                      <Text style={styles.customerDetail}>
                        <Ionicons name="call" size={14} color={theme.textSecondary} />{' '}
                        {customer.phone}
                      </Text>
                    )}
                    {customer.address && (
                      <Text style={styles.customerDetail}>
                        <Ionicons name="location" size={14} color={theme.textSecondary} />{' '}
                        {customer.address}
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

const customerModalLayout = StyleSheet.create({
  overlay: { flex: 1, justifyContent: 'center', alignItems: 'center' },
  container: {
    width: '90%',
    maxWidth: 500,
    maxHeight: '80%',
    borderRadius: SoftRadius.lg,
    ...SoftShadows.md,
  },
  header: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
  },
  title: { ...SoftTypography.h2, flexDirection: 'row', alignItems: 'center' },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
    alignItems: 'center',
    justifyContent: 'center',
  },
  searchSection: { padding: SoftSpacing.lg, paddingBottom: SoftSpacing.md },
  searchInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    minHeight: SoftPosUi.touchTargetMin,
    ...SoftTypography.h3,
  },
  categoryFilter: { paddingHorizontal: SoftSpacing.lg, paddingBottom: SoftSpacing.md },
  categoryChip: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.xl,
    borderWidth: 1,
    marginRight: SoftSpacing.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  categoryChipText: { ...SoftTypography.priceSmall },
  categoryChipTextActive: { fontWeight: '500' },
  customersList: { flex: 1, paddingHorizontal: SoftSpacing.lg },
  noCustomersText: { textAlign: 'center', ...SoftTypography.h3, paddingVertical: SoftSpacing.xl },
  customerItem: {
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
  },
  customerHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'flex-start',
    marginBottom: SoftSpacing.sm,
  },
  customerInfo: { flex: 1 },
  customerName: { ...SoftTypography.h2, marginBottom: SoftSpacing.xs },
  customerBadges: { flexDirection: 'row', gap: SoftSpacing.xs },
  categoryBadge: {
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
  },
  categoryBadgeText: { ...SoftTypography.caption, fontWeight: '500' },
  customerStats: { alignItems: 'flex-end' },
  loyaltyPoints: { ...SoftTypography.priceSmall, fontWeight: '500' },
  totalSpent: { ...SoftTypography.priceSmall, fontWeight: '500' },
  customerDetails: { gap: SoftSpacing.xs },
  customerDetail: { ...SoftTypography.priceSmall, flexDirection: 'row', alignItems: 'center' },
});

function createCustomerModalColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    overlay: { backgroundColor: theme.overlay },
    container: { backgroundColor: theme.bgPrimary },
    header: { borderBottomColor: theme.border },
    title: { color: theme.textPrimary },
    searchInput: { borderColor: theme.border, color: theme.textPrimary },
    categoryChip: { backgroundColor: theme.bgCard, borderColor: theme.border },
    categoryChipActive: { backgroundColor: theme.accentDark, borderColor: theme.accentDark },
    categoryChipText: { color: theme.textSecondary },
    categoryChipTextActive: { color: theme.textInverse },
    noCustomersText: { color: theme.textSecondary },
    customerItem: { backgroundColor: theme.bgCard, borderColor: theme.border },
    customerItemSelected: { borderColor: theme.accentDark, backgroundColor: theme.bgAccent },
    customerName: { color: theme.textPrimary },
    loyaltyPoints: { color: theme.accentDark },
    totalSpent: { color: theme.successText },
    customerDetail: { color: theme.textSecondary },
  });
}

type CustomerModalColorStyles = ReturnType<typeof createCustomerModalColorStyles>;

function composeCustomerModalStyles(theme: SoftPalette) {
  const colorStyles = createCustomerModalColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(customerModalLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (customerModalLayout as Record<string, object>)[key];
    const color = (colorStyles as CustomerModalColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof customerModalLayout & CustomerModalColorStyles;
}
