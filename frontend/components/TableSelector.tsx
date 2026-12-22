// Soft minimal table selector component
import { Ionicons } from '@expo/vector-icons';
import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  View,
  Text,
  Pressable,
  ScrollView,
  StyleSheet,
  Vibration,
  type LayoutChangeEvent,
  type NativeScrollEvent,
  type NativeSyntheticEvent,
} from 'react-native';
import { Gesture, GestureDetector } from 'react-native-gesture-handler';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { TableSelectorTile, webTablePressableOutlineOff } from './TableSelectorTile';
import { TableStatusLegend } from './TableStatusLegend';
import { Breakpoints } from '../constants/breakpoints';
import {
  SoftShadows,
  SoftSpacing,
  SoftRadius,
  SoftState,
  SoftTypography,
  type SoftPalette,
} from '../constants/SoftTheme';
import { useSoftTheme } from '../hooks/useSoftTheme';
import {
  POS_FEATURE_FLAG_ENABLE_TABLE_OPS,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';
import { useAuth } from '../contexts/AuthContext';
import { useVerticalFeatures } from '../contexts/VerticalProfileContext';
import {
  getEffectiveTables,
  layoutWriteErrorMessage,
  resetUserLayout,
  saveUserLayout,
  toUserLayoutSaveItems,
  type EffectiveTableDto,
} from '../services/api/posTables';
import { applyTableDrag, applyTableResize } from '../utils/tableLayoutGeometry';
import {
  canScrollTablesFurther,
  TABLE_STRIP_MAX_HEIGHT,
  TABLE_STRIP_ROWS,
  TABLE_STRIP_TILE_GAP,
  TABLE_STRIP_TILE_WIDTH,
  TABLE_WRAP_LIMIT,
  visibleStripTableRange,
} from '../utils/posTableStrip';
import { tableLabel, tableNumbers } from '../utils/posUiChrome';
import { hasPermission } from '../utils/posPermissions';
import { usePosWindowWidth } from '../utils/posWindowWidth';
import {
  POS_TABLE_STATUS_BACKGROUNDS,
  POS_TABLE_STATUS_COLORS,
  resolvePosTableStatus,
  type PosTableVisualStatus,
} from '../utils/posTableStatus';

function tableDisplayName(table: EffectiveTableDto): string {
  const name = table.name.trim();
  return name || `Tisch ${table.number}`;
}

function CanvasTableTile({
  table,
  editing,
  status,
  isSelected,
  isLoading,
  onSelect,
  onDragEnd,
  onResizeEnd,
}: {
  table: EffectiveTableDto;
  editing: boolean;
  status: PosTableVisualStatus;
  isSelected: boolean;
  isLoading: boolean;
  onSelect: (tableNumber: number) => void;
  onDragEnd: (id: string, translationX: number, translationY: number) => void;
  onResizeEnd: (id: string, translationX: number, translationY: number) => void;
}) {
  const theme = useSoftTheme();
  const styles = useMemo(() => createTableSelectorStyles(theme), [theme]);
  const move = useMemo(
    () =>
      Gesture.Pan()
        .runOnJS(true)
        .enabled(editing)
        .onEnd((event) => {
          onDragEnd(table.id, event.translationX, event.translationY);
        }),
    [editing, onDragEnd, table.id]
  );
  const resize = useMemo(
    () =>
      Gesture.Pan()
        .runOnJS(true)
        .enabled(editing)
        .onEnd((event) => {
          onResizeEnd(table.id, event.translationX, event.translationY);
        }),
    [editing, onResizeEnd, table.id]
  );

  const frameStyle = [
    styles.canvasTile,
    !isSelected && {
      backgroundColor: POS_TABLE_STATUS_BACKGROUNDS[status],
      borderColor: POS_TABLE_STATUS_COLORS[status],
      borderWidth: status === 'empty' ? 1 : 2,
    },
    isSelected && styles.canvasTileSelected,
    isLoading && styles.canvasTileLoading,
    { left: table.x, top: table.y, width: table.width, height: table.height },
  ];

  const body = (
    <>
      <Ionicons
        name={
          status === 'occupied'
            ? 'people'
            : status === 'reserved'
              ? 'calendar'
              : status === 'cleaning'
                ? 'brush'
                : 'checkmark-circle'
        }
        size={16}
        color={isSelected ? theme.accentDark : POS_TABLE_STATUS_COLORS[status]}
      />
      <Text style={styles.canvasNumber}>{table.number}</Text>
      <Text style={styles.canvasName} numberOfLines={2}>
        {tableDisplayName(table)}
      </Text>
    </>
  );

  if (!editing) {
    return (
      <Pressable
        testID={`pos-table-canvas-tile-${table.number}`}
        style={frameStyle}
        onPress={() => {
          onSelect(table.number);
        }}
        accessibilityRole="button">
        {body}
      </Pressable>
    );
  }

  return (
    <GestureDetector gesture={move}>
      <View testID={`pos-table-canvas-tile-${table.number}`} style={frameStyle}>
        {body}
        <GestureDetector gesture={resize}>
          <View
            testID={`pos-table-resize-${table.number}`}
            style={styles.resizeHandle}
            accessibilityRole="adjustable"
          />
        </GestureDetector>
      </View>
    </GestureDetector>
  );
}

interface TableSelectorProps {
  selectedTable: number;
  onTableSelect: (tableNumber: number) => void;
  tableCarts: Map<number, any>;
  recoveryData: any;
  tableSelectionLoading: number | null;
  onClearAllTables: () => void;
  /** scroll: phone strip. wrap: tiles flow in the desktop order column (≤10). */
  layout?: 'scroll' | 'wrap';
  /** Wide cash register: fill the catalog table band and scroll the floor inside it. */
  fill?: boolean;
  onMergeTables?: () => void;
  onMoveTable?: () => void;
}

export const TableSelector: React.FC<TableSelectorProps> = ({
  selectedTable,
  onTableSelect,
  tableCarts,
  recoveryData,
  tableSelectionLoading,
  onClearAllTables,
  layout = 'scroll',
  fill = false,
  onMergeTables,
  onMoveTable,
}) => {
  const { t } = useTranslation(['checkout', 'tables']);
  const theme = useSoftTheme();
  const styles = useMemo(() => createTableSelectorStyles(theme), [theme]);
  const tableOpsEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_TABLE_OPS);
  const { user } = useAuth();
  const windowWidth = usePosWindowWidth();
  const { posFeatures, profileId, posLayout, posChrome } = useVerticalFeatures();
  const insets = useSafeAreaInsets();
  const [effective, setEffective] = useState<EffectiveTableDto[] | null>(null);
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState<EffectiveTableDto[]>([]);
  const [layoutStatus, setLayoutStatus] = useState<string | null>(null);
  const [layoutReload, setLayoutReload] = useState(0);
  const chromeNumbers = tableNumbers(posChrome.tableCount);
  const isTablet = windowWidth >= Breakpoints.lg;
  const apiTables = effective ?? [];
  const useCanvas = apiTables.length > 0 && isTablet;
  const usePhoneApiGrid = apiTables.length > 0 && !isTablet;
  const numbers = usePhoneApiGrid
    ? [...apiTables].sort((left, right) => left.number - right.number).map((table) => table.number)
    : chromeNumbers;
  const apiByNumber = useMemo(() => {
    const map = new Map<number, EffectiveTableDto>();
    for (const table of effective ?? []) map.set(table.number, table);
    return map;
  }, [effective]);
  const canManageLayout = hasPermission(user, 'table.manage');
  const showLayoutActions = useCanvas && canManageLayout;
  const canvasTables = editing ? draft : apiTables;
  const useWrap = layout === 'wrap' && numbers.length <= TABLE_WRAP_LIMIT;
  const useStrip = layout === 'wrap' && numbers.length > TABLE_WRAP_LIMIT;
  const showRange = useStrip || (layout === 'scroll' && numbers.length > TABLE_WRAP_LIMIT);
  const showPhoneScrollCue = layout === 'scroll' && numbers.length > TABLE_WRAP_LIMIT;
  const [scrollX, setScrollX] = useState(0);
  const [viewportWidth, setViewportWidth] = useState(0);
  const [contentWidth, setContentWidth] = useState(0);

  const tablesEnabled =
    posFeatures.tables === true ||
    profileId === 'gastronomy-tables' ||
    posLayout === 'tables';

  const handleTablePress = (tableNumber: number) => {
    if (selectedTable === tableNumber) return;
    Vibration.vibrate(30);
    onTableSelect(tableNumber);
  };

  const getTableItemCount = (tableNumber: number): number => {
    const tableCart = tableCarts.get(tableNumber);
    if (tableCart !== undefined) {
      return tableCart.totalItems ?? 0;
    }
    const recoveryOrder = recoveryData?.tableOrders?.find(
      (order: any) => order.tableNumber === tableNumber
    );
    return recoveryOrder?.itemCount ?? 0;
  };

  const getTableStatus = (tableNumber: number): PosTableVisualStatus => {
    const tableCart = tableCarts.get(tableNumber);
    const recoveryOrder = recoveryData?.tableOrders?.find(
      (order: { tableNumber?: number }) => order.tableNumber === tableNumber
    );
    return resolvePosTableStatus({
      itemCount: getTableItemCount(tableNumber),
      customerName: recoveryOrder?.customerName ?? tableCart?.customerName,
      orderStatus: recoveryOrder?.status ?? tableCart?.status,
    });
  };

  const range = useMemo(
    () => visibleStripTableRange(scrollX, viewportWidth, numbers.length),
    [numbers.length, scrollX, viewportWidth]
  );

  const onStripScroll = useCallback((event: NativeSyntheticEvent<NativeScrollEvent>) => {
    setScrollX(event.nativeEvent.contentOffset.x);
    const nextContent = Math.round(event.nativeEvent.contentSize.width);
    if (nextContent > 0) {
      setContentWidth((prev) => (prev === nextContent ? prev : nextContent));
    }
  }, []);

  const onStripLayout = useCallback((event: LayoutChangeEvent) => {
    const next = Math.round(event.nativeEvent.layout.width);
    setViewportWidth((prev) => (prev === next ? prev : next));
  }, []);

  const onScrollContentSizeChange = useCallback((width: number) => {
    const next = Math.round(width);
    setContentWidth((prev) => (prev === next ? prev : next));
  }, []);

  const showScrollCue = showPhoneScrollCue && canScrollTablesFurther(scrollX, viewportWidth, contentWidth);

  useEffect(() => {
    if (!tablesEnabled) return undefined;
    let cancelled = false;
    void getEffectiveTables()
      .then((rows) => {
        if (cancelled) return;
        setEffective(rows.length > 0 ? rows : null);
        setDraft(rows);
      })
      .catch(() => {
        if (!cancelled) setEffective(null);
      });
    return () => {
      cancelled = true;
    };
  }, [layoutReload, tablesEnabled]);

  const onDragEnd = useCallback((id: string, translationX: number, translationY: number) => {
    setDraft((prev) =>
      prev.map((row) =>
        row.id === id ? { ...row, ...applyTableDrag(row.x, row.y, translationX, translationY) } : row
      )
    );
  }, []);

  const onResizeEnd = useCallback((id: string, translationX: number, translationY: number) => {
    setDraft((prev) =>
      prev.map((row) =>
        row.id === id
          ? { ...row, ...applyTableResize(row.width, row.height, translationX, translationY) }
          : row
      )
    );
  }, []);

  const beginEdit = () => {
    setDraft(apiTables.map((row) => ({ ...row })));
    setLayoutStatus(null);
    setEditing(true);
  };

  const cancelEdit = () => {
    setEditing(false);
    setDraft(apiTables.map((row) => ({ ...row })));
    setLayoutStatus(null);
  };

  const saveEdit = () => {
    void saveUserLayout(toUserLayoutSaveItems(draft))
      .then(async (saved) => {
        const next = saved.length > 0 ? saved : await getEffectiveTables();
        setEffective(next.length > 0 ? next : null);
        setDraft(next);
        setEditing(false);
        setLayoutStatus(t('checkout:posFlow.tableSelector.layoutSaved'));
      })
      .catch((error: unknown) => {
        setLayoutStatus(
          layoutWriteErrorMessage(error) ?? t('checkout:posFlow.tableSelector.layoutSaveError')
        );
      });
  };

  const resetEdit = () => {
    void resetUserLayout()
      .then(() => getEffectiveTables())
      .then((next) => {
        setEffective(next.length > 0 ? next : null);
        setDraft(next);
        setEditing(false);
        setLayoutStatus(t('checkout:posFlow.tableSelector.layoutReset'));
      })
      .catch((error: unknown) => {
        setLayoutStatus(
          layoutWriteErrorMessage(error) ?? t('checkout:posFlow.tableSelector.layoutSaveError')
        );
      });
  };

  if (!tablesEnabled) return null;

  const stripContentWidth =
    Math.ceil((numbers.length + 1) / TABLE_STRIP_ROWS) *
    (TABLE_STRIP_TILE_WIDTH + TABLE_STRIP_TILE_GAP);
  const canvasWidth =
    Math.max(320, ...canvasTables.map((table) => table.x + table.width)) + SoftSpacing.md;
  const canvasHeight =
    Math.max(160, ...canvasTables.map((table) => table.y + table.height)) + SoftSpacing.md;

  const tableTiles = (compact: boolean, dense: boolean) => (
    <>
      {numbers.map((tableNumber) => {
        const itemCount = getTableItemCount(tableNumber);
        const isSelected = selectedTable === tableNumber;
        const isLoading = tableSelectionLoading === tableNumber;
        const label = apiByNumber.get(tableNumber)?.name ?? tableLabel(tableNumber, posChrome.tableNames);

        return (
          <TableSelectorTile
            key={tableNumber}
            tableNumber={tableNumber}
            label={label}
            itemCount={itemCount}
            status={getTableStatus(tableNumber)}
            isSelected={isSelected}
            isLoading={isLoading}
            compact={compact}
            dense={dense}
            onPress={() => {
              handleTablePress(tableNumber);
            }}
          />
        );
      })}

      <Pressable
        style={({ pressed }) => [
          styles.clearAllButton,
          (compact || dense) && styles.clearAllButtonWrap,
          dense && styles.clearAllButtonDense,
          webTablePressableOutlineOff,
          pressed && styles.clearAllButtonPressed,
        ]}
        onPress={onClearAllTables}
        hitSlop={{ top: 12, bottom: 12, left: 12, right: 12 }}
        accessibilityLabel={t('checkout:posFlow.tableSelector.a11yClearAll')}
        accessibilityRole="button">
        <Text style={[styles.clearAllEmoji, dense && styles.clearAllEmojiDense]}>🧹</Text>
        <Text style={styles.clearAllText} numberOfLines={1}>
          {t('checkout:posFlow.tableSelector.clearAll')}
        </Text>
      </Pressable>
    </>
  );

  return (
    <View
      style={[
        styles.tableSection,
        (useWrap || useStrip) && styles.tableSectionCompact,
        fill && styles.tableSectionFill,
      ]}
      pointerEvents="box-none"
      accessibilityRole="none"
      collapsable={false}
      testID="pos-table-selector">
      <View style={styles.sectionTitleRow}>
        <Text style={styles.stepLabel}>1</Text>
        <Text style={styles.sectionTitle} accessibilityRole="header">
          {t('checkout:posFlow.section.table')}
        </Text>
        {showRange && !useCanvas && !usePhoneApiGrid && range.start > 0 ? (
          <Text
            style={styles.rangeLabel}
            testID="pos-table-range"
            accessibilityLabel={t('checkout:posFlow.tableSelector.rangeA11y', {
              start: range.start,
              end: range.end,
              total: numbers.length,
            })}>
            {t('checkout:posFlow.tableSelector.rangeLabel', {
              start: range.start,
              end: range.end,
              total: numbers.length,
            })}
          </Text>
        ) : null}
      </View>
      {showLayoutActions ? (
        <View style={styles.layoutActions}>
          {editing ? (
            <>
              <Pressable
                testID="pos-table-layout-save"
                style={styles.layoutButton}
                onPress={saveEdit}
                accessibilityRole="button">
                <Text style={styles.layoutButtonText}>{t('checkout:posFlow.tableSelector.saveLayout')}</Text>
              </Pressable>
              <Pressable
                testID="pos-table-layout-reset"
                style={styles.layoutButton}
                onPress={resetEdit}
                accessibilityRole="button">
                <Text style={styles.layoutButtonText}>{t('checkout:posFlow.tableSelector.resetLayout')}</Text>
              </Pressable>
              <Pressable
                testID="pos-table-layout-cancel"
                style={styles.layoutButton}
                onPress={cancelEdit}
                accessibilityRole="button">
                <Text style={styles.layoutButtonText}>{t('checkout:posFlow.tableSelector.cancelLayout')}</Text>
              </Pressable>
            </>
          ) : (
            <Pressable
              testID="pos-table-layout-edit"
              style={styles.layoutButton}
              onPress={beginEdit}
              accessibilityRole="button">
              <Text style={styles.layoutButtonText}>{t('checkout:posFlow.tableSelector.editLayout')}</Text>
            </Pressable>
          )}
          <Pressable
            style={styles.layoutButton}
            onPress={onClearAllTables}
            accessibilityRole="button"
            accessibilityLabel={t('checkout:posFlow.tableSelector.a11yClearAll')}>
            <Text style={styles.layoutButtonText}>{t('checkout:posFlow.tableSelector.clearAll')}</Text>
          </Pressable>
        </View>
      ) : null}
      {layoutStatus ? (
        <Text testID="pos-table-layout-status" style={styles.layoutStatus}>
          {layoutStatus}
        </Text>
      ) : null}
      {tableOpsEnabled && (onMergeTables || onMoveTable) ? (
        <View style={styles.tableOpsActions} testID="pos-table-ops">
          {onMergeTables ? (
            <Pressable
              testID="pos-table-merge"
              style={styles.layoutButton}
              onPress={onMergeTables}
              accessibilityRole="button"
              accessibilityLabel={t('tables:billSplitMerge.mergeAction')}>
              <Text style={styles.layoutButtonText}>{t('tables:billSplitMerge.mergeAction')}</Text>
            </Pressable>
          ) : null}
          {onMoveTable ? (
            <Pressable
              testID="pos-table-move"
              style={styles.layoutButton}
              onPress={onMoveTable}
              accessibilityRole="button"
              accessibilityLabel={t('tables:billSplitMerge.moveAction')}>
              <Text style={styles.layoutButtonText}>{t('tables:billSplitMerge.moveAction')}</Text>
            </Pressable>
          ) : null}
        </View>
      ) : null}
      <TableStatusLegend />
      {useCanvas ? (
        <ScrollView
          testID="pos-table-canvas"
          nestedScrollEnabled
          style={[styles.canvasScroll, fill && styles.canvasScrollFill]}>
          <ScrollView horizontal nestedScrollEnabled>
            <View testID="pos-table-canvas-board" style={{ width: canvasWidth, height: canvasHeight }}>
              {canvasTables.map((table) => (
                <CanvasTableTile
                  key={table.id}
                  table={table}
                  editing={editing}
                  status={getTableStatus(table.number)}
                  isSelected={selectedTable === table.number}
                  isLoading={tableSelectionLoading === table.number}
                  onSelect={handleTablePress}
                  onDragEnd={onDragEnd}
                  onResizeEnd={onResizeEnd}
                />
              ))}
            </View>
          </ScrollView>
        </ScrollView>
      ) : usePhoneApiGrid ? (
        <View style={styles.tableWrap} testID="pos-table-phone-grid">
          {tableTiles(true, false)}
        </View>
      ) : useWrap ? (
        <View style={styles.tableWrap} testID="pos-table-wrap">
          {tableTiles(true, false)}
        </View>
      ) : useStrip ? (
        <ScrollView
          horizontal
          nestedScrollEnabled
          showsHorizontalScrollIndicator
          testID="pos-table-strip"
          style={styles.tableStrip}
          onScroll={onStripScroll}
          scrollEventThrottle={16}
          onLayout={onStripLayout}
          contentContainerStyle={[
            styles.tableStripContent,
            {
              width: stripContentWidth,
              paddingRight: Math.max(SoftSpacing.lg, insets.right),
            },
          ]}>
          {tableTiles(true, true)}
        </ScrollView>
      ) : (
        <View style={styles.tableScrollWrap}>
          <ScrollView
            horizontal
            nestedScrollEnabled
            showsHorizontalScrollIndicator={false}
            testID="pos-table-scroll"
            style={styles.tableScroll}
            onScroll={showRange || showPhoneScrollCue ? onStripScroll : undefined}
            scrollEventThrottle={showRange || showPhoneScrollCue ? 16 : undefined}
            onLayout={showRange || showPhoneScrollCue ? onStripLayout : undefined}
            onContentSizeChange={
              showPhoneScrollCue ? (width) => onScrollContentSizeChange(width) : undefined
            }
            contentContainerStyle={[
              styles.tableScrollContent,
              { paddingRight: Math.max(SoftSpacing.lg, insets.right) },
            ]}>
            {tableTiles(false, false)}
          </ScrollView>
          {showScrollCue ? (
            <View
              pointerEvents="none"
              testID="pos-table-scroll-cue"
              style={styles.scrollCue}
              accessibilityElementsHidden>
              <View style={styles.scrollCueFade} />
              <Ionicons name="chevron-forward" size={18} color={theme.textSecondary} />
            </View>
          ) : null}
        </View>
      )}
    </View>
  );
};

function createTableSelectorStyles(theme: SoftPalette) {
  return StyleSheet.create({
  tableSection: {
    backgroundColor: theme.bgCard,
    paddingVertical: SoftSpacing.md,
    paddingHorizontal: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
    zIndex: 1,
    elevation: 1,
  },
  tableSectionCompact: {
    paddingVertical: SoftSpacing.sm,
    marginBottom: 0,
  },
  tableSectionFill: {
    flex: 1,
    minHeight: 0,
    marginBottom: 0,
  },
  sectionTitleRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    gap: SoftSpacing.xs,
    marginBottom: SoftSpacing.md,
  },
  stepLabel: {
    ...SoftTypography.caption,
    color: theme.textMuted,
    width: 14,
  },
  sectionTitle: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
    flex: 1,
  },
  rangeLabel: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    fontWeight: '600',
  },
  tableScrollWrap: {
    position: 'relative',
  },
  tableScroll: {
    flexDirection: 'row',
    minHeight: 100,
  },
  tableScrollContent: {
    alignItems: 'flex-end',
    paddingBottom: 2,
    paddingRight: SoftSpacing.lg,
  },
  scrollCue: {
    position: 'absolute',
    right: 0,
    top: 0,
    bottom: 0,
    width: 28,
    alignItems: 'center',
    justifyContent: 'center',
  },
  scrollCueFade: {
    ...StyleSheet.absoluteFill,
    backgroundColor: theme.bgCard,
    opacity: 0.72,
  },
  tableStrip: {
    maxHeight: TABLE_STRIP_MAX_HEIGHT,
  },
  tableStripContent: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    alignContent: 'flex-start',
    height: TABLE_STRIP_MAX_HEIGHT,
    gap: TABLE_STRIP_TILE_GAP,
  },
  tableWrap: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    alignItems: 'flex-end',
    gap: SoftSpacing.sm,
  },
  clearAllButton: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    marginLeft: SoftSpacing.md,
    borderRadius: SoftRadius.lg,
    backgroundColor: theme.errorBg,
    borderWidth: 1,
    borderColor: theme.error,
    alignItems: 'center',
    justifyContent: 'center',
    minHeight: 92,
    minWidth: 72,
    ...SoftShadows.sm,
  },
  clearAllButtonWrap: {
    marginLeft: 0,
    minHeight: 56,
    minWidth: 80,
    paddingHorizontal: SoftSpacing.xs,
  },
  clearAllButtonDense: {
    width: TABLE_STRIP_TILE_WIDTH,
    minHeight: 44,
    minWidth: TABLE_STRIP_TILE_WIDTH,
    paddingVertical: 2,
  },
  clearAllButtonPressed: SoftState.pressed,
  clearAllEmoji: {
    fontSize: 20,
    marginBottom: SoftSpacing.xs,
  },
  clearAllEmojiDense: {
    fontSize: 14,
    marginBottom: 0,
  },
  clearAllText: {
    ...SoftTypography.caption,
    fontWeight: '600',
    color: theme.error,
    textAlign: 'center',
  },
  layoutActions: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.xs,
    marginBottom: SoftSpacing.sm,
  },
  tableOpsActions: {
    flexDirection: 'row',
    flexWrap: 'wrap',
    gap: SoftSpacing.xs,
    marginBottom: SoftSpacing.sm,
  },
  layoutButton: {
    minHeight: 44,
    minWidth: 44,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: SoftSpacing.xs,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
    backgroundColor: theme.bgPrimary,
    alignItems: 'center',
    justifyContent: 'center',
  },
  layoutButtonText: {
    ...SoftTypography.caption,
    fontWeight: '600',
    color: theme.textPrimary,
  },
  layoutStatus: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    marginBottom: SoftSpacing.sm,
  },
  canvasScroll: {
    maxHeight: 480,
  },
  canvasScrollFill: {
    flex: 1,
    minHeight: 160,
    maxHeight: undefined,
  },
  canvasTile: {
    position: 'absolute',
    borderRadius: SoftRadius.lg,
    borderWidth: 1,
    borderColor: theme.border,
    backgroundColor: theme.bgCard,
    alignItems: 'center',
    justifyContent: 'center',
    padding: SoftSpacing.xs,
    ...SoftShadows.sm,
  },
  canvasTileSelected: {
    backgroundColor: theme.accentLight,
    borderWidth: 3,
    borderColor: theme.accentDark,
  },
  canvasTileLoading: {
    opacity: 0.82,
  },
  canvasNumber: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
  },
  canvasName: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
    textAlign: 'center',
  },
  resizeHandle: {
    position: 'absolute',
    right: 0,
    bottom: 0,
    width: 28,
    height: 28,
    borderTopLeftRadius: SoftRadius.sm,
    backgroundColor: theme.accentDark,
  },
});
}
