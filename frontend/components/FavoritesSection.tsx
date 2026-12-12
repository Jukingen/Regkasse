import { Ionicons } from '@expo/vector-icons';
import React, { useMemo } from 'react';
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
import { View, Text, StyleSheet, TouchableOpacity, ScrollView } from 'react-native';

import { Product } from '../services/api/productService';

interface FavoritesSectionProps {
  favoriteProducts: Product[];
  onAddToCart: (product: Product) => void;
}

const FavoritesSection: React.FC<FavoritesSectionProps> = ({ favoriteProducts, onAddToCart }) => {
  const { t } = useTranslation();
  const theme = useSoftTheme();
  const styles = useMemo(() => createMigratedStyles(theme), [theme]);


  if (favoriteProducts.length === 0) {
    return null;
  }

  return (
    <View style={styles.favoritesSection}>
      <Text style={styles.sectionTitleSmall}>{t('cashRegister.quickAdd')}</Text>
      <ScrollView
        horizontal
        showsHorizontalScrollIndicator={false}
        contentContainerStyle={styles.favoritesContainer}>
        {favoriteProducts.map((product) => (
          <TouchableOpacity
            key={product.id}
            style={styles.favoriteProductCard}
            onPress={() => {
              onAddToCart(product);
            }}>
            <View style={styles.favoriteProductContent}>
              <Text style={styles.favoriteProductName} numberOfLines={2}>
                {product.name}
              </Text>
              <Text style={styles.favoriteProductPrice}>€{product.price.toFixed(2)}</Text>
              <View style={styles.addIconContainer}>
                <Ionicons name="add" size={14} color={theme.textInverse} />
              </View>
            </View>
          </TouchableOpacity>
        ))}
      </ScrollView>
    </View>
  );
};

function createMigratedStyles(theme: SoftPalette) {
  return StyleSheet.create({
  favoritesSection: {
    marginBottom: SoftSpacing.sm,
  },
  sectionTitleSmall: {
    ...SoftTypography.caption,
    color: theme.textPrimary,
    marginBottom: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.sm,
    fontWeight: '600',
    fontSize: 12,
  },
  favoritesContainer: {
    paddingHorizontal: SoftSpacing.sm,
  },
  favoriteProductCard: {
    width: 120,
    backgroundColor: theme.bgPrimary,
    marginRight: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    borderWidth: 1,
    borderColor: theme.border,
    shadowColor: '#000',
    shadowOffset: {
      width: 0,
      height: 1,
    },
    shadowOpacity: 0.05,
    shadowRadius: 2,
    elevation: 2,
  },
  favoriteProductContent: {
    padding: SoftSpacing.xs,
    alignItems: 'center',
  },
  favoriteProductName: {
    ...SoftTypography.caption,
    color: theme.textPrimary,
    fontWeight: '600',
    textAlign: 'center',
    marginBottom: SoftSpacing.xs,
    fontSize: 10,
  },
  favoriteProductPrice: {
    ...SoftTypography.caption,
    color: theme.accentDark,
    fontWeight: '600',
    fontSize: 11,
    marginBottom: SoftSpacing.xs,
  },
  addIconContainer: {
    backgroundColor: theme.accentDark,
    width: 20,
    height: 20,
    borderRadius: SoftRadius.sm,
    justifyContent: 'center',
    alignItems: 'center',
  },
});
}

export default FavoritesSection;
