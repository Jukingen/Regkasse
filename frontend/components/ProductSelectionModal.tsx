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

import { getAllCategories, getProducts, type Product, type ProductCategory } from '../services/api/productService';
import { resolveCategoryIcon } from '../utils/categoryDisplay';
import { WaveLoader } from '../src/components/common/WaveLoader';

interface ProductSelectionModalProps {
  visible: boolean;
  onClose: () => void;
  onProductSelected: (product: Product) => void;
  showLowStock?: boolean;
}

export default function ProductSelectionModal({
  visible,
  onClose,
  onProductSelected,
  showLowStock = false,
}: ProductSelectionModalProps) {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);

  const [searchQuery, setSearchQuery] = useState('');
  const [products, setProducts] = useState<Product[]>([]);
  const [filteredProducts, setFilteredProducts] = useState<Product[]>([]);
  const [categories, setCategories] = useState<ProductCategory[]>([]);
  const [loading, setLoading] = useState(false);
  const [selectedCategory, setSelectedCategory] = useState<string>('All');

  useEffect(() => {
    if (visible) {
      loadData();
    }
  }, [visible]);

  useEffect(() => {
    filterProducts();
  }, [products, searchQuery, selectedCategory]);

  const loadData = async () => {
    try {
      setLoading(true);
      const [productsData, categoriesData] = await Promise.all([
        getProducts(),
        getAllCategories(),
      ]);

      let filteredProducts = productsData.filter((p: Product) => p.isActive);

      if (showLowStock) {
        filteredProducts = filteredProducts.filter(
          (p: Product) => p.stockQuantity <= p.minStockLevel
        );
      }

      setProducts(filteredProducts);
      setCategories(categoriesData);
    } catch (error) {
      Alert.alert('Error', 'Failed to load products');
    } finally {
      setLoading(false);
    }
  };

  const filterProducts = () => {
    let filtered = products;

    // Kategori filtresi
    if (selectedCategory !== 'All') {
      filtered = filtered.filter(
        (p) => p.category === selectedCategory || p.categoryId === selectedCategory
      );
    }

    // Arama filtresi
    if (searchQuery.trim()) {
      const query = searchQuery.toLowerCase();
      filtered = filtered.filter(
        (p) =>
          p.name.toLowerCase().includes(query) ||
          (p.description?.toLowerCase().includes(query) ?? false) ||
          p.category.toLowerCase().includes(query)
      );
    }

    setFilteredProducts(filtered);
  };

  const handleProductSelect = (product: Product) => {
    if (product.stockQuantity <= 0) {
      Alert.alert('Out of Stock', 'This product is currently out of stock.');
      return;
    }
    onProductSelected(product);
    onClose();
  };

  const getStockStatusColor = (product: Product) => {
    if (product.stockQuantity <= 0) return theme.errorText;
    if (product.stockQuantity <= product.minStockLevel) return theme.warningText;
    return theme.successText;
  };

  const getStockStatusText = (product: Product) => {
    if (product.stockQuantity <= 0) return 'Out of Stock';
    if (product.stockQuantity <= product.minStockLevel) return 'Low Stock';
    return 'In Stock';
  };

  const renderProductItem = ({ item }: { item: Product }) => (
    <TouchableOpacity
      style={[styles.productItem, item.stockQuantity <= 0 && styles.outOfStockItem]}
      onPress={() => {
        handleProductSelect(item);
      }}
      disabled={item.stockQuantity <= 0}>
      <View style={styles.productInfo}>
        <View style={styles.productHeader}>
          <Text style={styles.productName}>{item.name}</Text>
          <View style={[styles.stockBadge, { backgroundColor: getStockStatusColor(item) }]}>
            <Text style={styles.stockText}>{getStockStatusText(item)}</Text>
          </View>
        </View>

        <Text style={styles.productDescription} numberOfLines={2}>
          {item.description}
        </Text>

        <View style={styles.productDetails}>
          <View style={styles.priceContainer}>
            <Ionicons name="pricetag" size={16} color={theme.accentDark} />
            <Text style={styles.productPrice}>€{item.price.toFixed(2)}</Text>
          </View>

          <View style={styles.stockContainer}>
            <Ionicons name="cube" size={16} color={theme.textSecondary} />
            <Text style={styles.stockQuantity}>
              {item.stockQuantity} {item.unit}
            </Text>
          </View>
        </View>

        <View style={styles.productMeta}>
          <Text style={styles.productCategory}>{item.category}</Text>
        </View>
      </View>

      <Ionicons
        name="chevron-forward"
        size={20}
        color={item.stockQuantity <= 0 ? theme.textSecondary : theme.textPrimary}
      />
    </TouchableOpacity>
  );

  const renderCategoryFilter = () => (
    <FlatList
      horizontal
      data={[{ id: 'All', name: 'All', icon: '📦' } as ProductCategory, ...categories]}
      renderItem={({ item }) => (
        <TouchableOpacity
          style={[
            styles.categoryFilterButton,
            selectedCategory === item.id && styles.categoryFilterButtonActive,
          ]}
          onPress={() => {
            setSelectedCategory(item.id);
          }}>
          <Text
            style={[
              styles.categoryFilterText,
              selectedCategory === item.id && styles.categoryFilterTextActive,
            ]}>
            {resolveCategoryIcon(item.icon)} {item.name}
          </Text>
        </TouchableOpacity>
      )}
      keyExtractor={(item) => item.id}
      style={styles.categoryFilter}
      showsHorizontalScrollIndicator={false}
    />
  );

  return (
    <Modal visible={visible} animationType="slide" presentationStyle="pageSheet">
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <TouchableOpacity onPress={onClose} style={styles.closeButton}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </TouchableOpacity>
          <Text style={styles.title}>{showLowStock ? 'Low Stock Products' : 'Select Product'}</Text>
          <View style={styles.placeholder} />
        </View>

        {/* Search Bar */}
        <View style={styles.searchContainer}>
          <Ionicons name="search" size={20} color={theme.textSecondary} />
          <TextInput
            style={styles.searchInput}
            placeholder="Search products..."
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

        {/* Product List */}
        {loading ? (
          <View style={styles.loadingContainer}>
            <WaveLoader size={32} color={theme.accentDark} />
            <Text style={styles.loadingText}>Produkte werden geladen…</Text>
          </View>
        ) : (
          <FlatList
            data={filteredProducts}
            renderItem={renderProductItem}
            keyExtractor={(item) => item.id}
            style={styles.productList}
            showsVerticalScrollIndicator={false}
            ListEmptyComponent={
              <View style={styles.emptyContainer}>
                <Ionicons name="cube-outline" size={64} color={theme.textSecondary} />
                <Text style={styles.emptyText}>No products found</Text>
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
  productList: {
    flex: 1,
    paddingHorizontal: SoftSpacing.lg,
  },
  productItem: {
    flexDirection: 'row',
    alignItems: 'center',
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
  },
  outOfStockItem: {
    opacity: 0.6,
    backgroundColor: theme.bgSecondary,
  },
  productInfo: {
    flex: 1,
  },
  productHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    marginBottom: SoftSpacing.xs,
  },
  productName: {
    fontSize: 16,
    fontWeight: '600',
    color: theme.textPrimary,
    flex: 1,
  },
  stockBadge: {
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
  },
  stockText: {
    fontSize: 12,
    color: theme.textInverse,
    fontWeight: '600',
  },
  productDescription: {
    fontSize: 14,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.sm,
  },
  productDetails: {
    flexDirection: 'row',
    alignItems: 'center',
    marginBottom: SoftSpacing.sm,
  },
  priceContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    marginRight: SoftSpacing.lg,
  },
  productPrice: {
    fontSize: 16,
    fontWeight: '600',
    color: theme.accentDark,
    marginLeft: SoftSpacing.xs,
  },
  stockContainer: {
    flexDirection: 'row',
    alignItems: 'center',
  },
  stockQuantity: {
    fontSize: 14,
    color: theme.textSecondary,
    marginLeft: SoftSpacing.xs,
  },
  productMeta: {
    flexDirection: 'row',
    justifyContent: 'space-between',
  },
  productCategory: {
    fontSize: 12,
    color: theme.textSecondary,
    backgroundColor: theme.bgCard,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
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
