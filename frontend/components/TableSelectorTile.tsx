// POS table tile — touch-friendly card; selection uses border + fill, not focus ring.
import { Ionicons } from '@expo/vector-icons';
import React, { useMemo } from 'react';
import { useTranslation } from 'react-i18next';
import { View, Text, Pressable, StyleSheet, Platform, type ViewStyle } from 'react-native';

import {
  SoftShadows,
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import { WaveLoader } from '../src/components/common/WaveLoader';
import {
  POS_TABLE_STATUS_BACKGROUNDS,
  POS_TABLE_STATUS_COLORS,
  POS_TABLE_STATUS_ICONS,
  type PosTableVisualStatus,
} from '../utils/posTableStatus';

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
  status?: PosTableVisualStatus;
}

function statusLabelFor(
  status: PosTableVisualStatus,
  t: (key: string) => string
): string {
  if (status === 'occupied') return t('checkout:posFlow.tableSelector.statusOccupied');
  if (status === 'reserved') return t('checkout:posFlow.tableSelector.statusReserved');
  if (status === 'cleaning') return t('checkout:posFlow.tableSelector.statusCleaning');
  return t('checkout:posFlow.tableSelector.statusFree');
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
  status,
}: TableSelectorTileProps) {
  const { t } = useTranslation(['checkout']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createTableSelectorTileStyles(theme), [theme]);
  const visualStatus: PosTableVisualStatus = status ?? (itemCount > 0 ? 'occupied' : 'empty');
  const hasItems = itemCount > 0;
  const statusLabel = statusLabelFor(visualStatus, (key) => t(key));
  const statusColor = POS_TABLE_STATUS_COLORS[visualStatus];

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
      testID={`pos-table-tile-${tableNumber}`}
      style={(state) => [
        styles.tile,
        compact && styles.tileCompact,
        dense && styles.tileDense,
        webTablePressableOutlineOff,
        !isSelected && {
          backgroundColor: POS_TABLE_STATUS_BACKGROUNDS[visualStatus],
          borderWidth: visualStatus === 'empty' ? 1 : 2,
          borderColor: statusColor,
        },
        isSelected && styles.tileSelected,
        isLoading && styles.tileDisabled,
        state.pressed && !isLoading && styles.tilePressed,
        Platform.OS === 'web' && (state as { hovered?: boolean }).hovered && !state.pressed && !isLoading && styles.tileHovered,
        Platform.OS === 'web' && (state as { focused?: boolean }).focused && !isLoading && styles.tileKeyboardFocus,
      ]}
      onPress={onPress}
      disabled={isLoading}
      hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
      accessibilityLabel={`${accessibilityLabel}, ${statusLabel}`}
      accessibilityRole="button"
      accessibilityState={{ selected: isSelected, disabled: isLoading }}>
      <View style={[styles.inner, compact && styles.innerCompact, dense && styles.innerDense]} pointerEvents="none">
        <Ionicons
          name={POS_TABLE_STATUS_ICONS[visualStatus]}
          size={dense ? 12 : 16}
          color={isSelected ? theme.accentDark : statusColor}
        />
        <Text
          style={[
            styles.number,
            compact && styles.numberCompact,
            dense && styles.numberDense,
            { color: isSelected ? theme.accentDark : statusColor },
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
              { color: isSelected ? theme.accentDark : statusColor },
            ]}
            numberOfLines={1}
            maxFontSizeMultiplier={1.2}>
            {statusLabel}
          </Text>
        )}

        {isLoading && (
          <View style={styles.loadingOverlay}>
            <WaveLoader size={18} color={isSelected ? theme.accentDark : theme.accent} />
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

function createTableSelectorTileStyles(theme: SoftPalette) {
  return StyleSheet.create({
  tile: {
    width: TILE_W,
    minHeight: TILE_H,
    minWidth: 44,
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
  tileSelected: {
    backgroundColor: theme.accentLight,
    borderWidth: 3,
    borderColor: theme.accentDark,
    ...SoftShadows.md,
  },
  tileDisabled: {
    opacity: 0.82,
  },
  tilePressed: SoftState.pressedScale,
  tileHovered: {
    opacity: 0.92,
  },
  tileKeyboardFocus: {
    borderWidth: 2,
    borderColor: theme.accent,
    ...(Platform.OS === 'web'
      ? ({ boxShadow: `0 0 0 3px ${theme.accentLight}` } as ViewStyle)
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
  status: {
    ...SoftTypography.caption,
    marginTop: 2,
    fontWeight: '600',
    letterSpacing: 0.2,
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
    backgroundColor: theme.warning,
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
    color: theme.textInverse,
  },
});
}
