/**
 * POS ürün satırı: tek tıkla sepete ekleme (one-tap add). Extras: group.products only (Phase C; legacy modifiers removed).
 * Memoized: re-renders only when product.id or selected modifiers (ids+prices) change.
 */
import React, { memo, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, Pressable, StyleSheet, Image } from 'react-native';

import { ModifierOptionChips } from './ModifierOptionChips';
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

/** Add-on product selected (chip tap). Adds one cart line: addItem(productId, 1, { productName, unitPrice }). */
export type OnAddAddOn = (addOn: AddOnSelection) => void;

interface ProductRowProps {
  product: Product;
  pendingModifiers: ModifierChipItem[];
  /** Phase D PR-B: add product only; modifiers not sent on request (display-only via pendingModifiers). */
  onAdd: (product: Product) => void;
  /** Add-on product selected → one cart line (no modifier state). Phase D: onAddModifier removed. */
  onAddAddOn?: OnAddAddOn;
  /** When product has add-on groups, open bottom sheet (base + add-ons as flat cart). */
  onOpenAddOnSheet?: (product: Product) => void;
  onLongPressProduct?: (product: Product) => void;
  getCategoryEmoji?: (category?: string) => string;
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

function ProductRowInner({
  product,
  pendingModifiers,
  onAdd,
  onAddAddOn,
  onOpenAddOnSheet,
  onLongPressProduct,
  getCategoryEmoji,
}: ProductRowProps) {
  const displayLocale = useProductDisplayLocale();
  const { t } = useTranslation(['checkout']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createProductRowStyles(theme), [theme]);
  const displayName = useMemo(
    () => resolveProductDisplayName(product, displayLocale),
    [product, displayLocale]
  );
  const displayDescription = useMemo(
    () => resolveProductDisplayDescription(product, displayLocale),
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

  const handleRowPress = () => {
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
      testID={`product-row-${product.id}`}
      style={({ pressed }) => [styles.card, pressed && styles.cardPressed]}
      onPress={handleRowPress}
      onLongPress={handleLongPress}
      accessibilityRole="button"
      accessibilityLabel={`${displayName}, ${formatPrice(product.price)}, ${t('checkout:addToCart')}`}
      accessibilityHint={
        onLongPressProduct ? t('checkout:quickQuantity.longPressHint') : undefined
      }>
      <View style={styles.mainRow}>
        <View
          style={[
            styles.thumbnail,
            isCategoryColor(product.categoryColor)
              ? { backgroundColor: categoryColorTint(product.categoryColor, 0.22) }
              : null,
          ]}>
          {showHttpsImage && !imageFailed ? (
            <Image
              source={{ uri: trimmedImageUrl }}
              style={styles.thumbnailImage}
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

        <View style={styles.info}>
          <Text style={styles.name} numberOfLines={1}>
            {displayName}
          </Text>
          {displayDescription ? (
            <Text style={styles.description} numberOfLines={1}>
              {displayDescription}
            </Text>
          ) : null}
          <View style={styles.meta}>
            <View style={styles.priceBadge}>
              <Text style={styles.priceText}>{formatPrice(product.price)}</Text>
            </View>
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
      </View>
    </Pressable>
  );
}

function createProductRowStyles(theme: SoftPalette) {
  return StyleSheet.create({
  card: {
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    ...SoftShadows.sm,
  },
  mainRow: {
    flexDirection: 'row',
    alignItems: 'flex-start',
  },
  thumbnail: {
    width: 64,
    height: 64,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.bgSecondary,
    justifyContent: 'center',
    alignItems: 'center',
    overflow: 'hidden',
  },
  thumbnailImage: {
    width: 64,
    height: 64,
    borderRadius: SoftRadius.md,
  },
  emoji: {
    fontSize: 28,
  },
  info: {
    flex: 1,
    marginLeft: SoftSpacing.md,
    gap: SoftSpacing.xs,
  },
  name: {
    ...SoftTypography.body,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  description: {
    ...SoftTypography.caption,
    color: theme.textMuted,
  },
  meta: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.md,
  },
  priceBadge: {
    backgroundColor: theme.accentLight,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 2,
    borderRadius: SoftRadius.sm,
  },
  priceText: {
    ...SoftTypography.price,
    color: theme.accentDark,
  },
  cardPressed: SoftState.pressedScale,
  });
}

export const ProductRow = memo(ProductRowInner, (prev, next) => {
  if (prev.product.id !== next.product.id) return false;
  if (prev.product.imageUrl !== next.product.imageUrl) return false;
  if (modifiersKey(prev.pendingModifiers) !== modifiersKey(next.pendingModifiers)) return false;
  if (prev.onAddAddOn !== next.onAddAddOn) return false;
  if (prev.onLongPressProduct !== next.onLongPressProduct) return false;
  return true;
});
