// POS table tile — touch-friendly card; selection uses border + fill, not focus ring.
import React from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, Pressable, StyleSheet, Platform, type ViewStyle } from 'react-native';

import {
  SoftColors,
  SoftShadows,
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
} from '../constants/SoftTheme';
import { WaveLoader } from '../src/components/common/WaveLoader';

/**
 * Web-only: suppress default browser outline; keyboard focus uses {@link styles.tileKeyboardFocus}.
 * Pointer/touch selection still uses border + fill (tileSelected), not the focus ring.
 */
export const webTablePressableOutlineOff: ViewStyle =
  Platform.OS === 'web' ? ({ outlineStyle: 'none', outlineWidth: 0 } as unknown as ViewStyle) : {};

export interface TableSelectorTileProps {
  tableNumber: number;
  /** Visible name. Defaults to the table number when the tenant has no custom name. */
  label?: string;
  itemCount: number;
  isSelected: boolean;
  isLoading: boolean;
  onPress: () => void;
  /** Smaller tile for the desktop order column. */
  compact?: boolean;
  /** Two-row tablet strip: shorter tiles that still meet the 44dp touch floor. */
  dense?: boolean;
}

export function TableSelectorTile({
  tableNumber,
  label,
  itemCount,
  isSelected,
  isLoading,
  onPress,
  compact = false,
  dense = false,
}: TableSelectorTileProps) {
  const { t } = useTranslation(['checkout']);
  const hasItems = itemCount > 0;
  const statusLabel = hasItems
    ? t('checkout:posFlow.tableSelector.statusOpen')
    : t('checkout:posFlow.tableSelector.statusFree');

  const display = label?.trim() && label.trim() !== `Tisch ${tableNumber}` ? label.trim() : String(tableNumber);
  const named = display !== String(tableNumber);
  const accessibilityLabel = named
    ? t(isSelected ? 'checkout:posFlow.tableSelector.a11ySelectedNamed' : 'checkout:posFlow.tableSelector.a11ySelectNamed', {
        name: display,
      })
    : t(isSelected ? 'checkout:posFlow.tableSelector.a11ySelected' : 'checkout:posFlow.tableSelector.a11ySelect', {
        number: tableNumber,
      });

  return (
    <Pressable
      style={(state) => [
        styles.tile,
        compact && styles.tileCompact,
        dense && styles.tileDense,
        webTablePressableOutlineOff,
        !isSelected && !hasItems && styles.tileFree,
        !isSelected && hasItems && styles.tileOccupied,
        isSelected && styles.tileSelected,
        isLoading && styles.tileDisabled,
        state.pressed && !isLoading && styles.tilePressed,
        // RN Web: hover affordance for mouse; (state as { focused?: boolean }).focused for Tab keyboard navigation
        Platform.OS === 'web' && (state as { hovered?: boolean }).hovered && !state.pressed && !isLoading && styles.tileHovered,
        Platform.OS === 'web' && (state as { focused?: boolean }).focused && !isLoading && styles.tileKeyboardFocus,
      ]}
      onPress={onPress}
      disabled={isLoading}
      hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
      accessibilityLabel={accessibilityLabel}
      accessibilityRole="button"
      accessibilityState={{ selected: isSelected, disabled: isLoading }}>
      <View style={[styles.inner, compact && styles.innerCompact, dense && styles.innerDense]} pointerEvents="none">
        <Text
          style={[
            styles.number,
            compact && styles.numberCompact,
            dense && styles.numberDense,
            !isSelected && !hasItems && styles.numberFree,
            !isSelected && hasItems && styles.numberOccupied,
            isSelected && styles.numberSelected,
          ]}
          numberOfLines={1}
          ellipsizeMode="tail"
          adjustsFontSizeToFit
          minimumFontScale={0.7}
          maxFontSizeMultiplier={1.4}>
          {display}
        </Text>
        {dense ? null : (
          <Text
            style={[
              styles.status,
              !isSelected && !hasItems && styles.statusFree,
              !isSelected && hasItems && styles.statusOccupied,
              isSelected && hasItems && styles.statusSelectedOccupied,
              isSelected && !hasItems && styles.statusSelectedFree,
            ]}
            numberOfLines={1}
            maxFontSizeMultiplier={1.2}>
            {statusLabel}
          </Text>
        )}

        {isLoading && (
          <View style={styles.loadingOverlay}>
            <WaveLoader size={18} color={isSelected ? SoftColors.accentDark : SoftColors.accent} />
          </View>
        )}

        {hasItems && !isLoading && (
          <View style={styles.countBadge}>
            <Text style={styles.countBadgeText}>{itemCount}</Text>
          </View>
        )}
      </View>
    </Pressable>
  );
}

const TILE_W = 96;
const TILE_H = 92;

const styles = StyleSheet.create({
  tile: {
    width: TILE_W,
    minHeight: TILE_H,
    borderRadius: SoftRadius.lg,
    marginRight: SoftSpacing.sm,
    justifyContent: 'center',
    ...SoftShadows.sm,
  },
  tileCompact: {
    width: 80,
    minHeight: 56,
    marginRight: 0,
  },
  tileDense: {
    width: 80,
    minHeight: 44,
    marginRight: 0,
  },
  tileFree: {
    backgroundColor: SoftColors.bgCard,
    borderWidth: 1,
    borderColor: SoftColors.border,
  },
  tileOccupied: {
    backgroundColor: SoftColors.successBg,
    borderWidth: 2,
    borderColor: SoftColors.success,
    ...SoftShadows.md,
  },
  /** Selected: subtle fill + strong border (not focus-outline). */
  tileSelected: {
    backgroundColor: SoftColors.accentLight,
    borderWidth: 3,
    borderColor: SoftColors.accentDark,
    ...SoftShadows.md,
  },
  tileDisabled: {
    opacity: 0.82,
  },
  tilePressed: SoftState.pressedScale,
  tileHovered: {
    opacity: 0.92,
  },
  /** Keyboard focus ring (web) — distinct from selection fill. */
  tileKeyboardFocus: {
    borderWidth: 2,
    borderColor: SoftColors.accent,
    ...(Platform.OS === 'web'
      ? ({ boxShadow: `0 0 0 3px ${SoftColors.accentLight}` } as ViewStyle)
      : {}),
  },
  inner: {
    alignItems: 'center',
    justifyContent: 'center',
    paddingVertical: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.xs,
    position: 'relative',
    minHeight: TILE_H - 4,
  },
  innerCompact: {
    minHeight: 52,
    paddingVertical: 4,
  },
  innerDense: {
    minHeight: 40,
    paddingVertical: 2,
  },
  number: {
    fontSize: 22,
    fontWeight: '800',
    letterSpacing: -0.5,
    lineHeight: 28,
  },
  numberCompact: {
    fontSize: 16,
    lineHeight: 20,
  },
  numberDense: {
    fontSize: 14,
    lineHeight: 18,
  },
  numberFree: {
    color: SoftColors.textPrimary,
  },
  numberOccupied: {
    color: SoftColors.success,
  },
  numberSelected: {
    color: SoftColors.accentDark,
  },
  status: {
    ...SoftTypography.caption,
    marginTop: 2,
    fontWeight: '600',
    letterSpacing: 0.2,
  },
  statusFree: {
    color: SoftColors.textMuted,
  },
  statusOccupied: {
    color: SoftColors.success,
  },
  statusSelectedFree: {
    color: SoftColors.accentDark,
    opacity: 0.85,
  },
  statusSelectedOccupied: {
    color: SoftColors.success,
  },
  loadingOverlay: {
    ...StyleSheet.absoluteFill,
    justifyContent: 'center',
    alignItems: 'center',
    borderRadius: SoftRadius.lg,
    backgroundColor: 'rgba(255,255,255,0.35)',
  },
  countBadge: {
    position: 'absolute',
    top: 4,
    right: 4,
    backgroundColor: SoftColors.warning,
    borderRadius: SoftRadius.full,
    minWidth: 22,
    height: 22,
    paddingHorizontal: 5,
    alignItems: 'center',
    justifyContent: 'center',
    ...SoftShadows.sm,
  },
  countBadgeText: {
    ...SoftTypography.caption,
    fontSize: 11,
    fontWeight: '800',
    color: SoftColors.textInverse,
  },
});
