/**
 * POS grid ürün kartı: tek tıkla sepete ekleme. Extras: group.products only (Phase C; legacy modifiers removed).
 * Memoized: re-renders only when product.id or selected modifiers change.
 */
import React, { memo, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, Pressable, StyleSheet, Image } from 'react-native';

import { ModifierOptionChips } from './ModifierOptionChips';
import type { OnAddAddOn } from './ProductRow';
import {
  SoftShadows,
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useProductDisplayLocale } from '../hooks/useProductDisplayLocale';
import type { AddOnSelection } from '../services/api/productModifiersService';
import { Product } from '../services/api/productService';
import { resolveCategoryIcon, isCategoryColor, categoryColorTint } from '../utils/categoryDisplay';
import { formatPrice } from '../utils/formatPrice';
import {
  resolveProductDisplayDescription,
  resolveProductDisplayName,
} from '../utils/productLocalization';

export interface ModifierChipItem {
  id: string;
  name: string;
  price: number;
  quantity?: number;
}

/** Remote http(s) images from admin Bild-URL or uploaded media; other schemes fall back to emoji. */
function isRenderableProductImageUrl(url: string | undefined): boolean {
  const t = url?.trim() ?? '';
  if (!t.length) return false;
  try {
    const u = new URL(t);
    return u.protocol === 'https:' || u.protocol === 'http:';
  } catch {
    return false;
  }
}

function modifiersKey(mods: ModifierChipItem[]): string {
  if (!mods.length) return '';
  return mods
    .slice()
    .sort((a, b) => a.id.localeCompare(b.id))
    .map((m) => `${m.id}:${m.quantity ?? 1}`)
    .join(',');
}

interface ProductGridCardProps {
  product: Product;
  pendingModifiers: ModifierChipItem[];
  /** Phase D PR-B: add product only; modifiers not sent on request. */
  onAdd: (product: Product) => void;
  /** Add-on product selected → add one cart line. Phase D: onAddModifier removed. */
  onAddAddOn?: OnAddAddOn;
  /** When product has add-on groups, open bottom sheet (base + add-ons as flat cart). */
  onOpenAddOnSheet?: (product: Product) => void;
  /** Long-press opens the quick quantity sheet (and keeps tap-to-add-1 intact). */
  onLongPressProduct?: (product: Product) => void;
  getCategoryEmoji?: (category?: string) => string;
}

function ProductGridCardInner({
  product,
  pendingModifiers,
  onAdd,
  onAddAddOn,
  onOpenAddOnSheet,
  onLongPressProduct,
  getCategoryEmoji,
}: ProductGridCardProps) {
  const displayLocale = useProductDisplayLocale();
  const { t } = useTranslation(['checkout']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createProductGridCardStyles(theme), [theme]);
  const displayName = useMemo(
    () => resolveProductDisplayName(product, displayLocale),
    [product, displayLocale]
  );

  const groups = product.modifierGroups ?? [];
  /** Phase C: only groups with add-on products (group.products). Legacy group.modifiers removed. */
  const groupsWithProducts = useMemo(
    () => groups.filter((g) => (g.products ?? []).length > 0),
    [product.modifierGroups]
  );
  const hasAddOnProducts = groupsWithProducts.length > 0;

  const trimmedImageUrl = product.imageUrl?.trim() ?? '';
  const showHttpsImage = isRenderableProductImageUrl(trimmedImageUrl);
  const [imageFailed, setImageFailed] = useState(false);

  useEffect(() => {
    setImageFailed(false);
  }, [trimmedImageUrl]);

  const handlePress = () => {
    if (hasAddOnProducts && onOpenAddOnSheet) onOpenAddOnSheet(product);
    else onAdd(product);
  };

  const handleLongPress = onLongPressProduct
    ? () => {
        onLongPressProduct(product);
      }
    : undefined;

  return (
    <Pressable
      testID={`product-grid-card-${product.id}`}
      style={({ pressed }) => [styles.card, pressed && styles.cardPressed]}
      onPress={handlePress}
      onLongPress={handleLongPress}
      accessibilityRole="button"
      accessibilityLabel={`${displayName}, ${formatPrice(product.price)}, ${t('checkout:addToCart')}`}
      accessibilityHint={
        onLongPressProduct ? t('checkout:quickQuantity.longPressHint') : undefined
      }>
      <View
        style={[
          styles.imageWrapper,
          isCategoryColor(product.categoryColor)
            ? { backgroundColor: categoryColorTint(product.categoryColor, 0.22) }
            : null,
        ]}>
        {showHttpsImage && !imageFailed ? (
          <Image
            source={{ uri: trimmedImageUrl }}
            style={styles.gridImage}
            resizeMode="cover"
            onError={() => {
              setImageFailed(true);
            }}
          />
        ) : (
          <Text style={styles.emoji}>
            {getCategoryEmoji
              ? getCategoryEmoji(product.productCategory || product.category)
              : resolveCategoryIcon(product.categoryIcon)}
          </Text>
        )}
      </View>
      <View style={styles.content}>
        <Text
          style={[
            styles.category,
            isCategoryColor(product.categoryColor) ? { color: product.categoryColor } : null,
          ]}>
          {product.productCategory || product.category}
        </Text>
        <Text style={styles.name} numberOfLines={2}>
          {displayName}
        </Text>
        <View style={styles.priceBadge}>
          <Text style={styles.priceText}>{formatPrice(product.price)}</Text>
        </View>
        {hasAddOnProducts &&
          onAddAddOn &&
          groupsWithProducts.map((group) => (
            <ModifierOptionChips
              key={group.id}
              label={group.name}
              modifiers={(group.products ?? []).map((p) => ({
                id: p.productId,
                name: resolveProductDisplayName(p, displayLocale),
                price: p.price,
              }))}
              selectedModifiers={[]}
              onAdd={(m) => {
                onAddAddOn({ productId: m.id, productName: m.name, price: m.price });
              }}
              hideQuantityStepper
              loading={false}
            />
          ))}
      </View>
    </Pressable>
  );
}

function createProductGridCardStyles(theme: SoftPalette) {
  return StyleSheet.create({
  card: {
    width: '100%',
    alignSelf: 'stretch',
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.xl,
    marginBottom: SoftSpacing.xs,
    overflow: 'hidden',
    ...SoftShadows.sm,
  },
  imageWrapper: {
    aspectRatio: 1,
    backgroundColor: theme.bgSecondary,
    justifyContent: 'center',
    alignItems: 'center',
    overflow: 'hidden',
  },
  gridImage: StyleSheet.absoluteFill,
  emoji: { fontSize: 40 },
  content: { padding: SoftSpacing.md, gap: SoftSpacing.xs },
  category: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    textTransform: 'uppercase' as const,
  },
  name: { ...SoftTypography.body, fontWeight: '600', color: theme.textPrimary },
  priceBadge: {
    backgroundColor: theme.accentLight,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 2,
    borderRadius: SoftRadius.sm,
    alignSelf: 'flex-start',
  },
  priceText: { ...SoftTypography.price, color: theme.accentDark },
  cardPressed: SoftState.pressedScale,
  });
}

export const ProductGridCard = memo(ProductGridCardInner, (prev, next) => {
  if (prev.product.id !== next.product.id) return false;
  if (prev.product.imageUrl !== next.product.imageUrl) return false;
  if (modifiersKey(prev.pendingModifiers) !== modifiersKey(next.pendingModifiers)) return false;
  if (prev.onAddAddOn !== next.onAddAddOn) return false;
  if (prev.onLongPressProduct !== next.onLongPressProduct) return false;
  return true;
});
