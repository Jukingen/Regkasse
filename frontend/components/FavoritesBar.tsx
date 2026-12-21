import React, { useCallback, useMemo } from 'react';
import { View, Text, Pressable, Alert, StyleSheet } from 'react-native';
import { ScrollView } from 'react-native-gesture-handler';
import Swipeable, { type SwipeableMethods } from 'react-native-gesture-handler/ReanimatedSwipeable';
import type { SharedValue } from 'react-native-reanimated';

import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useCart } from '../contexts/CartContext';
import type { FavoriteItem } from '../hooks/useFavorites';
import { formatPrice } from '../utils/formatPrice';

export type FavoritesBarProps = {
  favorites: FavoriteItem[];
  removeFavorite: (favoriteId: string) => Promise<void>;
  /** Optional toast/feedback after a favorite line was added to the cart. */
  onProductAdded?: (productName: string) => void;
  /** When false, taps do not add to the cart (Waiter/Cashier order gate). */
  canAddToCart?: boolean;
  onAddDenied?: () => void;
};

export function FavoritesBar({
  favorites,
  removeFavorite,
  onProductAdded,
  canAddToCart = true,
  onAddDenied,
}: FavoritesBarProps) {
  const { addItem } = useCart();
  const theme = useSoftTheme();
  const styles = useMemo(() => createFavoritesBarStyles(theme), [theme]);

  const addToCart = useCallback(
    async (fav: FavoriteItem) => {
      if (!canAddToCart) {
        onAddDenied?.();
        return;
      }
      await addItem(fav.productId, 1, {
        productName: fav.productName,
        unitPrice: fav.productPrice,
      });
      onProductAdded?.(fav.productName);
    },
    [addItem, canAddToCart, onAddDenied, onProductAdded]
  );

  const renderRightActions = useCallback(
    (
      favoriteId: string,
      _progress: SharedValue<number>,
      _translation: SharedValue<number>,
      swipeableMethods: SwipeableMethods
    ) => (
      <Pressable
        style={styles.deleteButton}
        onPress={() => {
          swipeableMethods.close();
          void removeFavorite(favoriteId);
        }}
        accessibilityRole="button"
        accessibilityLabel="Favorit entfernen">
        <Text style={styles.deleteText}>🗑️</Text>
      </Pressable>
    ),
    [removeFavorite]
  );

  if (favorites.length === 0) {
    return (
      <View style={styles.emptyFavorites}>
        <Text style={styles.emptyText}>
          ⭐ Menge oder Favorit: Produkt lange gedrückt halten
        </Text>
      </View>
    );
  }

  return (
    <ScrollView
      horizontal
      showsHorizontalScrollIndicator={false}
      style={styles.favoritesBar}
      contentContainerStyle={styles.favoritesBarContent}
      // Prefer intentional left-swipe delete over accidental scroll steal
      nestedScrollEnabled>
      {favorites.map((fav) => (
        <Swipeable
          key={fav.id}
          friction={2}
          overshootRight={false}
          rightThreshold={40}
          dragOffsetFromRight={20}
          renderRightActions={(progress, translation, methods) =>
            renderRightActions(fav.id, progress, translation, methods)
          }>
          <Pressable
            testID={`pos-cashier-favorite-${fav.productId}`}
            style={styles.favoriteItem}
            onPress={() => void addToCart(fav)}
            onLongPress={() => {
              Alert.alert('Aus Favoriten entfernen?', fav.productName, [
                { text: 'Abbrechen', style: 'cancel' },
                { text: 'Entfernen', onPress: () => void removeFavorite(fav.id) },
              ]);
            }}
            accessibilityRole="button"
            accessibilityLabel={`${fav.productName}, ${formatPrice(fav.productPrice)}`}>
            <Text style={styles.favoriteIcon}>⭐</Text>
            <Text style={styles.favoriteName} numberOfLines={1}>
              {fav.productName}
            </Text>
            <Text style={styles.favoritePrice}>{formatPrice(fav.productPrice)}</Text>
          </Pressable>
        </Swipeable>
      ))}
    </ScrollView>
  );
}

function createFavoritesBarStyles(theme: SoftPalette) {
  return StyleSheet.create({
  favoritesBar: {
    maxHeight: 88,
    marginVertical: SoftSpacing.xs,
  },
  favoritesBarContent: {
    paddingHorizontal: SoftSpacing.sm,
  },
  favoriteItem: {
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.md,
    padding: SoftSpacing.sm,
    marginHorizontal: 4,
    alignItems: 'center',
    justifyContent: 'center',
    width: 76,
    minHeight: 44,
    borderWidth: 1,
    borderColor: theme.borderLight,
    ...SoftShadows.sm,
  },
  favoriteIcon: {
    fontSize: 22,
  },
  favoriteName: {
    ...SoftTypography.caption,
    fontSize: 11,
    color: theme.textPrimary,
    textAlign: 'center',
    marginTop: 2,
    fontWeight: '600',
  },
  favoritePrice: {
    fontSize: 11,
    color: theme.textSecondary,
    fontWeight: '700',
    marginTop: 2,
  },
  deleteButton: {
    backgroundColor: theme.error,
    justifyContent: 'center',
    alignItems: 'center',
    width: 60,
    borderRadius: SoftRadius.md,
    marginHorizontal: 4,
  },
  deleteText: {
    fontSize: 20,
  },
  emptyFavorites: {
    padding: SoftSpacing.md,
    alignItems: 'center',
    backgroundColor: theme.bgSecondary,
    marginHorizontal: SoftSpacing.sm,
    marginVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.md,
  },
  emptyText: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    textAlign: 'center',
  },
});
}
