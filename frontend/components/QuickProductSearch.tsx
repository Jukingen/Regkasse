import { Ionicons } from '@expo/vector-icons';
import React, {useState, useEffect, useRef, useMemo } from 'react';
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
  type TextInputInstance,
  TouchableOpacity,
  FlatList,
  Modal,
  Vibration,
  Dimensions,
  ScrollView,
} from 'react-native';

import { ProductSearchBarcodeButton } from './ProductSearchBarcodeButton';
import { Product } from '../services/api/productService';

interface QuickProductSearchProps {
  products: Product[];
  onProductSelect: (product: Product) => void;
}

const { width: screenWidth } = Dimensions.get('window');

const QuickProductSearch: React.FC<QuickProductSearchProps> = ({ products, onProductSelect }) => {
  const { t } = useTranslation(['products', 'common']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [searchQuery, setSearchQuery] = useState('');
  const [filteredProducts, setFilteredProducts] = useState<Product[]>([]);
  const [showResults, setShowResults] = useState(false);
  const [selectedCategory, setSelectedCategory] = useState<string>('all');
  const [recentSearches, setRecentSearches] = useState<string[]>([]);
  const [favoriteProducts, setFavoriteProducts] = useState<Product[]>([]);
  const [barcodeNotFound, setBarcodeNotFound] = useState(false);

  const searchInputRef = useRef<TextInputInstance>(null);

  // Kategorileri al
  const categories = ['all', ...new Set(products.map((p) => p.category))];

  // Arama işlevi
  const handleSearch = (query: string) => {
    setSearchQuery(query);

    if (query.trim().length === 0) {
      setFilteredProducts([]);
      setShowResults(false);
      return;
    }

    let filtered = products;

    // Arama filtresi
    filtered = filtered.filter(
      (product) =>
        product.name.toLowerCase().includes(query.toLowerCase()) ||
        product.description?.toLowerCase().includes(query.toLowerCase()) ||
        product.category.toLowerCase().includes(query.toLowerCase()) ||
        (product.barcode ?? '').toLowerCase().includes(query.toLowerCase())
    );

    // Kategori filtresi
    if (selectedCategory !== 'all') {
      filtered = filtered.filter((product) => product.category === selectedCategory);
    }

    setFilteredProducts(filtered);
    setShowResults(true);

    // Son aramaları güncelle
    if (query.trim()) {
      setRecentSearches((prev) => {
        const newSearches = [query, ...prev.filter((s) => s !== query)].slice(0, 5);
        return newSearches;
      });
    }
  };

  // Ürün seçimi
  const handleProductSelect = (product: Product) => {
    Vibration.vibrate(50);
    onProductSelect(product);
    setSearchQuery('');
    setShowResults(false);
    searchInputRef.current?.blur();
  };

  const handleBarcodeProduct = (product: Product) => {
    setBarcodeNotFound(false);
    handleProductSelect(product);
  };

  // Favori ürünleri yükle (AsyncStorage'dan)
  useEffect(() => {
    // Bu kısım gerçek uygulamada AsyncStorage'dan yüklenecek
    const loadFavorites = async () => {
      // Mock data
      const favorites = products.filter((p) => p.id.includes('1')).slice(0, 5);
      setFavoriteProducts(favorites);
    };
    loadFavorites();
  }, [products]);

  const renderProductItem = ({ item }: { item: Product }) => (
    <TouchableOpacity
      style={styles.productItem}
      onPress={() => {
        handleProductSelect(item);
      }}>
      <View style={styles.productInfo}>
        <Text style={styles.productName} numberOfLines={1}>
          {item.name}
        </Text>
        <Text style={styles.productCategory} numberOfLines={1}>
          {item.category}
        </Text>
      </View>
      <View style={styles.productPrice}>
        <Text style={styles.priceText}>€{item.price.toFixed(2)}</Text>
        {/* Stock info intentionally hidden from cashier UI. Stock management is handled in admin panel. Kept in code for potential future POS usage. */}
        {/* <Text style={styles.stockText}>
           {item.stockQuantity > 0 ? `${item.stockQuantity} in stock` : 'Out of stock'}
         </Text> */}
      </View>
      <Ionicons name="chevron-forward" size={20} color={theme.textSecondary} />
    </TouchableOpacity>
  );

  const renderCategoryButton = (category: string) => (
    <TouchableOpacity
      key={category}
      style={[styles.categoryButton, selectedCategory === category && styles.categoryButtonActive]}
      onPress={() => {
        setSelectedCategory(category);
      }}>
      <Text
        style={[
          styles.categoryButtonText,
          selectedCategory === category && styles.categoryButtonTextActive,
        ]}>
        {category === 'all' ? 'All' : category}
      </Text>
    </TouchableOpacity>
  );

  return (
    <View style={styles.container}>
      {/* Arama Çubuğu */}
      <View style={styles.searchContainer}>
        <View style={styles.searchInputContainer}>
          <Ionicons name="search" size={20} color={theme.textSecondary} />
          <TextInput
            ref={searchInputRef}
            style={styles.searchInput}
            placeholder={t('search.placeholder')}
            value={searchQuery}
            onChangeText={handleSearch}
            onFocus={() => {
              setShowResults(true);
            }}
            returnKeyType="search"
            autoCapitalize="none"
            autoCorrect={false}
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
          onProduct={handleBarcodeProduct}
          onNotFound={() => setBarcodeNotFound(true)}
        />
      </View>
      {barcodeNotFound ? (
        <Text style={styles.barcodeNotFound} testID="product-barcode-not-found">
          {t('products:barcodeNotFound')}
        </Text>
      ) : null}

      {/* Kategori Filtreleri */}
      <View style={styles.categoriesContainer}>
        <ScrollView horizontal showsHorizontalScrollIndicator={false}>
          {categories.map(renderCategoryButton)}
        </ScrollView>
      </View>

      {/* Sonuçlar */}
      {showResults && (
        <View style={styles.resultsContainer}>
          {searchQuery.length === 0 ? (
            // Ana sayfa - Favoriler ve son aramalar
            <View>
              {/* Favori Ürünler */}
              {favoriteProducts.length > 0 && (
                <View style={styles.section}>
                  <Text style={styles.sectionTitle}>Favorite Products</Text>
                  {favoriteProducts.map((product) => (
                    <TouchableOpacity
                      key={product.id}
                      style={styles.quickProductItem}
                      onPress={() => {
                        handleProductSelect(product);
                      }}>
                      <Ionicons name="heart" size={16} color={theme.accentDark} />
                      <Text style={styles.quickProductName}>{product.name}</Text>
                      <Text style={styles.quickProductPrice}>€{product.price.toFixed(2)}</Text>
                    </TouchableOpacity>
                  ))}
                </View>
              )}

              {/* Son Aramalar */}
              {recentSearches.length > 0 && (
                <View style={styles.section}>
                  <Text style={styles.sectionTitle}>Recent Searches</Text>
                  {recentSearches.map((search, index) => (
                    <TouchableOpacity
                      key={index}
                      style={styles.recentSearchItem}
                      onPress={() => {
                        handleSearch(search);
                      }}>
                      <Ionicons name="time-outline" size={16} color={theme.textSecondary} />
                      <Text style={styles.recentSearchText}>{search}</Text>
                    </TouchableOpacity>
                  ))}
                </View>
              )}

              {/* Hızlı Eylemler */}
              <View style={styles.section}>
                <Text style={styles.sectionTitle}>Quick Actions</Text>
                {/* Barkod tarama butonu kaldırıldı */}
                <TouchableOpacity
                  style={styles.quickActionItem}
                  onPress={() => {
                    setSelectedCategory('all');
                  }}>
                  <Ionicons name="grid-outline" size={16} color={theme.accentDark} />
                  <Text style={styles.quickActionText}>Browse All Products</Text>
                </TouchableOpacity>
              </View>
            </View>
          ) : (
            // Arama sonuçları
            <FlatList
              data={filteredProducts}
              keyExtractor={(item) => item.id}
              renderItem={renderProductItem}
              showsVerticalScrollIndicator={false}
              ListEmptyComponent={
                <View style={styles.emptyState}>
                  <Ionicons name="search-outline" size={48} color={theme.textSecondary} />
                  <Text style={styles.emptyStateText}>No products found for "{searchQuery}"</Text>
                  <Text style={styles.emptyStateSubtext}>
                    Try a different search term or category
                  </Text>
                </View>
              }
            />
          )}
        </View>
      )}
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  searchContainer: {
    flexDirection: 'row',
    padding: SoftSpacing.md,
    gap: SoftSpacing.sm,
  },
  searchInputContainer: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  searchInput: {
    flex: 1,
    paddingVertical: SoftSpacing.md,
    paddingHorizontal: SoftSpacing.sm,
    fontSize: 16,
    color: theme.textPrimary,
  },
  scanButton: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    justifyContent: 'center',
    alignItems: 'center',
  },
  barcodeNotFound: {
    color: theme.error,
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
  },
  categoriesContainer: {
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
  },
  categoryButton: {

    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginRight: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  categoryButtonActive: {

    minHeight: SoftPosUi.touchTargetMin,
    backgroundColor: theme.accentDark,
    borderColor: theme.accentDark,
  },
  categoryButtonText: {

    minHeight: SoftPosUi.touchTargetMin,
    color: theme.textPrimary,
    fontSize: 14,
    fontWeight: '500',
  },
  categoryButtonTextActive: {

    minHeight: SoftPosUi.touchTargetMin,
    color: theme.textInverse,
  },
  resultsContainer: {
    flex: 1,
    paddingHorizontal: SoftSpacing.md,
  },
  section: {
    marginBottom: SoftSpacing.lg,
  },
  sectionTitle: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
    marginBottom: SoftSpacing.sm,
  },
  quickProductItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.xs,
    gap: SoftSpacing.sm,
  },
  quickProductName: {
    flex: 1,
    ...SoftTypography.body,
    color: theme.textPrimary,
  },
  quickProductPrice: {
    ...SoftTypography.bodySmall,
    color: theme.accentDark,
    fontWeight: '600',
  },
  recentSearchItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.xs,
    gap: SoftSpacing.sm,
  },
  recentSearchText: {
    flex: 1,
    ...SoftTypography.body,
    color: theme.textPrimary,
  },
  quickActionItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.xs,
    gap: SoftSpacing.sm,
  },
  quickActionText: {
    flex: 1,
    ...SoftTypography.body,
    color: theme.textPrimary,
  },
  productItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    marginBottom: SoftSpacing.xs,
    borderWidth: 1,
    borderColor: theme.border,
  },
  productInfo: {
    flex: 1,
  },
  productName: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    fontWeight: '600',
  },
  productCategory: {
    ...SoftTypography.bodySmall,
    color: theme.textSecondary,
    marginTop: SoftSpacing.xs,
  },

  productPrice: {
    alignItems: 'flex-end',
    marginRight: SoftSpacing.sm,
  },
  priceText: {
    ...SoftTypography.body,
    color: theme.accentDark,
    fontWeight: '600',
  },
  stockText: {
    ...SoftTypography.bodySmall,
    color: theme.textSecondary,
    marginTop: SoftSpacing.xs,
  },
  emptyState: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    paddingVertical: SoftSpacing.xl,
  },
  emptyStateText: {
    ...SoftTypography.h3,
    color: theme.textPrimary,
    textAlign: 'center',
    marginTop: SoftSpacing.md,
  },
  emptyStateSubtext: {
    ...SoftTypography.body,
    color: theme.textSecondary,
    textAlign: 'center',
    marginTop: SoftSpacing.sm,
  },
});
}

export default QuickProductSearch;
