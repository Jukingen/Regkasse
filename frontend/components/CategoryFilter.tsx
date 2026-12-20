// Soft minimal category filter – backend'den gelen kategoriler; "Alle" sadece UI.
import { Ionicons } from '@expo/vector-icons';
import React, { useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Text,
  Pressable,
  StyleSheet,
  ScrollView,
  View,
  useWindowDimensions,
  type DimensionValue,
} from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import {
  SoftShadows,
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { useVerticalProfileContext } from '../contexts/VerticalProfileContext';
import type { CatalogCategory } from '../hooks/useProductsUnified';
import {
  categoryColorTint,
  isCategoryColor,
  resolveCategoryIcon,
  textOnHex,
} from '../utils/categoryDisplay';
import { filterVisibleCategories, orderCategories } from '../utils/posUiChrome';

type CategoryFilterProps = {
  categories: CatalogCategory[];
  selectedCategoryId: string | null;
  onCategoryChange: (categoryId: string | null) => void;
};

const CategoryFilter: React.FC<CategoryFilterProps> = ({
  categories,
  selectedCategoryId,
  onCategoryChange,
}) => {
  const { t } = useTranslation(['products']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createCategoryFilterStyles(theme), [theme]);
  const { posChrome } = useVerticalProfileContext();
  const insets = useSafeAreaInsets();
  const { width } = useWindowDimensions();
  const [viewMode, setViewMode] = useState<'chips' | 'grid'>('chips');
  const gridColumns = width >= 768 ? 4 : 3;
  const tileWidth = `${100 / gridColumns}%` as DimensionValue;
  const visibleCategories = useMemo(
    () =>
      orderCategories(
        filterVisibleCategories(categories, posChrome.hiddenCategories),
        posChrome.categoryOrder
      ),
    [categories, posChrome.categoryOrder, posChrome.hiddenCategories]
  );

  useEffect(() => {
    if (!selectedCategoryId) return;
    if (visibleCategories.some((category) => category.id === selectedCategoryId)) return;
    onCategoryChange(null);
  }, [onCategoryChange, selectedCategoryId, visibleCategories]);

  const renderAllChip = (compact: boolean) => {
    const isSelected = selectedCategoryId === null;
    return (
      <Pressable
        key="__all__"
        style={(state) => [
          compact ? styles.tile : styles.chip,
          isSelected && (compact ? styles.tileSelected : styles.chipSelected),
          state.pressed && styles.chipPressed,
          (state as { focused?: boolean }).focused && SoftState.focusVisible,
        ]}
        onPress={() => {
          onCategoryChange(null);
        }}
        hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
        accessibilityLabel={
          isSelected ? `${t('products:all')}, ${t('products:a11y.selected')}` : t('products:all')
        }
        accessibilityRole="button"
        accessibilityState={{ selected: isSelected }}>
        {compact ? (
          <Text style={styles.tileEmoji} accessibilityElementsHidden>
            📦
          </Text>
        ) : (
          <Ionicons
            name="grid-outline"
            size={16}
            color={isSelected ? textOnHex(theme.accent) : theme.textPrimary}
          />
        )}
        <Text
          style={[
            compact ? styles.tileLabel : styles.chipText,
            isSelected && (compact ? styles.tileLabelSelected : styles.chipTextSelected),
            isSelected && { color: textOnHex(theme.accent) },
          ]}
          numberOfLines={compact ? 2 : 1}
          ellipsizeMode="tail">
          {t('products:all')}
        </Text>
      </Pressable>
    );
  };

  const renderCategory = (cat: CatalogCategory, compact: boolean) => {
    const isSelected = selectedCategoryId === cat.id;
    const icon = resolveCategoryIcon(cat.icon);
    const color = isCategoryColor(cat.color) ? cat.color : undefined;
    const selectedBg = color ?? theme.accent;
    const selectedText = textOnHex(selectedBg);
    const unselectedBg = color ? categoryColorTint(color, 0.16) : theme.bgCard;
    const unselectedBorder = color ?? theme.borderLight;

    return (
      <Pressable
        key={cat.id}
        style={(state) => [
          compact ? styles.tile : styles.chip,
          {
            backgroundColor: isSelected ? selectedBg : unselectedBg,
            borderColor: isSelected ? selectedBg : unselectedBorder,
          },
          state.pressed && styles.chipPressed,
          (state as { focused?: boolean }).focused && SoftState.focusVisible,
        ]}
        onPress={() => {
          onCategoryChange(cat.id);
        }}
        hitSlop={{ top: 10, bottom: 10, left: 10, right: 10 }}
        accessibilityLabel={
          isSelected ? `${cat.name}, ${t('products:a11y.selected')}` : cat.name
        }
        accessibilityRole="button"
        accessibilityState={{ selected: isSelected }}>
        <Text
          style={compact ? styles.tileEmoji : styles.chipEmoji}
          accessibilityElementsHidden>
          {icon}
        </Text>
        <Text
          style={[
            compact ? styles.tileLabel : styles.chipText,
            isSelected && (compact ? styles.tileLabelSelected : styles.chipTextSelected),
            isSelected && { color: selectedText },
          ]}
          numberOfLines={compact ? 2 : 1}
          ellipsizeMode="tail">
          {cat.name}
        </Text>
      </Pressable>
    );
  };

  return (
    <View>
      <View style={styles.viewToggleRow}>
        <Pressable
          style={[styles.viewToggleBtn, viewMode === 'chips' && styles.viewToggleBtnActive]}
          onPress={() => {
            setViewMode('chips');
          }}
          accessibilityRole="button"
          accessibilityState={{ selected: viewMode === 'chips' }}
          accessibilityLabel={`${t('products:viewChips')}, ${t('products:a11y.chipView')}`}>
          <Ionicons
            name="ellipsis-horizontal"
            size={16}
            color={theme.textPrimary}
          />
          <Text
            style={[
              styles.viewToggleText,
              viewMode === 'chips' && styles.viewToggleTextActive,
            ]}>
            {t('products:viewChips')}
          </Text>
        </Pressable>
        <Pressable
          style={[styles.viewToggleBtn, viewMode === 'grid' && styles.viewToggleBtnActive]}
          onPress={() => {
            setViewMode('grid');
          }}
          accessibilityRole="button"
          accessibilityState={{ selected: viewMode === 'grid' }}
          accessibilityLabel={`${t('products:viewGrid')}, ${t('products:a11y.gridView')}`}>
          <Ionicons
            name="grid-outline"
            size={16}
            color={theme.textPrimary}
          />
          <Text
            style={[
              styles.viewToggleText,
              viewMode === 'grid' && styles.viewToggleTextActive,
            ]}>
            {t('products:viewGrid')}
          </Text>
        </Pressable>
      </View>

      {viewMode === 'chips' ? (
        <ScrollView
          horizontal
          showsHorizontalScrollIndicator={false}
          contentContainerStyle={[
            styles.container,
            { paddingRight: Math.max(SoftSpacing.md, insets.right) },
          ]}>
          {renderAllChip(false)}
          {visibleCategories.map((cat) => renderCategory(cat, false))}
        </ScrollView>
      ) : (
        <View
          style={[
            styles.grid,
            { paddingRight: Math.max(SoftSpacing.md, insets.right) },
          ]}>
          <View style={[styles.tileWrap, { width: tileWidth }]}>{renderAllChip(true)}</View>
          {visibleCategories.map((cat) => (
            <View key={cat.id} style={[styles.tileWrap, { width: tileWidth }]}>
              {renderCategory(cat, true)}
            </View>
          ))}
        </View>
      )}
    </View>
  );
};

function createCategoryFilterStyles(theme: SoftPalette) {
  return StyleSheet.create({
  viewToggleRow: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.xs,
    gap: SoftSpacing.sm,
  },
  viewToggleBtn: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    minHeight: 44,
    borderRadius: SoftRadius.full,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.borderLight,
  },
  viewToggleBtnActive: {
    backgroundColor: theme.accent,
    borderColor: theme.accent,
  },
  viewToggleText: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
  },
  viewToggleTextActive: {
    color: theme.textPrimary,
    fontWeight: '600',
  },
  container: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    gap: SoftSpacing.sm,
  },
  grid: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.sm,
  },
  tileWrap: {
    padding: SoftSpacing.xs,
  },
  chip: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    minHeight: 44,
    maxWidth: 260,
    borderRadius: SoftRadius.full,
    backgroundColor: theme.bgCard,
    marginRight: SoftSpacing.sm,
    gap: SoftSpacing.xs,
    borderWidth: 1,
    borderColor: theme.borderLight,
    ...SoftShadows.sm,
  },
  tile: {
    alignItems: 'center',
    justifyContent: 'center',
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.md,
    minHeight: 88,
    borderRadius: SoftRadius.lg,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.borderLight,
    gap: SoftSpacing.xs,
    ...SoftShadows.sm,
  },
  chipSelected: {
    backgroundColor: theme.accent,
    borderColor: theme.accent,
  },
  tileSelected: {
    backgroundColor: theme.accent,
    borderColor: theme.accent,
  },
  chipPressed: SoftState.pressedScale,
  chipEmoji: {
    fontSize: 16,
  },
  chipText: {
    ...SoftTypography.label,
    color: theme.textPrimary,
    flexShrink: 1,
  },
  chipTextSelected: {
    color: theme.textInverse,
    fontWeight: '600',
  },
  tileEmoji: {
    fontSize: 28,
  },
  tileLabel: {
    ...SoftTypography.caption,
    color: theme.textPrimary,
    textAlign: 'center',
  },
  tileLabelSelected: {
    color: theme.textInverse,
    fontWeight: '600',
  },
});
}

export default CategoryFilter;
