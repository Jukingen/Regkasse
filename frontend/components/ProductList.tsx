// Soft minimal product list with grid/list view modes.
// POS: Tek tıkla sepete ekleme; Extras tıklanabilir chip ile seçilir (onAddProduct + onToggleModifier).
import React, { useState, useEffect, useCallback, useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { Ionicons } from '@expo/vector-icons';
import {
  View,
  Text,
  Pressable,
  StyleSheet,
  FlatList,
  RefreshControl,
  ScrollView,
  useWindowDimensions,
  Platform,
} from 'react-native';

import { ProductGridCard } from './ProductGridCard';
import { ProductRow, type ModifierChipItem, type OnAddAddOn } from './ProductRow';
import {
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
  SoftShadows,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { getContentPaddingHorizontal } from '../constants/breakpoints';
import { useVerticalProfileContext } from '../contexts/VerticalProfileContext';
import { useProductsUnified } from '../hooks/useProductsUnified';
import {
  POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';
import { Product } from '../services/api/productService';
import { PosListSkeleton } from './PosListSkeleton';
import { WaveLoader } from '../src/components/common/WaveLoader';
import {
  categoryColorTint,
  isCategoryColor,
  resolveCategoryIcon,
} from '../utils/categoryDisplay';
import { orderCategories, orderProductsByCategory, pickFavoriteProducts } from '../utils/posUiChrome';
import { formatPrice } from '../utils/formatPrice';

/** Breakpoint: tablet = 768+ for grid columns. */
const TABLET_MIN_WIDTH = 768;

/**
 * Pixel width of one grid cell. Percentage fallbacks collapse inside a flex row;
 * an explicit width keeps cards side by side in the catalog column.
 */
export function catalogGridItemWidth(
  paneWidth: number,
  columns: number,
  horizontalPadding: number
): number {
  if (paneWidth <= 0 || columns <= 0) return 0;
  const inner = paneWidth - horizontalPadding * 2;
  if (inner <= 0) return 0;
  return Math.floor(inner / columns);
}

/** More columns on a wide catalog so square product photos stay near 220px. */
export function catalogGridColumns(paneWidth: number, isTablet: boolean): number {
  if (!isTablet) return 2;
  if (paneWidth <= 0) return 3;
  return Math.min(6, Math.max(3, Math.floor(paneWidth / 220)));
}

function gridCellLayout(paneWidth: number, columns: number, horizontalPadding: number) {
  const measured = catalogGridItemWidth(paneWidth, columns, horizontalPadding);
  if (measured > 0) {
    return {
      width: measured,
      flexGrow: 0,
      flexShrink: 0,
      flexBasis: measured,
    };
  }
  const share = `${100 / columns}%`;
  return {
    width: share,
    flexGrow: 0,
    flexShrink: 0,
    flexBasis: share,
  };
}

/** Ürün satırına tıklanınca (eski modal akışı – artık kullanılmıyor, onAddProduct tercih edilir) */
export type OnProductSelect = (product: Product) => void;

interface ProductListProps {
  /** null = "Alle", string = category id from backend */
  categoryFilterId?: string | null;
  categoryFilter?: string;
  stockStatusFilter?: 'in-stock' | 'out-of-stock' | 'low-stock';
  searchQuery?: string;
  onProductSelect?: OnProductSelect;
  /** POS: Ürün bazında bekleyen modifier seçimi; key = productId */
  pendingModifiersByProduct?: Record<string, ModifierChipItem[]>;
  /** POS: Tek tıkla sepete ekle (product only; Phase D PR-B: no selectedModifiers on request). */
  onAddProduct?: (product: Product) => void;
  /** Add-on tapped → one cart line (addItem); no modifier state. Phase D: onAddModifier removed. */
  onAddAddOn?: OnAddAddOn;
  /** Add-on grupları olan ürün tıklandığında bottom sheet aç (base + add-on'lar flat cart). */
  onOpenAddOnSheet?: (product: Product) => void;
  /** Long-press product card (quick quantity; favorite stays available in the sheet). */
  onLongPressProduct?: (product: Product) => void;
  showStockInfo?: boolean;
  showTaxInfo?: boolean;
  ListHeaderComponent?: React.ComponentType<any> | React.ReactElement | null;
  ListFooterComponent?: React.ComponentType<any> | React.ReactElement | null;
}

export const ProductList: React.FC<ProductListProps> = ({
  categoryFilterId,
  categoryFilter,
  stockStatusFilter,
  searchQuery,
  onProductSelect,
  pendingModifiersByProduct = {},
  onAddProduct,
  onAddAddOn,
  onOpenAddOnSheet,
  onLongPressProduct,
  showStockInfo = false,
  showTaxInfo = true,
  ListHeaderComponent,
  ListFooterComponent,
}) => {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => createProductListStyles(theme), [theme]);
  const quickQuantityEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY);
  const longPressProduct = quickQuantityEnabled ? onLongPressProduct : undefined;
  const { width: screenWidth } = useWindowDimensions();
  const isTablet = screenWidth >= TABLET_MIN_WIDTH;
  const contentPaddingH = getContentPaddingHorizontal(screenWidth);
  const useInlineExtras = Boolean(onAddProduct);

  const {
    products: cachedProducts,
    loading: cacheLoading,
    error: cacheError,
    refreshData,
    searchProducts,
    getProductsByCategory,
    categories,
  } = useProductsUnified();
  const { posChrome } = useVerticalProfileContext();
  const favoriteProducts = useMemo(
    () => pickFavoriteProducts(cachedProducts, posChrome.favoriteProductIds),
    [cachedProducts, posChrome.favoriteProductIds]
  );

  const [products, setProducts] = useState<Product[]>([]);
  const [refreshing, setRefreshing] = useState(false);
  const [viewMode, setViewMode] = useState<'grid' | 'list'>('grid');
  const [paneWidth, setPaneWidth] = useState(0);

  const gridColumns = catalogGridColumns(paneWidth, isTablet);
  const gridCellStyle = gridCellLayout(paneWidth, gridColumns, contentPaddingH);

  const loadProducts = useCallback(async () => {
    try {
      let productsData: Product[];

      if (searchQuery) {
        productsData = searchProducts(searchQuery);
        if (categoryFilterId != null && categoryFilterId !== '') {
          productsData = productsData.filter(
            (p) => (p as Product & { categoryId?: string }).categoryId === categoryFilterId
          );
        }
      } else if (categoryFilterId != null && categoryFilterId !== '') {
        productsData = getProductsByCategory(categoryFilterId);
      } else if (categoryFilter) {
        productsData = cachedProducts.filter((p) => {
          const productCategory = p.productCategory || p.category;
          return productCategory === categoryFilter;
        });
      } else if (stockStatusFilter) {
        productsData = cachedProducts.filter((p) => {
          switch (stockStatusFilter) {
            case 'in-stock':
              return p.stockQuantity > (p.minStockLevel || 0);
            case 'out-of-stock':
              return p.stockQuantity === 0;
            case 'low-stock':
              return p.stockQuantity <= (p.minStockLevel || 0) && p.stockQuantity > 0;
            default:
              return true;
          }
        });
      } else {
        productsData = getProductsByCategory(null);
      }

      if (!categoryFilterId && posChrome.categoryOrder.length > 0) {
        const orderedCategories = orderCategories(categories, posChrome.categoryOrder);
        productsData = orderProductsByCategory(productsData, orderedCategories);
      }

      setProducts(productsData);
    } catch (err) {
      console.error('Error loading products:', err);
    }
  }, [
    categoryFilterId,
    categoryFilter,
    stockStatusFilter,
    searchQuery,
    cachedProducts,
    categories,
    posChrome.categoryOrder,
    searchProducts,
    getProductsByCategory,
  ]);

  useEffect(() => {
    loadProducts().catch((err: unknown) => {
      console.error('Error loading products:', err);
    });
  }, [cachedProducts, loadProducts]);

  const onRefresh = useCallback(async () => {
    setRefreshing(true);
    try {
      await refreshData();
    } finally {
      setRefreshing(false);
    }
  }, [refreshData]);

  const handleProductSelect = useCallback(
    (product: Product) => {
      if (onProductSelect) onProductSelect(product);
    },
    [onProductSelect]
  );

  // Soft stock status colors
  const getStockStatusColor = (quantity: number, minLevel: number) => {
    if (quantity <= 0) return theme.error;
    if (quantity <= minLevel) return theme.warning;
    return theme.success;
  };

  // Grid product card: inline Extras + Add veya eski tek tıkla seçim
  const renderGridProduct = useCallback(({ item }: { item: Product }) => {
    const card =
      useInlineExtras && onAddProduct ? (
        <ProductGridCard
          product={item}
          pendingModifiers={pendingModifiersByProduct[item.id] ?? []}
          onAdd={onAddProduct}
          onAddAddOn={onAddAddOn}
          onOpenAddOnSheet={onOpenAddOnSheet}
          onLongPressProduct={longPressProduct}
        />
      ) : (
      <Pressable
        style={({ pressed }) => [styles.gridCard, pressed && styles.cardPressed]}
        onPress={() => {
          handleProductSelect(item);
        }}>
        <View
          style={[
            styles.gridImageWrapper,
            isCategoryColor(item.categoryColor)
              ? { backgroundColor: categoryColorTint(item.categoryColor, 0.22) }
              : null,
          ]}>
          <Text style={styles.gridImageEmoji}>{resolveCategoryIcon(item.categoryIcon)}</Text>
        </View>
        <View style={styles.gridContent}>
          <Text
            style={[
              styles.gridCategory,
              isCategoryColor(item.categoryColor) ? { color: item.categoryColor } : null,
            ]}>
            {item.productCategory || item.category}
          </Text>
          <Text style={styles.gridName} numberOfLines={2}>
            {item.name}
          </Text>
          <View style={styles.priceBadge}>
            <Text style={styles.priceText}>{formatPrice(item.price)}</Text>
          </View>
        </View>
      </Pressable>
      );
    return <View style={[styles.gridCell, gridCellStyle]}>{card}</View>;
  }, [
    gridCellStyle,
    handleProductSelect,
    onAddAddOn,
    onAddProduct,
    longPressProduct,
    onOpenAddOnSheet,
    pendingModifiersByProduct,
    styles,
    useInlineExtras,
  ]);

  // List product card: inline Extras (Zutaten) + Add butonu veya eski tek tıkla seçim
  const renderListProduct = useCallback(({ item }: { item: Product }) => {
    if (useInlineExtras && onAddProduct) {
      return (
        <ProductRow
          product={item}
          pendingModifiers={pendingModifiersByProduct[item.id] ?? []}
          onAdd={onAddProduct}
          onAddAddOn={onAddAddOn}
          onOpenAddOnSheet={onOpenAddOnSheet}
          onLongPressProduct={longPressProduct}
        />
      );
    }
    return (
      <Pressable
        style={({ pressed }) => [styles.listCard, pressed && styles.cardPressed]}
        onPress={() => {
          handleProductSelect(item);
        }}>
        <View
          style={[
            styles.listThumbnail,
            isCategoryColor(item.categoryColor)
              ? { backgroundColor: categoryColorTint(item.categoryColor, 0.22) }
              : null,
          ]}>
          <Text style={styles.listEmoji}>{resolveCategoryIcon(item.categoryIcon)}</Text>
        </View>
        <View style={styles.listInfo}>
          <Text style={styles.listName} numberOfLines={1}>
            {item.name}
          </Text>
          {item.description && (
            <Text style={styles.listDescription} numberOfLines={1}>
              {item.description}
            </Text>
          )}
          <View style={styles.listMeta}>
            <View style={styles.priceBadgeSm}>
              <Text style={styles.priceTextSm}>{formatPrice(item.price)}</Text>
            </View>
          </View>
        </View>
      </Pressable>
    );
  }, [
    handleProductSelect,
    onAddAddOn,
    onAddProduct,
    longPressProduct,
    onOpenAddOnSheet,
    pendingModifiersByProduct,
    styles,
    useInlineExtras,
  ]);

  // View mode toggle (soft pills)
  const renderViewModeToggle = () => (
    <View style={styles.viewToggleContainer}>
      <View style={styles.viewToggle}>
        <Pressable
          style={({ pressed }) => [
            styles.toggleBtn,
            viewMode === 'list' && styles.toggleBtnActive,
            pressed && SoftState.pressedScale,
          ]}
          onPress={() => {
            setViewMode('list');
          }}
          accessibilityRole="button"
          accessibilityState={{ selected: viewMode === 'list' }}
          accessibilityLabel={
            viewMode === 'list' ? 'Liste, Listenansicht, ausgewählt' : 'Liste, Listenansicht'
          }
          hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}>
          <Text style={[styles.toggleBtnText, viewMode === 'list' && styles.toggleBtnTextActive]}>
            Liste
          </Text>
        </Pressable>
        <Pressable
          style={({ pressed }) => [
            styles.toggleBtn,
            viewMode === 'grid' && styles.toggleBtnActive,
            pressed && SoftState.pressedScale,
          ]}
          onPress={() => {
            setViewMode('grid');
          }}
          accessibilityRole="button"
          accessibilityState={{ selected: viewMode === 'grid' }}
          accessibilityLabel={
            viewMode === 'grid' ? 'Raster, Rasteransicht, ausgewählt' : 'Raster, Rasteransicht'
          }
          hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}>
          <Text style={[styles.toggleBtnText, viewMode === 'grid' && styles.toggleBtnTextActive]}>
            Raster
          </Text>
        </Pressable>
      </View>
    </View>
  );

  const renderFooter = () => {
    if (!cacheLoading || products.length === 0) return null;
    return (
      <View style={styles.loadingFooter}>
        <WaveLoader size={18} color={theme.accent} />
        <Text style={styles.loadingText}>{t('loadingMore')}</Text>
      </View>
    );
  };

  const listNumColumns = viewMode === 'grid' ? gridColumns : 1;

  const catalogError = cacheError ? (
    <View style={styles.errorBanner} testID="pos-catalog-error">
      <Text style={styles.errorText}>{cacheError}</Text>
      <Pressable
        style={styles.retryButton}
        onPress={() => {
          refreshData().catch((err: unknown) => {
            console.error('Error refreshing products:', err);
          });
        }}
        testID="pos-catalog-retry"
        accessibilityRole="button">
        <Text style={styles.retryButtonText}>{t('retry')}</Text>
      </Pressable>
    </View>
  ) : null;

  return (
    <View
      style={styles.container}
      onLayout={(event) => {
        const next = Math.round(event.nativeEvent.layout.width);
        setPaneWidth((prev) => (prev === next ? prev : next));
      }}>
      <FlatList
        style={styles.list}
        data={products}
        renderItem={viewMode === 'grid' ? renderGridProduct : renderListProduct}
        keyExtractor={(item, index) => item.id || `product-${index}`}
        numColumns={listNumColumns}
        key={`products-${viewMode}-${listNumColumns}`}
        columnWrapperStyle={listNumColumns > 1 ? styles.gridRow : undefined}
        keyboardShouldPersistTaps="handled"
        removeClippedSubviews={false}
        initialNumToRender={12}
        maxToRenderPerBatch={8}
        windowSize={7}
        updateCellsBatchingPeriod={50}
        contentContainerStyle={[
          styles.listContainer,
          viewMode === 'grid' && styles.gridContainer,
          { paddingHorizontal: contentPaddingH },
        ]}
        refreshControl={
          <RefreshControl
            refreshing={refreshing}
            onRefresh={onRefresh}
            colors={[theme.accent]}
            tintColor={theme.accent}
          />
        }
        ListHeaderComponent={
          <View
            style={styles.listHeaderWrap}
            pointerEvents="box-none"
            collapsable={Platform.OS === 'android' ? false : undefined}>
            {typeof ListHeaderComponent === 'function'
              ? React.createElement(ListHeaderComponent)
              : ListHeaderComponent}
            {catalogError}
            {favoriteProducts.length > 0 ? (
              <View testID="pos-favorite-products" style={styles.favoritesSection}>
                <View style={styles.tenantFavoritesHeader}>
                  <Ionicons
                    name="flame-outline"
                    size={18}
                    color={theme.accentDark}
                    accessibilityElementsHidden
                  />
                  <Text style={styles.productsSectionTitle} accessibilityRole="header">
                    Beliebte Produkte
                  </Text>
                </View>
                <ScrollView
                  horizontal
                  nestedScrollEnabled={Platform.OS === 'android'}
                  showsHorizontalScrollIndicator={false}
                  contentContainerStyle={styles.favoritesRow}>
                  {favoriteProducts.map((product) => (
                    <Pressable
                      key={product.id}
                      testID={`pos-favorite-${product.id}`}
                      style={styles.favoriteChip}
                      onPress={() => {
                        if (onOpenAddOnSheet && (product.modifierGroups?.length ?? 0) > 0) {
                          onOpenAddOnSheet(product);
                          return;
                        }
                        if (onAddProduct) {
                          onAddProduct(product);
                          return;
                        }
                        handleProductSelect(product);
                      }}
                      accessibilityRole="button"
                      accessibilityLabel={product.name}>
                      <Text style={styles.favoriteChipText} numberOfLines={1}>
                        {product.name}
                      </Text>
                    </Pressable>
                  ))}
                </ScrollView>
              </View>
            ) : null}
            <View style={styles.productsSectionHeader}>
              <Text style={styles.stepLabel}>3</Text>
              <Text style={styles.productsSectionTitle} accessibilityRole="header">
                Produkte
              </Text>
            </View>
            {renderViewModeToggle()}
          </View>
        }
        ListFooterComponent={
          <>
            {renderFooter()}
            {ListFooterComponent}
          </>
        }
        ListEmptyComponent={
          cacheLoading && !cacheError ? (
            <PosListSkeleton testID="pos-product-skeleton" />
          ) : !cacheLoading && !cacheError ? (
            <View style={styles.emptyContainer}>
              <Text style={styles.emptyText}>
                {searchQuery ? t('noSearchResults') : t('noProductsFound')}
              </Text>
            </View>
          ) : undefined
        }
        showsVerticalScrollIndicator={false}
      />
    </View>
  );
};

function createProductListStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  list: {
    flex: 1,
  },
  listHeaderWrap: {
    zIndex: 1,
    elevation: 1,
  },
  listContainer: {
    padding: SoftSpacing.md,
  },
  gridContainer: {
    paddingHorizontal: SoftSpacing.sm,
  },

  gridRow: {
    width: '100%',
    alignItems: 'stretch',
  },
  gridCell: {
    paddingHorizontal: SoftSpacing.xs,
    paddingBottom: SoftSpacing.xs,
  },
  // Grid Card
  gridCard: {
    width: '100%',
    alignSelf: 'stretch',
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.xl,
    overflow: 'hidden',
    ...SoftShadows.sm,
  },
  cardPressed: {
    opacity: 0.9,
    transform: [{ scale: 0.98 }],
  },
  gridImageWrapper: {
    aspectRatio: 1,
    backgroundColor: theme.bgSecondary,
    justifyContent: 'center',
    alignItems: 'center',
  },
  gridImageEmoji: {
    fontSize: 40,
  },
  gridContent: {
    padding: SoftSpacing.md,
    gap: SoftSpacing.xs,
  },
  gridCategory: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    textTransform: 'uppercase',
  },
  gridName: {
    ...SoftTypography.body,
    fontWeight: '600',
    color: theme.textPrimary,
  },

  // List Card
  listCard: {
    flexDirection: 'row',
    alignItems: 'center',
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    ...SoftShadows.sm,
  },
  listThumbnail: {
    width: 64,
    height: 64,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.bgSecondary,
    justifyContent: 'center',
    alignItems: 'center',
  },
  listEmoji: {
    fontSize: 28,
  },
  listInfo: {
    flex: 1,
    marginLeft: SoftSpacing.md,
    gap: SoftSpacing.xs,
  },
  listName: {
    ...SoftTypography.body,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  listDescription: {
    ...SoftTypography.caption,
    color: theme.textMuted,
  },
  listMeta: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.md,
  },

  // Price Badge
  priceBadge: {
    backgroundColor: theme.accentLight,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    alignSelf: 'flex-start',
  },
  priceBadgeSm: {
    backgroundColor: theme.accentLight,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 2,
    borderRadius: SoftRadius.sm,
  },
  priceText: {
    ...SoftTypography.price,
    color: theme.accentDark,
  },
  priceTextSm: {
    ...SoftTypography.priceSmall,
    color: theme.accentDark,
  },

  // Stock
  stockRow: {
    flexDirection: 'row',
    alignItems: 'center',
    marginTop: SoftSpacing.xs,
  },
  stockDot: {
    width: 6,
    height: 6,
    borderRadius: 3,
    marginRight: SoftSpacing.xs,
  },
  stockText: {
    ...SoftTypography.caption,
    color: theme.textMuted,
  },

  // View Toggle
  productsSectionHeader: {
    flexDirection: 'row',
    alignItems: 'baseline',
    gap: SoftSpacing.xs,
    marginTop: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
  },
  stepLabel: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    width: 14,
  },
  productsSectionTitle: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
    flex: 1,
  },
  favoritesSection: {
    marginTop: SoftSpacing.md,
    gap: SoftSpacing.xs,
  },
  tenantFavoritesHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
  },
  favoritesRow: {
    gap: SoftSpacing.xs,
    paddingVertical: SoftSpacing.xs,
  },
  favoriteChip: {
    maxWidth: 180,
    minHeight: 44,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderRadius: SoftRadius.lg,
    backgroundColor: theme.accentLight,
    borderWidth: 1,
    borderColor: theme.accent,
    alignItems: 'center',
    justifyContent: 'center',
    ...SoftShadows.sm,
  },
  favoriteChipText: {
    ...SoftTypography.body,
    color: theme.accentDark,
    fontWeight: '600',
  },
  viewToggleContainer: {
    alignItems: 'center',
    paddingVertical: SoftSpacing.sm,
  },
  viewToggle: {
    flexDirection: 'row',
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.full,
    padding: SoftSpacing.xs,
    ...SoftShadows.sm,
  },
  toggleBtn: {
    paddingVertical: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.lg,
    minHeight: 44,
    justifyContent: 'center',
    borderRadius: SoftRadius.full,
  },
  toggleBtnActive: {
    backgroundColor: theme.accent,
  },
  toggleBtnText: {
    ...SoftTypography.label,
    color: theme.textSecondary,
  },
  toggleBtnTextActive: {
    color: theme.textPrimary,
    fontWeight: '600',
  },

  // States
  loadingFooter: {
    flexDirection: 'row',
    justifyContent: 'center',
    alignItems: 'center',
    padding: SoftSpacing.lg,
  },
  loadingText: {
    marginLeft: SoftSpacing.sm,
    color: theme.textMuted,
  },
  errorBanner: {
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
  },
  errorText: {
    ...SoftTypography.body,
    color: theme.error,
    textAlign: 'center',
    marginBottom: SoftSpacing.lg,
  },
  retryButton: {
    backgroundColor: theme.accent,
    paddingHorizontal: SoftSpacing.xl,
    paddingVertical: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    ...SoftShadows.sm,
  },
  retryButtonText: {
    ...SoftTypography.label,
    color: theme.textInverse,
  },
  emptyContainer: {
    flex: 1,
    justifyContent: 'center',
    alignItems: 'center',
    padding: SoftSpacing.xxl,
  },
  emptyText: {
    ...SoftTypography.body,
    color: theme.textMuted,
    textAlign: 'center',
  },
});
}
