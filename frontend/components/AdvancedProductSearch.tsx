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
  TextInput,
  TouchableOpacity,
  ScrollView,
  FlatList,
  Modal,
} from 'react-native';

import { ProductSearchBarcodeButton } from './ProductSearchBarcodeButton';
import { Product } from '../services/api/productService';

interface AdvancedProductSearchProps {
  products: Product[];
  onProductSelect: (product: Product) => void;
  onSearch: (query: string) => void;
  onFilterChange: (filters: ProductFilters) => void;
}

interface ProductFilters {
  category?: string;
  priceRange?: { min: number; max: number };
  inStock?: boolean;
  taxType?: string;
}

const AdvancedProductSearch: React.FC<AdvancedProductSearchProps> = ({
  products,
  onProductSelect,
  onSearch,
  onFilterChange,
}) => {
  const { t } = useTranslation(['products', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [searchQuery, setSearchQuery] = useState('');
  const [showFilters, setShowFilters] = useState(false);
  const [filters, setFilters] = useState<ProductFilters>({});
  const [filteredProducts, setFilteredProducts] = useState<Product[]>([]);
  const [recentSearches, setRecentSearches] = useState<string[]>([]);
  const [barcodeNotFound, setBarcodeNotFound] = useState(false);

  // Kategorileri al
  const categories = [...new Set(products.map((p) => p.category))];
  const taxTypes = ['standard', 'reduced', 'special'];

  // Arama işlevi
  const handleSearch = (query: string) => {
    setSearchQuery(query);
    onSearch(query);

    // Son aramaları güncelle
    if (query.trim()) {
      setRecentSearches((prev) => {
        const newSearches = [query, ...prev.filter((s) => s !== query)].slice(0, 5);
        return newSearches;
      });
    }
  };

  // Filtreleri uygula
  const applyFilters = (newFilters: ProductFilters) => {
    setFilters(newFilters);
    onFilterChange(newFilters);
  };

  // Ürünleri filtrele
  useEffect(() => {
    let filtered = products;

    // Arama filtresi
    if (searchQuery) {
      filtered = filtered.filter(
        (product) =>
          product.name.toLowerCase().includes(searchQuery.toLowerCase()) ||
          product.description?.toLowerCase().includes(searchQuery.toLowerCase()) ||
          product.category?.toLowerCase().includes(searchQuery.toLowerCase()) ||
          (product.barcode ?? '').toLowerCase().includes(searchQuery.toLowerCase())
      );
    }

    // Kategori filtresi
    if (filters.category) {
      filtered = filtered.filter((product) => product.category === filters.category);
    }

    // Stok filtresi
    if (filters.inStock) {
      filtered = filtered.filter((product) => product.stockQuantity > 0);
    }

    // Vergi tipi filtresi
    if (filters.taxType) {
      filtered = filtered.filter((product) => product.taxType === filters.taxType);
    }

    // Fiyat aralığı filtresi
    if (filters.priceRange) {
      filtered = filtered.filter(
        (product) =>
          product.price >= filters.priceRange!.min && product.price <= filters.priceRange!.max
      );
    }

    setFilteredProducts(filtered);
  }, [products, searchQuery, filters]);

  const renderProductItem = ({ item }: { item: Product }) => (
    <TouchableOpacity
      style={styles.productItem}
      onPress={() => {
        onProductSelect(item);
      }}>
      <View style={styles.productInfo}>
        <Text style={styles.productName}>{item.name}</Text>
        <Text style={styles.productDescription}>{item.description}</Text>
        <View style={styles.productMeta}>
          <Text style={styles.productCategory}>{item.category}</Text>
          {/* Stock info intentionally hidden from cashier UI. Stock management is handled in admin panel. Kept in code for potential future POS usage. */}
          {/* <Text style={styles.productStock}>
            {t('stock')}: {item.stockQuantity}
          </Text> */}
        </View>
      </View>
      <View style={styles.productPrice}>
        <Text style={styles.priceText}>€{item.price.toFixed(2)}</Text>
        <Text style={styles.taxText}>
          {t(`common:tax.${item.taxType}`)} ({Math.round(getTaxRate(item.taxType) * 100)}%)
        </Text>
      </View>
    </TouchableOpacity>
  );

  const getTaxRate = (taxType: string) => {
    switch (taxType) {
      case 'standard':
        return 0.2;
      case 'reduced':
        return 0.1;
      case 'special':
        return 0.13;
      default:
        return 0.2;
    }
  };

  return (
    <View style={styles.container}>
      {/* Arama Çubuğu */}
      <View style={styles.searchContainer}>
        <View style={styles.searchInputContainer}>
          <Ionicons name="search" size={20} color={theme.textSecondary} />
          <TextInput
            style={styles.searchInput}
            placeholder={t('search.placeholder')}
            value={searchQuery}
            onChangeText={handleSearch}
            returnKeyType="search"
          />
          {searchQuery.length > 0 && (
            <TouchableOpacity
              onPress={() => {
                handleSearch('');
              }}>
              <Ionicons name="close-circle" size={20} color={theme.textSecondary} />
            </TouchableOpacity>
          )}
        </View>

        <ProductSearchBarcodeButton
          products={products}
          onProduct={(product) => {
            setBarcodeNotFound(false);
            onProductSelect(product);
          }}
          onNotFound={() => setBarcodeNotFound(true)}
        />
        <TouchableOpacity
          style={styles.filterButton}
          onPress={() => {
            setShowFilters(true);
          }}>
          <Ionicons name="filter" size={20} color={theme.accentDark} />
        </TouchableOpacity>
      </View>
      {barcodeNotFound ? (
        <Text style={styles.barcodeNotFound} testID="product-barcode-not-found">
          {t('products:barcodeNotFound')}
        </Text>
      ) : null}

      {/* Son Aramalar */}
      {!searchQuery && recentSearches.length > 0 && (
        <View style={styles.recentSearches}>
          <Text style={styles.recentTitle}>{t('search.recentSearches')}</Text>
          <ScrollView horizontal showsHorizontalScrollIndicator={false}>
            {recentSearches.map((search, index) => (
              <TouchableOpacity
                key={index}
                style={styles.recentSearchItem}
                onPress={() => {
                  handleSearch(search);
                }}>
                <Text style={styles.recentSearchText}>{search}</Text>
              </TouchableOpacity>
            ))}
          </ScrollView>
        </View>
      )}

      {/* Ürün Listesi */}
      <FlatList
        data={filteredProducts}
        keyExtractor={(item) => item.id}
        renderItem={renderProductItem}
        showsVerticalScrollIndicator={false}
        ListEmptyComponent={
          <View style={styles.emptyState}>
            <Ionicons name="search-outline" size={48} color={theme.textSecondary} />
            <Text style={styles.emptyStateText}>
              {searchQuery ? t('search.noResults') : t('search.startTyping')}
            </Text>
          </View>
        }
      />

      {/* Filtre Modal */}
      <Modal
        visible={showFilters}
        animationType="slide"
        transparent
        onRequestClose={() => {
          setShowFilters(false);
        }}>
        <View style={styles.modalOverlay}>
          <View style={styles.modalContent}>
            <View style={styles.modalHeader}>
              <Text style={styles.modalTitle}>{t('search.filters')}</Text>
              <TouchableOpacity
                onPress={() => {
                  setShowFilters(false);
                }}>
                <Ionicons name="close" size={24} color={theme.textPrimary} />
              </TouchableOpacity>
            </View>

            <ScrollView style={styles.filterContent}>
              {/* Kategori Filtresi */}
              <View style={styles.filterSection}>
                <Text style={styles.filterSectionTitle}>{t('search.categories')}</Text>
                <View style={styles.filterOptions}>
                  {categories.map((category) => (
                    <TouchableOpacity
                      key={category}
                      style={[
                        styles.filterOption,
                        filters.category === category && styles.filterOptionActive,
                      ]}
                      onPress={() => {
                        applyFilters({
                          ...filters,
                          category: filters.category === category ? undefined : category,
                        });
                      }}>
                      <Text
                        style={[
                          styles.filterOptionText,
                          filters.category === category && styles.filterOptionTextActive,
                        ]}>
                        {category}
                      </Text>
                    </TouchableOpacity>
                  ))}
                </View>
              </View>

              {/* Stok Filtresi - hidden from cashier UI; stock managed in admin panel. Kept for potential future POS usage. */}
              {/* <View style={styles.filterSection}>
                <Text style={styles.filterSectionTitle}>{t('search.stock')}</Text>
                <TouchableOpacity
                  style={[
                    styles.filterOption,
                    filters.inStock && styles.filterOptionActive
                  ]}
                  onPress={() => applyFilters({
                    ...filters,
                    inStock: !filters.inStock
                  })}
                >
                  <Text style={[
                    styles.filterOptionText,
                    filters.inStock && styles.filterOptionTextActive
                  ]}>
                    {t('search.inStockOnly')}
                  </Text>
                </TouchableOpacity>
              </View> */}

              {/* Vergi Tipi Filtresi */}
              <View style={styles.filterSection}>
                <Text style={styles.filterSectionTitle}>{t('search.taxTypes')}</Text>
                <View style={styles.filterOptions}>
                  {taxTypes.map((taxType) => (
                    <TouchableOpacity
                      key={taxType}
                      style={[
                        styles.filterOption,
                        filters.taxType === taxType && styles.filterOptionActive,
                      ]}
                      onPress={() => {
                        applyFilters({
                          ...filters,
                          taxType: filters.taxType === taxType ? undefined : taxType,
                        });
                      }}>
                      <Text
                        style={[
                          styles.filterOptionText,
                          filters.taxType === taxType && styles.filterOptionTextActive,
                        ]}>
                        {t(`common:tax.${taxType}`)} ({Math.round(getTaxRate(taxType) * 100)}%)
                      </Text>
                    </TouchableOpacity>
                  ))}
                </View>
              </View>
            </ScrollView>

            <View style={styles.modalFooter}>
              <TouchableOpacity
                style={styles.clearFiltersButton}
                onPress={() => {
                  setFilters({});
                  onFilterChange({});
                }}>
                <Text style={styles.clearFiltersText}>{t('search.clearFilters')}</Text>
              </TouchableOpacity>

              <TouchableOpacity
                style={styles.applyFiltersButton}
                onPress={() => {
                  setShowFilters(false);
                }}>
                <Text style={styles.applyFiltersText}>{t('search.applyFilters')}</Text>
              </TouchableOpacity>
            </View>
          </View>
        </View>
      </Modal>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
  },
  searchContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    marginBottom: SoftSpacing.md,
    gap: SoftSpacing.sm,
  },
  barcodeNotFound: {
    color: theme.error,
    marginBottom: SoftSpacing.sm,
  },
  searchInputContainer: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: theme.bgPrimary,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    marginRight: SoftSpacing.sm,
  },
  searchInput: {
    flex: 1,
    paddingVertical: SoftSpacing.md,
    paddingHorizontal: SoftSpacing.sm,
    ...SoftTypography.body,
    color: theme.textPrimary,
  },
  filterButton: {

    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.md,
    backgroundColor: theme.bgPrimary,
    borderRadius: SoftRadius.md,
  },
  recentSearches: {
    marginBottom: SoftSpacing.md,
  },
  recentTitle: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.sm,
  },
  recentSearchItem: {
    backgroundColor: theme.bgPrimary,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    marginRight: SoftSpacing.sm,
  },
  recentSearchText: {
    ...SoftTypography.caption,
    color: theme.textPrimary,
  },
  productItem: {
    flexDirection: 'row',
    backgroundColor: theme.bgPrimary,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.sm,
  },
  productInfo: {
    flex: 1,
  },
  productName: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: '600',
  },
  productDescription: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginTop: SoftSpacing.xs,
  },
  productMeta: {
    flexDirection: 'row',
    marginTop: SoftSpacing.sm,
  },
  productCategory: {
    ...SoftTypography.caption,
    color: theme.accentDark,
    marginRight: SoftSpacing.md,
  },
  productStock: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
  },
  productPrice: {
    alignItems: 'flex-end',
  },
  priceText: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
    fontWeight: '600',
  },
  taxText: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginTop: SoftSpacing.xs,
  },
  emptyState: {
    alignItems: 'center',
    padding: SoftSpacing.lg,
  },
  emptyStateText: {
    ...SoftTypography.body,
    color: theme.textSecondary,
    textAlign: 'center',
    marginTop: SoftSpacing.md,
  },
  modalOverlay: {
    flex: 1,
    backgroundColor: 'rgba(0, 0, 0, 0.5)',
    justifyContent: 'flex-end',
  },
  modalContent: {
    backgroundColor: theme.bgPrimary,
    borderTopLeftRadius: SoftRadius.lg,
    borderTopRightRadius: SoftRadius.lg,
    maxHeight: '80%',
  },
  modalHeader: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    padding: SoftSpacing.md,
    borderBottomWidth: 1,
    borderBottomColor: theme.border,
  },
  modalTitle: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
  },
  filterContent: {
    padding: SoftSpacing.md,
  },
  filterSection: {
    marginBottom: SoftSpacing.lg,
  },
  filterSectionTitle: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: '600',
    marginBottom: SoftSpacing.md,
  },
  filterOptions: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
  },
  filterOption: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    backgroundColor: theme.bgPrimary,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  filterOptionActive: {
    backgroundColor: theme.accentDark,
    borderColor: theme.accentDark,
  },
  filterOptionText: {
    ...SoftTypography.caption,
    color: theme.textPrimary,
  },
  filterOptionTextActive: {
    color: theme.textInverse,
  },
  modalFooter: {
    flexDirection: 'row',
    padding: SoftSpacing.md,
    borderTopWidth: 1,
    borderTopColor: theme.border,
  },
  clearFiltersButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flex: 1,
    paddingVertical: SoftSpacing.md,
    marginRight: SoftSpacing.sm,
  },
  clearFiltersText: {
    ...SoftTypography.body,
    color: theme.textSecondary,
    textAlign: 'center',
  },
  applyFiltersButton: {

    minHeight: SoftPosUi.touchTargetMin,
    flex: 1,
    backgroundColor: theme.accentDark,
    paddingVertical: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    marginLeft: SoftSpacing.sm,
  },
  applyFiltersText: {
    ...SoftTypography.body,
    color: theme.textInverse,
    textAlign: 'center',
    fontWeight: '600',
  },
});
}

export default AdvancedProductSearch;
