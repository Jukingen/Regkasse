import { useRouter } from 'expo-router';
import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Modal,
  NativeScrollEvent,
  NativeSyntheticEvent,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  View,
  useWindowDimensions,
  type ScrollViewInstance } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { IfVerticalFeature } from '../../components/IfVerticalFeature';
import { SoftRadius, SoftSpacing, type SoftPalette } from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import { useAuth } from '../../contexts/AuthContext';
import { useCart } from '../../contexts/CartContext';
import { useKitchenHub } from '../../hooks/useKitchenHub';
import {
  cancelKitchenOrder,
  getKitchenDisplaySettings,
  listKitchenOrders,
  updateKitchenOrderItemStatus,
  updateKitchenOrderStatus,
  type KitchenOrder,
  type KitchenOrderStatus } from '../../services/api/kitchenOrderService';
import { beginKitchenBill } from '../../services/kitchenBillHandoff';
import {
  applyKitchenOrderEvent,
  formatKitchenOrderAge,
  KDS_AUTO_CLEAR_MINUTES,
  kitchenTableNumber,
  nextKitchenItemStatus,
  ordersInColumn,
  previousKitchenItemStatus,
  resolveKitchenAutoClearMinutes,
  retainKitchenOrderForDisplay,
  shouldShowKitchenBill } from '../../services/kitchenDisplayModel';
import { syncKitchenPendingFromOrders } from '../../services/kitchenPendingStore';
import { hasPermission, resolvePosPermissions } from '../../utils/posPermissions';
import { notifyMessage, useNotify } from '../../contexts/NotificationContext';

const COLUMNS: KitchenOrderStatus[] = ['Pending', 'InPreparation', 'Ready', 'Served'];
const COLUMN_MIN_WIDTH = 260;
const COLUMN_GAP = SoftSpacing.sm;
const ARROW_SIZE = 44;

function useKitchenChrome() {
  const theme = useSoftTheme();
  const styles = useMemo(() => createKitchenDisplayStyles(theme), [theme]);
  return { theme, styles };
}

export default function KitchenDisplayScreen() {
  const { theme, styles } = useKitchenChrome();
  const notify = useNotify();
  const { t } = useTranslation('verticalProfiles');
  const router = useRouter();
  const { user } = useAuth();
  const canUpdate = hasPermission(user, 'kitchen.update');
  const canServe = hasPermission(user, 'kitchen.serve');
  const canRecall = canUpdate && isKitchenRecallRole(user);
  const canBill = resolvePosPermissions(user).canMakePayment;
  const canCancel =
    hasPermission(user, 'payment.cancel') || hasPermission(user, 'order.cancel');
  const { clearCart } = useCart();
  const [orders, setOrders] = useState<KitchenOrder[]>([]);
  const [loadFailed, setLoadFailed] = useState(false);
  const [autoClearMinutes, setAutoClearMinutes] = useState(KDS_AUTO_CLEAR_MINUTES);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const columnsScrollRef = useRef<ScrollViewInstance>(null);
  const [boardWidth, setBoardWidth] = useState(0);
  const [scrollX, setScrollX] = useState(0);
  const { width: windowWidth } = useWindowDimensions();

  const applyOrder = useCallback((order: KitchenOrder) => {
    setOrders((current) =>
      applyKitchenOrderEvent(current, order, canBill, Date.now(), autoClearMinutes)
    );
  }, [autoClearMinutes, canBill]);

  const connectionState = useKitchenHub({
    onCreated: applyOrder,
    onUpdated: applyOrder });

  const reload = useCallback(async () => {
    const rows = await listKitchenOrders();
    const active = rows.filter((row) =>
      retainKitchenOrderForDisplay(row, canBill, Date.now(), autoClearMinutes)
    );
    setOrders(active);
    setLoadFailed(false);
    syncKitchenPendingFromOrders(active);
  }, [autoClearMinutes, canBill]);

  useEffect(() => {
    let cancelled = false;
    void getKitchenDisplaySettings()
      .then((settings) => {
        if (!cancelled) {
          setAutoClearMinutes(resolveKitchenAutoClearMinutes(settings.autoClearMinutes));
        }
      })
      .catch(() => {
        if (!cancelled) setAutoClearMinutes(KDS_AUTO_CLEAR_MINUTES);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  useEffect(() => {
    void reload().catch(() => {
      setLoadFailed(true);
    });
  }, [reload]);

  const selected = useMemo(
    () => orders.find((row) => row.id === selectedId) ?? null,
    [orders, selectedId]
  );

  const setOrderStatus = useCallback(
    async (id: string, status: KitchenOrderStatus) => {
      setBusyId(id);
      try {
        const updated = await updateKitchenOrderStatus(id, status);
        applyOrder(updated);
      } finally {
        setBusyId(null);
      }
    },
    [applyOrder]
  );

  const setItemStatus = useCallback(
    async (orderId: string, itemId: string, status: KitchenOrder['items'][number]['status']) => {
      setBusyId(`${orderId}:${itemId}`);
      try {
        const updated = await updateKitchenOrderItemStatus(orderId, itemId, status);
        applyOrder(updated);
      } finally {
        setBusyId(null);
      }
    },
    [applyOrder]
  );

  const toggleItem = useCallback(
    async (order: KitchenOrder, itemId: string, currentStatus: KitchenOrder['items'][number]['status']) => {
      const next = nextKitchenItemStatus(currentStatus);
      if (!next || !canUpdate) return;
      setBusyId(`${order.id}:${itemId}`);
      try {
        const updated = await updateKitchenOrderItemStatus(order.id, itemId, next);
        applyOrder(updated);
      } finally {
        setBusyId(null);
      }
    },
    [applyOrder, canUpdate]
  );

  const markColumnReady = useCallback(
    async (status: KitchenOrderStatus) => {
      const rows = ordersInColumn(orders, status);
      for (const row of rows) {
        for (const item of row.items) {
          if (item.status === 'Ready' || item.status === 'Served') continue;
          setBusyId(`${row.id}:${item.id}`);
          try {
            const updated = await updateKitchenOrderItemStatus(row.id, item.id, 'Ready');
            applyOrder(updated);
          } finally {
            setBusyId(null);
          }
        }
      }
    },
    [applyOrder, orders]
  );

  const cancelOrder = useCallback(
    (order: KitchenOrder) => {
      if (!canCancel || order.status === 'Served') return;
      void (async () => {
        setBusyId(order.id);
        try {
          const updated = await cancelKitchenOrder(order.id);
          const tableNumber = kitchenTableNumber(order);
          if (tableNumber != null) {
            await clearCart(tableNumber);
          }
          applyOrder(updated);
          setSelectedId((current) => (current === order.id ? null : current));
        } catch (error) {
          console.error('Kitchen order cancel failed', error);
          const status =
            error && typeof error === 'object' && 'status' in error
              ? (error as { status?: number }).status
              : undefined;
          notify.error(status === 403
              ? t('screens.kitchen.cancelForbidden')
              : t('screens.kitchen.cancelFailed'));
        } finally {
          setBusyId(null);
        }
      })();
    },
    [applyOrder, canCancel, clearCart, t]
  );

  const settleBill = useCallback(
    (order: KitchenOrder) => {
      const tableNumber = kitchenTableNumber(order);
      if (tableNumber == null || !shouldShowKitchenBill(user, order)) return;
      beginKitchenBill(tableNumber);
      setSelectedId(null);
      router.push('/(tabs)/cash-register');
    },
    [router, user]
  );

  const visibleColumns = canBill ? COLUMNS : COLUMNS.filter((status) => status !== 'Served');
  const columnCount = visibleColumns.length;
  const usableWidth = boardWidth || windowWidth;
  const columnWidth = Math.max(
    COLUMN_MIN_WIDTH,
    (usableWidth - SoftSpacing.md * 2 - COLUMN_GAP * Math.max(columnCount - 1, 0)) /
      Math.max(columnCount, 1)
  );
  const snapInterval = columnWidth + COLUMN_GAP;
  const activeColumnIndex = Math.min(
    Math.max(columnCount - 1, 0),
    Math.max(0, Math.round(scrollX / Math.max(snapInterval, 1)))
  );

  const scrollToColumn = useCallback(
    (index: number) => {
      const next = Math.min(Math.max(columnCount - 1, 0), Math.max(0, index));
      const x = next * snapInterval;
      columnsScrollRef.current?.scrollTo({ x, animated: true });
      setScrollX(x);
    },
    [columnCount, snapInterval]
  );

  const onColumnsScroll = useCallback((event: NativeSyntheticEvent<NativeScrollEvent>) => {
    setScrollX(event.nativeEvent.contentOffset.x);
  }, []);

  const connectionColor =
    connectionState === 'connected'
      ? theme.successText
      : connectionState === 'reconnecting'
        ? theme.warningText
        : theme.errorText;
  const connectionLabel =
    connectionState === 'connected'
      ? t('screens.kitchen.connectionConnected')
      : connectionState === 'reconnecting'
        ? t('screens.kitchen.connectionReconnecting')
        : t('screens.kitchen.connectionDisconnected');

  return (
    <IfVerticalFeature
      feature="kitchenDisplay"
      fallback={
        <SafeAreaView style={styles.container}>
          <Text style={styles.empty}>{t('screens.unavailable')}</Text>
        </SafeAreaView>
      }
    >
      <SafeAreaView style={styles.container} testID="kds-screen">
        <View style={styles.header}>
          <View style={styles.headerText}>
            <Text style={styles.title}>{t('screens.kitchen.title')}</Text>
            <Text style={styles.subtitle}>{t('screens.kitchen.subtitle')}</Text>
            <Text style={styles.subtitle}>
              {t('screens.kitchen.autoClearHint', { minutes: autoClearMinutes })}
            </Text>
            {loadFailed ? (
              <Text style={styles.subtitle} testID="kds-offline-unavailable">
                {t('screens.kitchen.offlineUnavailable')}
              </Text>
            ) : null}
          </View>
          <View
            testID="kds-connection"
            accessibilityRole="text"
            accessibilityLabel={connectionLabel}
            style={[styles.connectionBadge, { backgroundColor: connectionColor }]}
          />
        </View>

        <View style={styles.columnNav} testID="kds-column-nav">
          <Pressable
            testID="kds-scroll-prev"
            style={[styles.arrowButton, activeColumnIndex === 0 && styles.arrowButtonDisabled]}
            disabled={activeColumnIndex === 0}
            onPress={() => scrollToColumn(activeColumnIndex - 1)}
            accessibilityRole="button"
            accessibilityLabel={t('screens.kitchen.previousColumn')}
            accessibilityHint={t('screens.kitchen.previousColumn')}>
            <Text style={styles.arrowButtonText}>‹</Text>
          </Pressable>
          <Text style={styles.scrollHint} testID="kds-scroll-hint">
            {t('screens.kitchen.scrollHint')}
          </Text>
          <Pressable
            testID="kds-scroll-next"
            style={[
              styles.arrowButton,
              activeColumnIndex >= columnCount - 1 && styles.arrowButtonDisabled,
            ]}
            disabled={activeColumnIndex >= columnCount - 1}
            onPress={() => scrollToColumn(activeColumnIndex + 1)}
            accessibilityRole="button"
            accessibilityLabel={t('screens.kitchen.nextColumn')}
            accessibilityHint={t('screens.kitchen.nextColumn')}>
            <Text style={styles.arrowButtonText}>›</Text>
          </Pressable>
        </View>

        <ScrollView
          ref={columnsScrollRef}
          horizontal
          testID="kds-columns"
          style={styles.columnsScroll}
          contentContainerStyle={styles.columns}
          showsHorizontalScrollIndicator
          snapToInterval={snapInterval}
          decelerationRate="fast"
          onLayout={(event) => setBoardWidth(event.nativeEvent.layout.width)}
          onScroll={onColumnsScroll}
          scrollEventThrottle={16}>
          {visibleColumns.map((status, index) => {
            const rows = ordersInColumn(orders, status);
            const active = index === activeColumnIndex;
            return (
              <View
                key={status}
                style={[
                  styles.column,
                  { width: columnWidth },
                  active && styles.columnActive,
                  index < columnCount - 1 && styles.columnDivider,
                ]}
                testID={`kds-column-${status}`}
                accessibilityLabel={columnTitle(t, status)}>
                <View style={styles.columnHeader}>
                  <View
                    testID={`kds-column-dot-${status}`}
                    style={[styles.statusDot, { backgroundColor: columnStatusColor(status, theme) }]}
                  />
                  <Text style={styles.columnTitle}>
                    {columnTitle(t, status)} ({rows.length})
                  </Text>
                </View>
                {canUpdate && status === 'InPreparation' ? (
                  <Pressable
                    style={styles.bulkButton}
                    disabled={rows.length === 0 || busyId !== null}
                    onPress={() => void markColumnReady(status)}
                    accessibilityRole="button"
                    accessibilityLabel={t('screens.kitchen.markAllReady')}>
                    <Text style={styles.bulkButtonText}>{t('screens.kitchen.markAllReady')}</Text>
                  </Pressable>
                ) : null}
                <ScrollView contentContainerStyle={styles.columnBody}>
                  {rows.length === 0 ? (
                    <Text style={styles.columnEmpty}>{t('screens.kitchen.empty')}</Text>
                  ) : (
                    rows.map((order) => (
                      <KitchenOrderCard
                        key={order.id}
                        column={status}
                        order={order}
                        canUpdate={canUpdate}
                        canServe={canServe}
                        canRecall={canRecall}
                        canCancel={canCancel && order.status !== 'Served'}
                        busy={busyId !== null}
                        onOpen={() => setSelectedId(order.id)}
                        onToggleItem={(itemId, itemStatus) =>
                          void toggleItem(order, itemId, itemStatus)
                        }
                        onSetItemStatus={(itemId, itemStatus) =>
                          void setItemStatus(order.id, itemId, itemStatus)
                        }
                        onBill={
                          shouldShowKitchenBill(user, order)
                            ? () => settleBill(order)
                            : undefined
                        }
                        onCancel={
                          canCancel && order.status !== 'Served'
                            ? () => cancelOrder(order)
                            : undefined
                        }
                        t={t}
                      />
                    ))
                  )}
                </ScrollView>
              </View>
            );
          })}
        </ScrollView>

        <Modal
          visible={selected !== null}
          transparent
          animationType="fade"
          onRequestClose={() => setSelectedId(null)}>
          <View style={styles.modalBackdrop}>
            <Pressable
              style={styles.modalDismiss}
              onPress={() => setSelectedId(null)}
              accessibilityRole="button"
              accessibilityLabel={t('screens.kitchen.close')}
            />
            <View style={styles.modalCard}>
              {selected ? (
                <>
                  <Text style={styles.modalTitle}>{tableLabel(t, selected)}</Text>
                  <OrderAge createdAtUtc={selected.createdAtUtc} t={t} />
                  {selected.notes ? (
                    <Text style={styles.notes}>{selected.notes}</Text>
                  ) : null}
                  {selected.items.map((item) => (
                    <View key={item.id} style={styles.itemRow}>
                      <Pressable
                        testID={`kds-item-${item.id}`}
                        disabled={!canUpdate || !nextKitchenItemStatus(item.status)}
                        onPress={() => void toggleItem(selected, item.id, item.status)}
                        accessibilityRole="button"
                        accessibilityLabel={`${item.quantity} × ${item.productName}`}>
                        <Text style={styles.item}>
                          {item.quantity} × {item.productName}
                        </Text>
                        <StatusBadge status={item.status} t={t} />
                        {item.notes ? <Text style={styles.itemNotes}>{item.notes}</Text> : null}
                      </Pressable>
                      <KitchenItemActions
                        itemId={item.id}
                        status={item.status}
                        canServe={canServe}
                        canRecall={canRecall}
                        disabled={busyId !== null}
                        onServe={() => void setItemStatus(selected.id, item.id, 'Served')}
                        onRecall={() => {
                          const previous = previousKitchenItemStatus(item.status);
                          if (previous) void setItemStatus(selected.id, item.id, previous);
                        }}
                        t={t}
                      />
                    </View>
                  ))}
                  {canUpdate || canServe ? (
                    <View style={styles.actions}>
                      {canUpdate && selected.status === 'Pending' ? (
                        <StatusButton
                          label={t('screens.kitchen.markPreparing')}
                          disabled={busyId === selected.id}
                          onPress={() => void setOrderStatus(selected.id, 'InPreparation')}
                        />
                      ) : null}
                      {canUpdate && selected.status === 'InPreparation' ? (
                        <StatusButton
                          label={t('screens.kitchen.markReady')}
                          disabled={busyId === selected.id}
                          onPress={() => void setOrderStatus(selected.id, 'Ready')}
                        />
                      ) : null}
                      {canServe && selected.status === 'Ready' ? (
                        <StatusButton
                          label={t('screens.kitchen.markServed')}
                          disabled={busyId === selected.id}
                          onPress={() => void setOrderStatus(selected.id, 'Served')}
                        />
                      ) : null}
                    </View>
                  ) : null}
                  {canCancel && selected.status !== 'Served' ? (
                    <Pressable
                      testID={`kds-cancel-modal-${selected.id}`}
                      style={styles.action}
                      disabled={busyId !== null}
                      onPress={() => cancelOrder(selected)}
                      accessibilityRole="button"
                      accessibilityLabel={t('screens.kitchen.cancel')}>
                      <Text style={styles.actionText}>{t('screens.kitchen.cancel')}</Text>
                    </Pressable>
                  ) : null}
                  {shouldShowKitchenBill(user, selected) ? (
                    <Pressable
                      testID={`kds-bill-modal-${selected.id}`}
                      style={styles.action}
                      onPress={() => settleBill(selected)}
                      accessibilityRole="button"
                      accessibilityLabel={t('screens.kitchen.bill')}>
                      <Text style={styles.actionText}>{t('screens.kitchen.bill')}</Text>
                    </Pressable>
                  ) : null}
                  <Pressable
                    style={styles.closeButton}
                    onPress={() => setSelectedId(null)}
                    accessibilityRole="button"
                    accessibilityLabel={t('screens.kitchen.close')}>
                    <Text style={styles.closeButtonText}>{t('screens.kitchen.close')}</Text>
                  </Pressable>
                </>
              ) : null}
            </View>
          </View>
        </Modal>
      </SafeAreaView>
    </IfVerticalFeature>
  );
}

function KitchenOrderCard({
  column,
  order,
  canUpdate,
  canServe,
  canRecall,
  canCancel,
  busy,
  onOpen,
  onToggleItem,
  onSetItemStatus,
  onBill,
  onCancel,
  t }: {
  column: KitchenOrderStatus;
  order: KitchenOrder;
  canUpdate: boolean;
  canServe: boolean;
  canRecall: boolean;
  canCancel: boolean;
  busy: boolean;
  onOpen: () => void;
  onToggleItem: (itemId: string, status: KitchenOrder['items'][number]['status']) => void;
  onSetItemStatus: (itemId: string, status: KitchenOrder['items'][number]['status']) => void;
  onBill?: () => void;
  onCancel?: () => void;
  t: (key: string, options?: Record<string, string>) => string;
}) {
  const { styles } = useKitchenChrome();
  return (
    <View testID={`kds-card-${column}-${order.id}`} style={styles.card}>
      <Pressable
        onPress={onOpen}
        accessibilityRole="button"
        accessibilityLabel={tableLabel(t, order)}>
        <Text style={styles.cardTitle}>{tableLabel(t, order)}</Text>
        <OrderAge
          createdAtUtc={order.createdAtUtc}
          t={t}
          testID={`kds-age-${column}-${order.id}`}
        />
        {order.notes ? <Text style={styles.notes}>{order.notes}</Text> : null}
      </Pressable>
      {order.items.map((item) => (
        <View key={item.id} style={styles.itemRow}>
          <Pressable
            testID={`kds-item-${item.id}`}
            disabled={!canUpdate || busy || !nextKitchenItemStatus(item.status)}
            onPress={() => onToggleItem(item.id, item.status)}
            accessibilityRole="button"
            accessibilityLabel={`${item.quantity} × ${item.productName}`}>
            <Text style={styles.item}>
              {item.quantity} × {item.productName}
            </Text>
            <StatusBadge status={item.status} t={t} testID={`kds-item-status-${item.id}`} />
            {item.notes ? <Text style={styles.itemNotes}>{item.notes}</Text> : null}
          </Pressable>
          <KitchenItemActions
            itemId={item.id}
            status={item.status}
            canServe={canServe}
            canRecall={canRecall}
            disabled={busy}
            onServe={() => onSetItemStatus(item.id, 'Served')}
            onRecall={() => {
              const previous = previousKitchenItemStatus(item.status);
              if (previous) onSetItemStatus(item.id, previous);
            }}
            t={t}
          />
        </View>
      ))}
      {onBill ? (
        <Pressable
          testID={`kds-bill-${order.id}`}
          style={styles.action}
          onPress={onBill}
          accessibilityRole="button"
          accessibilityLabel={t('screens.kitchen.bill')}>
          <Text style={styles.actionText}>{t('screens.kitchen.bill')}</Text>
        </Pressable>
      ) : null}
      {canCancel && onCancel ? (
        <Pressable
          testID={`kds-cancel-${order.id}`}
          style={styles.action}
          disabled={busy}
          onPress={onCancel}
          accessibilityRole="button"
          accessibilityLabel={t('screens.kitchen.cancel')}>
          <Text style={styles.actionText}>{t('screens.kitchen.cancel')}</Text>
        </Pressable>
      ) : null}
    </View>
  );
}

function OrderAge({
  createdAtUtc,
  t,
  testID = 'kds-age' }: {
  createdAtUtc: string;
  t: (key: string) => string;
  testID?: string;
}) {
  const { styles } = useKitchenChrome();
  const [nowMs, setNowMs] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNowMs(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);
  const age = formatKitchenOrderAge(createdAtUtc, nowMs);
  return (
    <Text
      testID={testID}
      style={[styles.age, age.overdue && styles.ageOverdue]}
      accessibilityLabel={age.overdue ? t('screens.kitchen.ageOverdue') : age.text}>
      {age.text}
    </Text>
  );
}

function KitchenItemActions({
  itemId,
  status,
  canServe,
  canRecall,
  disabled,
  onServe,
  onRecall,
  t }: {
  itemId: string;
  status: KitchenOrder['items'][number]['status'];
  canServe: boolean;
  canRecall: boolean;
  disabled: boolean;
  onServe: () => void;
  onRecall: () => void;
  t: (key: string) => string;
}) {
  const { styles } = useKitchenChrome();
  const showServe = canServe && status === 'Ready';
  const showRecall = canRecall && (status === 'Preparing' || status === 'Ready');
  if (!showServe && !showRecall) return null;
  return (
    <View style={styles.itemActions}>
      {showServe ? (
        <Pressable
          testID={`kds-serve-${itemId}`}
          style={styles.itemAction}
          disabled={disabled}
          onPress={onServe}
          accessibilityRole="button"
          accessibilityLabel={t('screens.kitchen.markServed')}>
          <Text style={styles.itemActionText}>{t('screens.kitchen.markServed')}</Text>
        </Pressable>
      ) : null}
      {showRecall ? (
        <Pressable
          testID={`kds-recall-${itemId}`}
          style={styles.itemAction}
          disabled={disabled}
          onPress={onRecall}
          accessibilityRole="button"
          accessibilityLabel={t('screens.kitchen.recall')}>
          <Text style={styles.itemActionText}>{t('screens.kitchen.recall')}</Text>
        </Pressable>
      ) : null}
    </View>
  );
}

function isKitchenRecallRole(user: { role?: string; roles?: string[] } | null | undefined): boolean {
  const roles = [user?.role, ...(user?.roles ?? [])];
  return roles.some((role) => role === 'Kitchen' || role === 'Manager');
}

function StatusButton({
  label,
  disabled,
  onPress }: {
  label: string;
  disabled: boolean;
  onPress: () => void;
}) {
  const { styles } = useKitchenChrome();
  return (
    <Pressable
      style={styles.action}
      disabled={disabled}
      onPress={onPress}
      accessibilityRole="button"
      accessibilityLabel={label}>
      <Text style={styles.actionText}>{label}</Text>
    </Pressable>
  );
}

function tableLabel(t: (key: string, options?: Record<string, string>) => string, order: KitchenOrder): string {
  const table = order.tableNumber?.trim();
  return table ? t('screens.kitchen.table', { table }) : t('screens.kitchen.takeAway');
}

function columnTitle(t: (key: string) => string, status: KitchenOrderStatus): string {
  if (status === 'InPreparation') return t('screens.kitchen.columnPreparing');
  if (status === 'Ready') return t('screens.kitchen.columnReady');
  if (status === 'Served') return t('screens.kitchen.columnServed');
  return t('screens.kitchen.columnPending');
}

function itemStatusLabel(t: (key: string) => string, status: string): string {
  if (status === 'Preparing') return t('screens.kitchen.itemPreparing');
  if (status === 'Ready') return t('screens.kitchen.itemReady');
  if (status === 'Served') return t('screens.kitchen.itemServed');
  return t('screens.kitchen.itemPending');
}

function columnStatusColor(status: KitchenOrderStatus, theme: SoftPalette): string {
  if (status === 'InPreparation') return theme.infoText;
  if (status === 'Ready') return theme.successText;
  if (status === 'Served') return theme.accentText;
  return theme.warningText;
}

function itemStatusTone(
  status: string,
  theme: SoftPalette
): { backgroundColor: string; color: string } {
  if (status === 'Preparing') {
    return { backgroundColor: theme.infoBg, color: theme.infoText };
  }
  if (status === 'Ready') {
    return { backgroundColor: theme.successBg, color: theme.successText };
  }
  if (status === 'Served') {
    return { backgroundColor: theme.bgAccent, color: theme.accentText };
  }
  return { backgroundColor: theme.warningBg, color: theme.warningText };
}

function StatusBadge({
  status,
  t,
  testID }: {
  status: string;
  t: (key: string) => string;
  testID?: string;
}) {
  const { theme, styles } = useKitchenChrome();
  const tone = itemStatusTone(status, theme);
  return (
    <View testID={testID} style={[styles.statusBadge, { backgroundColor: tone.backgroundColor }]}>
      <Text style={[styles.statusBadgeText, { color: tone.color }]}>{itemStatusLabel(t, status)}</Text>
    </View>
  );
}

function createKitchenDisplayStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  header: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: SoftSpacing.lg,
    paddingTop: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm },
  headerText: {
    flex: 1,
    gap: 4 },
  title: {
    fontSize: 24,
    fontWeight: '700',
    color: theme.textPrimary,
  },
  subtitle: {
    color: theme.textSecondary,
    lineHeight: 20,
  },
  connectionBadge: {
    width: 14,
    height: 14,
    borderRadius: 7,
    marginLeft: SoftSpacing.md },
  columnNav: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
    gap: SoftSpacing.sm },
  arrowButton: {
    width: ARROW_SIZE,
    height: ARROW_SIZE,
    minWidth: ARROW_SIZE,
    minHeight: ARROW_SIZE,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.accentDark,
    alignItems: 'center',
    justifyContent: 'center' },
  arrowButtonDisabled: {
    opacity: 0.4 },
  arrowButtonText: {
    color: theme.textInverse,
    fontSize: 28,
    fontWeight: '700',
    lineHeight: 32 },
  scrollHint: {
    flex: 1,
    textAlign: 'center',
    color: theme.textSecondary,
    fontWeight: '600',
  },
  columnsScroll: {
    flex: 1 },
  columns: {
    flexDirection: 'row',
    gap: COLUMN_GAP,
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.md },
  column: {
    backgroundColor: theme.bgSecondary,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.sm,
    borderWidth: 2,
    borderColor: 'transparent' },
  columnActive: {
    borderColor: theme.accentText,
    backgroundColor: theme.bgAccent,
  },
  columnDivider: {
    borderRightWidth: 1,
    borderRightColor: theme.divider,
  },
  columnHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
    marginBottom: SoftSpacing.sm },
  statusDot: {
    width: 10,
    height: 10,
    borderRadius: 5 },
  columnTitle: {
    fontSize: 16,
    fontWeight: '700',
    color: theme.textPrimary,
  },
  columnBody: {
    gap: SoftSpacing.sm,
    paddingBottom: SoftSpacing.lg },
  columnEmpty: {
    color: theme.textMuted,
    textAlign: 'center',
    marginTop: SoftSpacing.md },
  bulkButton: {
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.sm,
    paddingVertical: 6,
    paddingHorizontal: SoftSpacing.sm,
    marginBottom: SoftSpacing.sm,
    alignItems: 'center' },
  bulkButtonText: {
    color: theme.textInverse,
    fontWeight: '600',
    fontSize: 13 },
  card: {
    padding: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.border,
    gap: 4,
  },
  cardTitle: {
    fontSize: 16,
    fontWeight: '700',
    color: theme.textPrimary,
  },
  age: {
    color: theme.textSecondary,
    fontWeight: '600',
    fontVariant: ['tabular-nums'] },
  ageOverdue: {
    color: theme.errorText,
    fontWeight: '800',
  },
  notes: {
    backgroundColor: theme.warningBg,
    color: theme.textPrimary,
    padding: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    fontWeight: '600' },
  itemRow: {
    gap: 2,
    paddingVertical: 2 },
  item: {
    color: theme.textSecondary,
    fontSize: 14,
  },
  statusBadge: {
    alignSelf: 'flex-start',
    borderRadius: SoftRadius.sm,
    paddingHorizontal: SoftSpacing.xs,
    paddingVertical: 2,
    marginTop: 2 },
  statusBadgeText: {
    fontSize: 12,
    fontWeight: '700' },
  itemNotes: {
    backgroundColor: theme.warningBg,
    color: theme.textPrimary,
    paddingHorizontal: SoftSpacing.xs,
    borderRadius: SoftRadius.sm,
    fontSize: 12 },
  itemActions: {
    flexDirection: 'row',
    gap: SoftSpacing.xs },
  itemAction: {
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.sm,
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 4 },
  itemActionText: {
    color: theme.textInverse,
    fontWeight: '600',
    fontSize: 12 },
  empty: {
    color: theme.textMuted,
    textAlign: 'center',
    marginTop: SoftSpacing.xl },
  modalBackdrop: {
    flex: 1,
    backgroundColor: theme.overlay,
    justifyContent: 'center',
    padding: SoftSpacing.lg },
  modalDismiss: {
    position: 'absolute',
    top: 0,
    right: 0,
    bottom: 0,
    left: 0 },
  modalCard: {
    backgroundColor: theme.bgCard,
    borderRadius: SoftRadius.lg,
    padding: SoftSpacing.lg,
    gap: SoftSpacing.sm,
    zIndex: 1 },
  modalTitle: {
    fontSize: 20,
    fontWeight: '700',
    color: theme.textPrimary,
  },
  actions: {
    flexDirection: 'row',
    gap: SoftSpacing.sm,
    marginTop: SoftSpacing.sm },
  action: {
    backgroundColor: theme.accentDark,
    borderRadius: SoftRadius.md,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm },
  actionText: {
    color: theme.textInverse,
    fontWeight: '600',
  },
  closeButton: {
    alignSelf: 'flex-start',
    paddingVertical: SoftSpacing.sm },
  closeButtonText: {
    color: theme.textSecondary,
    fontWeight: '600',
  },
  });
}
