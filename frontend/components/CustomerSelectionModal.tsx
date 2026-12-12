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
  FlatList,
  Alert,
} from 'react-native';

import { customerService, Customer } from '../services/api/customerService';
import { WaveLoader } from '../src/components/common/WaveLoader';

interface CustomerSelectionModalProps {
  visible: boolean;
  onClose: () => void;
  onCustomerSelected: (customer: Customer) => void;
  selectedCustomer?: Customer;
}

export default function CustomerSelectionModal({
  visible,
  onClose,
  onCustomerSelected,
  selectedCustomer,
}: CustomerSelectionModalProps) {
  const { t } = useTranslation('customers');
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [searchQuery, setSearchQuery] = useState('');
  const [customers, setCustomers] = useState<Customer[]>([]);
  const [filteredCustomers, setFilteredCustomers] = useState<Customer[]>([]);
  const [loading, setLoading] = useState(false);
  const [selectedCategory, setSelectedCategory] = useState<'Regular' | 'Premium' | 'VIP' | 'All'>(
    'All'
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
      const data = await customerService.getAll();
      setCustomers(data);
    } catch (error) {
      Alert.alert(t('common:error', { defaultValue: 'Fehler' }), t('errorLoading'));
    } finally {
      setLoading(false);
    }
  };

  const filterCustomers = () => {
    let filtered = customers;

    // Kategori filtresi
    if (selectedCategory !== 'All') {
      filtered = filtered.filter((c) => c.category === selectedCategory);
    }

    // Arama filtresi
    if (searchQuery.trim()) {
      const query = searchQuery.toLowerCase();
      filtered = filtered.filter(
        (c) =>
          c.name.toLowerCase().includes(query) ||
          c.email.toLowerCase().includes(query) ||
          c.phone.includes(query) ||
          c.taxNumber.includes(query)
      );
    }

    setFilteredCustomers(filtered);
  };

  const handleCustomerSelect = (customer: Customer) => {
    onCustomerSelected(customer);
    onClose();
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

  const getCategoryIcon = (category: string) => {
    switch (category) {
      case 'VIP':
        return 'star';
      case 'Premium':
        return 'diamond';
      default:
        return 'person';
    }
  };

  const renderCustomerItem = ({ item }: { item: Customer }) => (
    <TouchableOpacity
      style={[styles.customerItem, selectedCustomer?.id === item.id && styles.selectedCustomerItem]}
      onPress={() => {
        handleCustomerSelect(item);
      }}>
      <View style={styles.customerInfo}>
        <View style={styles.customerHeader}>
          <Ionicons
            name={getCategoryIcon(item.category)}
            size={20}
            color={getCategoryColor(item.category)}
          />
          <Text style={styles.customerName}>{item.name}</Text>
          <View
            style={[styles.categoryBadge, { backgroundColor: getCategoryColor(item.category) }]}>
            <Text style={styles.categoryText}>{item.category}</Text>
          </View>
        </View>

        <Text style={styles.customerEmail}>{item.email}</Text>
        <Text style={styles.customerPhone}>{item.phone}</Text>

        {item.discountPercentage > 0 && (
          <View style={styles.discountInfo}>
            <Ionicons name="pricetag" size={16} color={theme.successText} />
            <Text style={styles.discountText}>{item.discountPercentage}% discount</Text>
          </View>
        )}
      </View>

      <Ionicons name="chevron-forward" size={20} color={theme.textSecondary} />
    </TouchableOpacity>
  );

  const categoryLabel = (category: 'All' | 'Regular' | 'Premium' | 'VIP') => {
    switch (category) {
      case 'All':
        return t('all');
      case 'Regular':
        return t('regular');
      case 'Premium':
        return t('premium');
      case 'VIP':
        return t('vip');
      default:
        return category;
    }
  };

  const renderCategoryFilter = () => (
    <View style={styles.categoryFilter}>
      {(['All', 'Regular', 'Premium', 'VIP'] as const).map((category) => (
        <TouchableOpacity
          key={category}
          style={[
            styles.categoryFilterButton,
            selectedCategory === category && styles.categoryFilterButtonActive,
          ]}
          onPress={() => {
            setSelectedCategory(category);
          }}>
          <Text
            style={[
              styles.categoryFilterText,
              selectedCategory === category && styles.categoryFilterTextActive,
            ]}>
            {categoryLabel(category)}
          </Text>
        </TouchableOpacity>
      ))}
    </View>
  );

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet">
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <TouchableOpacity onPress={onClose} style={styles.closeButton}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </TouchableOpacity>
          <Text style={styles.title}>{t('selectionTitle')}</Text>
          <View style={styles.placeholder} />
        </View>

        {/* Search Bar */}
        <View style={styles.searchContainer}>
          <Ionicons name="search" size={20} color={theme.textSecondary} />
          <TextInput
            style={styles.searchInput}
            placeholder={t('searchPlaceholder')}
            value={searchQuery}
            onChangeText={setSearchQuery}
            placeholderTextColor={theme.textSecondary}
          />
          {searchQuery.length > 0 && (
            <TouchableOpacity
              onPress={() => {
                setSearchQuery('');
              }}>
              <Ionicons name="close-circle" size={20} color={theme.textSecondary} />
            </TouchableOpacity>
          )}
        </View>

        {/* Category Filter */}
        {renderCategoryFilter()}

        {/* Customer List */}
        {loading ? (
          <View style={styles.loadingContainer}>
            <WaveLoader size={32} color={theme.accentDark} />
            <Text style={styles.loadingText}>{t('loadingCustomers')}</Text>
          </View>
        ) : (
          <FlatList
            data={filteredCustomers}
            renderItem={renderCustomerItem}
            keyExtractor={(item) => item.id}
            style={styles.customerList}
            showsVerticalScrollIndicator={false}
            ListEmptyComponent={
              <View style={styles.emptyContainer}>
                <Ionicons name="people-outline" size={64} color={theme.textSecondary} />
                <Text style={styles.emptyText}>{t('noResults')}</Text>
                <Text style={styles.emptySubtext}>
                  Try adjusting your search or category filter
                </Text>
              </View>
            }
          />
        )}
      </View>
    </Modal>
  );
}

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    padding: SoftSpacing.lg,
    borderBottomWidth: 1,
    borderBottomColor: theme.border,
  },
  closeButton: {

    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.xs,
  },
  title: {
    fontSize: 18,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  placeholder: {
    width: 40,
  },
  searchContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    margin: SoftSpacing.lg,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  searchInput: {
    flex: 1,
    marginLeft: SoftSpacing.sm,
    fontSize: 16,
    color: theme.textPrimary,
  },
  categoryFilter: {
    flexDirection: 'row',
    paddingHorizontal: SoftSpacing.lg,
    marginBottom: SoftSpacing.md,
  },
  categoryFilterButton: {

    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginRight: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.border,
  },
  categoryFilterButtonActive: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
    borderColor: theme.accentDark,
  },
  categoryFilterText: {
    fontSize: 14,
    color: theme.textSecondary,
  },
  categoryFilterTextActive: {
    color: theme.textInverse,
    fontWeight: '600',
  },
  customerList: {
    flex: 1,
    paddingHorizontal: SoftSpacing.lg,
  },
  customerItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  selectedCustomerItem: {
    borderColor: theme.accentDark,
    backgroundColor: theme.bgAccent,
  },
  customerInfo: {
    flex: 1,
  },
  customerHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    marginBottom: SoftSpacing.xs,
  },
  customerName: {
    fontSize: 16,
    fontWeight: '600',
    color: theme.textPrimary,
    marginLeft: SoftSpacing.xs,
    flex: 1,
  },
  categoryBadge: {
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
  },
  categoryText: {
    fontSize: 12,
    color: theme.textInverse,
    fontWeight: '600',
  },
  customerEmail: {
    fontSize: 14,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.xs,
  },
  customerPhone: {
    fontSize: 14,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.xs,
  },
  discountInfo: {
    flexDirection: 'row',
    alignItems: 'center',
  },
  discountText: {
    fontSize: 12,
    color: theme.successText,
    marginLeft: SoftSpacing.xs,
    fontWeight: '500',
  },
  loadingContainer: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
  },
  loadingText: {
    marginTop: SoftSpacing.md,
    fontSize: 16,
    color: theme.textSecondary,
  },
  emptyContainer: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    paddingVertical: SoftSpacing.xl,
  },
  emptyText: {
    fontSize: 18,
    color: theme.textPrimary,
    marginTop: SoftSpacing.md,
    textAlign: 'center',
  },
  emptySubtext: {
    fontSize: 14,
    color: theme.textSecondary,
    marginTop: SoftSpacing.sm,
    textAlign: 'center',
  },
});
}
