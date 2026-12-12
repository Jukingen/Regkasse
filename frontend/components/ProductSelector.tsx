import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  TouchableOpacity,
  StyleSheet,
  Modal,
  FlatList,
  TextInput,
  ScrollView,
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
import {
  getActiveProductsForHomePage, // ✅ YENİ: getAllActiveProducts yerine
  getProductsByCategory,
  searchProducts,
  Product,
} from '../services/api/productService';
import { WaveLoader } from '../src/components/common/WaveLoader';

/**
 * Ürün seçici komponenti - Fatura oluşturma için
 * RKSV uyumlu ürün seçimi ve miktar belirleme
 */
interface ProductSelectorProps {
  visible: boolean;
  onClose: () => void;
  onProductSelect: (product: Product, quantity: number) => void;
  selectedProducts?: { product: Product; quantity: number }[];
}

export const ProductSelector: React.FC<ProductSelectorProps> = ({
  visible,
  onClose,
  onProductSelect,
  selectedProducts = [],
}) => {
  const { t } = useTranslation();
  const [products, setProducts] = useState<Product[]>([]);
  const [filteredProducts, setFilteredProducts] = useState<Product[]>([]);
  const [loading, setLoading] = useState(false);
  const [searchQuery, setSearchQuery] = useState('');
  const [selectedCategory, setSelectedCategory] = useState<string>('all');
  const [selectedProduct, setSelectedProduct] = useState<Product | null>(null);
  const [quantity, setQuantity] = useState('1');
  const theme = useSoftTheme();
  const styles = useMemo(() => composeProductSelectorStyles(theme), [theme]);

  // Kategoriler
  const categories = [
    'all',
    'Hauptgerichte',
    'Getränke',
    'Desserts',
    'Alkoholische Getränke',
    'Snacks',
    'Suppen',
    'Vorspeisen',
    'Salate',
    'Kaffee & Tee',
    'Süßigkeiten',
    'Spezialitäten',
    'Brot & Gebäck',
  ];

  // Ürünleri yükle
  const loadProducts = async (category?: string) => {
    try {
      setLoading(true);
      let productsData: Product[];

      if (category && category !== 'all') {
        productsData = await getProductsByCategory(category);
      } else {
        // ✅ YENİ: getActiveProductsForHomePage kullan
        const response = await getActiveProductsForHomePage();
        productsData = response.flatMap((group) => group.products);
      }

      setProducts(productsData);
      setFilteredProducts(productsData);
    } catch (error) {
      console.error('Error loading products:', error);
    } finally {
      setLoading(false);
    }
  };

  // Arama yap
  const handleSearch = async () => {
    if (!searchQuery.trim()) {
      setFilteredProducts(products);
      return;
    }

    try {
      const results = await searchProducts({ name: searchQuery.trim() });
      setFilteredProducts(results);
    } catch (error) {
      console.error('Search error:', error);
    }
  };

  // Kategori değişimi
  const handleCategoryChange = (category: string) => {
    setSelectedCategory(category);
    setSearchQuery('');
    loadProducts(category);
  };

  // Ürün seçimi
  const handleProductPress = (product: Product) => {
    setSelectedProduct(product);
    setQuantity('1');
  };

  // Ürün ekleme
  const handleAddProduct = () => {
    if (selectedProduct && quantity) {
      const qty = parseInt(quantity);
      if (qty > 0) {
        onProductSelect(selectedProduct, qty);
        setSelectedProduct(null);
        setQuantity('1');
        setSearchQuery('');
        setFilteredProducts(products);
      }
    }
  };

  // Modal açıldığında ürünleri yükle
  useEffect(() => {
    if (visible) {
      loadProducts();
    }
  }, [visible]);

  // Arama query değiştiğinde arama yap
  useEffect(() => {
    const timeoutId = setTimeout(() => {
      handleSearch();
    }, 500);

    return () => {
      clearTimeout(timeoutId);
    };
  }, [searchQuery]);

  return (
    <Modal
      visible={visible}
      animationType="slide"
      presentationStyle="pageSheet"
      onRequestClose={onClose}>
      <View style={styles.container}>
        {/* Header */}
        <View style={styles.header}>
          <TouchableOpacity onPress={onClose} style={styles.closeButton}>
            <Ionicons name="close" size={24} color={theme.textPrimary} />
          </TouchableOpacity>
          <Text style={styles.headerTitle}>Ürün Seç</Text>
          <View style={styles.placeholder} />
        </View>

        {/* Arama */}
        <View style={styles.searchContainer}>
          <View style={styles.searchInputContainer}>
            <Ionicons name="search" size={20} color={theme.textSecondary} />
            <TextInput
              style={styles.searchInput}
              value={searchQuery}
              onChangeText={setSearchQuery}
              placeholder="Ürün ara..."
              placeholderTextColor={theme.textMuted}
            />
          </View>
        </View>

        {/* Kategori Filtreleri */}
        <ScrollView
          horizontal
          showsHorizontalScrollIndicator={false}
          style={styles.categoryContainer}>
          {categories.map((category) => (
            <TouchableOpacity
              key={category}
              style={[
                styles.categoryButton,
                selectedCategory === category && styles.categoryButtonActive,
              ]}
              onPress={() => {
                handleCategoryChange(category);
              }}>
              <Text
                style={[
                  styles.categoryButtonText,
                  selectedCategory === category && styles.categoryButtonTextActive,
                ]}>
                {category === 'all' ? 'Tümü' : category}
              </Text>
            </TouchableOpacity>
          ))}
        </ScrollView>

        {/* Ürün Listesi */}
        {loading ? (
          <View style={styles.loadingContainer}>
            <WaveLoader size={32} color={theme.accentDark} />
            <Text style={styles.loadingText}>Ürünler yükleniyor...</Text>
          </View>
        ) : (
          <FlatList
            data={filteredProducts}
            keyExtractor={(item) => item.id}
            renderItem={({ item }) => (
              <TouchableOpacity
                style={[
                  styles.productItem,
                  selectedProduct?.id === item.id && styles.productItemSelected,
                ]}
                onPress={() => {
                  handleProductPress(item);
                }}>
                <View style={styles.productInfo}>
                  <Text style={styles.productName} numberOfLines={2}>
                    {item.name}
                  </Text>
                  <Text style={styles.productCategory}>{item.category}</Text>
                  <Text style={styles.productDescription} numberOfLines={1}>
                    {item.description}
                  </Text>
                </View>
                <View style={styles.productMeta}>
                  <Text style={styles.productPrice}>€{item.price.toFixed(2)}</Text>
                  {/* Stock info intentionally hidden from cashier UI. Stock management is handled in admin panel. Kept in code for potential future POS usage. */}
                  {/* <Text style={styles.productStock}>
                    Stok: {item.stockQuantity} {item.unit}
                  </Text> */}
                  <View
                    style={[styles.taxBadge, { backgroundColor: taxTypeFill(theme, item.taxType) }]}>
                    <Text style={styles.taxBadgeText}>{item.taxType}</Text>
                  </View>
                </View>
              </TouchableOpacity>
            )}
            contentContainerStyle={styles.productList}
            showsVerticalScrollIndicator={false}
          />
        )}

        {/* Seçili Ürün Detayı */}
        {selectedProduct && (
          <View style={styles.selectedProductContainer}>
            <View style={styles.selectedProductInfo}>
              <Text style={styles.selectedProductName}>{selectedProduct.name}</Text>
              <Text style={styles.selectedProductPrice}>€{selectedProduct.price.toFixed(2)}</Text>
            </View>
            <View style={styles.quantityContainer}>
              <Text style={styles.quantityLabel}>Miktar:</Text>
              <TextInput
                style={styles.quantityInput}
                value={quantity}
                onChangeText={setQuantity}
                keyboardType="numeric"
                placeholder="1"
                placeholderTextColor={theme.textMuted}
              />
              <Text style={styles.quantityUnit}>{selectedProduct.unit}</Text>
            </View>
            <TouchableOpacity style={styles.addButton} onPress={handleAddProduct}>
              <Ionicons name="add" size={20} color={theme.textInverse} />
              <Text style={styles.addButtonText}>Sepete Ekle</Text>
            </TouchableOpacity>
          </View>
        )}
      </View>
    </Modal>
  );
};

// Vergi tipi rengi
function taxTypeFill(theme: SoftPalette, taxType: string): string {
  switch (taxType) {
    case 'Standard':
      return theme.accentDark;
    case 'Reduced':
      return theme.successText;
    case 'Special':
      return theme.warningText;
    default:
      return theme.textMuted;
  }
}

const productSelectorLayout = StyleSheet.create({
  container: { flex: 1 },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    padding: SoftSpacing.md,
    borderBottomWidth: 1,
  },
  closeButton: {
    minWidth: SoftPosUi.touchTargetMin,
    minHeight: SoftPosUi.touchTargetMin,
    padding: SoftSpacing.sm,
    alignItems: 'center',
    justifyContent: 'center',
  },
  headerTitle: { ...SoftTypography.h2 },
  placeholder: { width: SoftPosUi.touchTargetMin },
  searchContainer: { padding: SoftSpacing.md },
  searchInputContainer: {
    flexDirection: 'row',
    alignItems: 'center',
    borderRadius: SoftRadius.sm,
    borderWidth: 1,
    paddingHorizontal: SoftSpacing.sm,
  },
  searchInput: {
    flex: 1,
    height: SoftPosUi.touchTargetComfortable,
    ...SoftTypography.h3,
    marginLeft: SoftSpacing.sm,
  },
  categoryContainer: { paddingHorizontal: SoftSpacing.md, paddingVertical: SoftSpacing.sm },
  categoryButton: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginRight: SoftSpacing.sm,
    borderRadius: SoftRadius.xl,
    alignItems: 'center',
    justifyContent: 'center',
  },
  categoryButtonText: { ...SoftTypography.priceSmall },
  loadingContainer: { flex: 1, justifyContent: 'center', alignItems: 'center' },
  loadingText: { ...SoftTypography.h3, marginTop: SoftSpacing.md },
  productList: { padding: SoftSpacing.md },
  productItem: {
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    flexDirection: 'row',
    justifyContent: 'space-between',
    ...SoftShadows.sm,
  },
  productItemSelected: { borderWidth: SoftPosUi.focusRingWidth },
  productInfo: { flex: 1, marginRight: SoftSpacing.md },
  productName: { ...SoftTypography.h3, marginBottom: SoftSpacing.xs },
  productCategory: { ...SoftTypography.caption, marginBottom: SoftSpacing.xs },
  productDescription: { ...SoftTypography.bodySmall },
  productMeta: { alignItems: 'flex-end' },
  productPrice: { ...SoftTypography.h2, marginBottom: SoftSpacing.xs },
  productStock: { ...SoftTypography.caption, marginBottom: SoftSpacing.sm },
  taxBadge: {
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.md,
  },
  taxBadgeText: { ...SoftTypography.caption, fontWeight: '600' },
  selectedProductContainer: { padding: SoftSpacing.md, borderTopWidth: 1 },
  selectedProductInfo: {
    flexDirection: 'row',
    justifyContent: 'space-between',
    alignItems: 'center',
    marginBottom: SoftSpacing.md,
  },
  selectedProductName: { ...SoftTypography.h3, flex: 1 },
  selectedProductPrice: { ...SoftTypography.h2 },
  quantityContainer: { flexDirection: 'row', alignItems: 'center', marginBottom: SoftSpacing.md },
  quantityLabel: { ...SoftTypography.h3, marginRight: SoftSpacing.sm },
  quantityInput: {
    borderWidth: 1,
    borderRadius: SoftRadius.sm,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.sm,
    width: 80,
    minHeight: SoftPosUi.touchTargetMin,
    textAlign: 'center',
    ...SoftTypography.h3,
  },
  quantityUnit: { ...SoftTypography.h3, marginLeft: SoftSpacing.sm },
  addButton: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: SoftPosUi.touchTargetMin,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.sm,
  },
  addButtonText: { ...SoftTypography.h3, marginLeft: SoftSpacing.sm },
});

function createProductSelectorColorStyles(theme: SoftPalette) {
  return StyleSheet.create({
    container: { backgroundColor: theme.bgPrimary },
    header: { borderBottomColor: theme.border, backgroundColor: theme.bgCard },
    headerTitle: { color: theme.textPrimary },
    searchContainer: { backgroundColor: theme.bgCard },
    searchInputContainer: { backgroundColor: theme.bgPrimary, borderColor: theme.border },
    searchInput: { color: theme.textPrimary },
    categoryContainer: { backgroundColor: theme.bgCard },
    categoryButton: { backgroundColor: theme.bgSecondary },
    categoryButtonActive: { backgroundColor: theme.accentDark },
    categoryButtonText: { color: theme.textSecondary },
    categoryButtonTextActive: { color: theme.textInverse },
    loadingText: { color: theme.textSecondary },
    productItem: { backgroundColor: theme.bgCard },
    productItemSelected: { borderColor: theme.accentDark },
    productName: { color: theme.textPrimary },
    productCategory: { color: theme.textSecondary },
    productDescription: { color: theme.textSecondary },
    productPrice: { color: theme.accentDark },
    productStock: { color: theme.textSecondary },
    taxBadgeText: { color: theme.textInverse },
    selectedProductContainer: { backgroundColor: theme.bgCard, borderTopColor: theme.border },
    selectedProductName: { color: theme.textPrimary },
    selectedProductPrice: { color: theme.accentDark },
    quantityLabel: { color: theme.textPrimary },
    quantityInput: { borderColor: theme.border, color: theme.textPrimary, backgroundColor: theme.bgPrimary },
    quantityUnit: { color: theme.textSecondary },
    addButton: { backgroundColor: theme.accentDark },
    addButtonText: { color: theme.textInverse },
  });
}

type ProductSelectorColorStyles = ReturnType<typeof createProductSelectorColorStyles>;

function composeProductSelectorStyles(theme: SoftPalette) {
  const colorStyles = createProductSelectorColorStyles(theme);
  const merged: Record<string, unknown> = {};
  const keys = new Set([...Object.keys(productSelectorLayout), ...Object.keys(colorStyles)]);
  for (const key of keys) {
    const layout = (productSelectorLayout as Record<string, object>)[key];
    const color = (colorStyles as ProductSelectorColorStyles & Record<string, object>)[key];
    merged[key] = layout && color ? [layout, color] : (layout ?? color);
  }
  return merged as typeof productSelectorLayout & ProductSelectorColorStyles;
}
