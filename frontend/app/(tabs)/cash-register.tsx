// =============================================================================
// POS Cash Register – maximum cashier speed, minimal taps
// =============================================================================
// UX: Tap product row => add to cart. Products with add-on groups (group.products)
//     open ModifierSelectionBottomSheet; on Fertig → base + add-ons as flat cart lines.
//     Products without add-on groups add directly. Inline chips (legacy path) still
//     supported for existing cart lines. State: cart (context), modifierSheetProduct (sheet),
//     pendingModifiersByProduct (legacy chip state).
//
// WORKING HOURS: never gate this screen. Do NOT add a closed-hours early return.
// Restaurant hours are display-only (Header / WorkingHoursStatus). Cashiers always work.
// =============================================================================

import { Ionicons } from '@expo/vector-icons';
import { useFocusEffect, useRouter } from 'expo-router';
import React, { useState, useMemo, useCallback, useEffect, useRef, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Platform,
  Pressable,
  ScrollView,
  StyleSheet,
  Switch,
  Text,
  TextStyle,
  useWindowDimensions,
  View,
  ViewStyle,
} from 'react-native';
import { useSafeAreaInsets } from 'react-native-safe-area-context';

import { BillSplitMergeSheet } from '../../components/BillSplitMergeSheet';
import { BusyButton } from '../../components/BusyButton';
import { CartDisplay } from '../../components/CartDisplay';
import { CartSummary } from '../../components/CartSummary';
import { CashRegisterHeader, CashRegisterTableBadge } from '../../components/CashRegisterHeader';
import CategoryFilter from '../../components/CategoryFilter';
import CustomerSelectionSheet from '../../components/CustomerSelectionSheet';
import { DynamicField } from '../../components/DynamicField';
import { FavoritesBar } from '../../components/FavoritesBar';
import { GastroExtraButton } from '../../components/GastroExtraButton';
import { IfVerticalFeature } from '../../components/IfVerticalFeature';
import { LicenseModeIndicator } from '../../components/LicenseModeIndicator';
import { ModifierSelectionBottomSheet } from '../../components/ModifierSelectionBottomSheet';
import { PosShortcutsHelpModal } from '../../components/PosShortcutsHelpModal';
import { MonatsbelegSalesWarningBanner } from '../../components/MonatsbelegSalesWarningBanner';
import { MonatsbelegSessionBlockModal } from '../../components/MonatsbelegSessionBlockModal';
import { ProductBarcodeScan } from '../../components/ProductBarcodeScan';
import { ProductList } from '../../components/ProductList';
import { QuickQuantitySheet } from '../../components/QuickQuantitySheet';
import { TableSelector } from '../../components/TableSelector';
import { ImeiPickerModal } from '../../components/ImeiPickerModal';
import { VariantPickerModal } from '../../components/VariantPickerModal';
import { MobileServiceRoutePanel } from '../../components/MobileServiceRoutePanel';
import { FolioChargeBar } from '../../components/FolioChargeBar';
import { consumeOpenPayment } from '../../components/lodging/folioCheckoutHandoff';
import {
  consumeKitchenBill,
  openKitchenBillPayment,
  peekKitchenBill,
} from '../../services/kitchenBillHandoff';
import { RoomPicker } from '../../components/RoomPicker';
import { TaxiSalePanel } from '../../components/TaxiSalePanel';
import { TicketSeatBoard } from '../../components/TicketSeatBoard';
import { ticketSeatToastMessage } from '../../components/ticketSeatNotice';
import { useAuth } from '../../contexts/AuthContext';
import { notifyMessage, useNotify } from '../../contexts/NotificationContext';
import { usePosPermissions } from '../../hooks/usePosPermissions';
import {
  SoftRadius,
  SoftShadows,
  SoftSpacing,
  SoftTypography,
  Space8,
  type SoftPalette,
} from '../../constants/SoftTheme';
import { useSoftTheme } from '../../hooks/useSoftTheme';
import {
  isPosSplitLayout,
  posSplitCartColumnSize,
  posSplitTablesPaneMaxHeight,
  TAB_BAR_HEIGHT,
} from '../../constants/breakpoints';
import { posSplitDirection, posSplitTestId } from '../../utils/posChromeLayout';
import { POS_ENSURE_READY_ON_ENTRY } from '../../constants/posFeatureFlags';
import {
  POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY,
  POS_FEATURE_FLAG_ENABLE_TABLE_OPS,
  useFeatureFlag,
} from '../../hooks/useFeatureFlag';
import { useCart, getCartDisplayTotals } from '../../contexts/CartContext';
import { useImeiSelections } from '../../contexts/ImeiSelectionContext';
import { useVerticalFeatures } from '../../contexts/VerticalProfileContext';
import { usePosRegisterReadiness } from '../../contexts/PosRegisterReadinessContext';
import { useCashRegisterOutage } from '../../hooks/useCashRegisterOutage';
import { useFavorites } from '../../hooks/useFavorites';
import { usePosKeyboardShortcuts, type PosShortcutHandlers } from '../../hooks/usePosKeyboardShortcuts';
import { getNextTableNumber, type PosShortcutAction } from '../../utils/posKeyboardShortcuts';
import { useProductDisplayLocale } from '../../hooks/useProductDisplayLocale';
import { useProductsUnified } from '../../hooks/useProductsUnified';
import { ManualSaleForm, type ManualSaleDraft } from '../../components/ManualSaleForm';
import { postManualSale } from '../../services/api/manualSaleService';
import { canOpenManualSale } from '../../utils/manualSaleAccess';
import { useTableOrdersRecoveryOptimized } from '../../hooks/useTableOrdersRecoveryOptimized';
import { customerService, isWalkInCustomerId } from '../../services/api/customerService';
import type { AddOnSelection } from '../../services/api/productModifiersService';
import { Product } from '../../services/api/productService';
import { productRequiresImeiPicker } from '../../services/api/imeiService';
import {
  productRequiresVariantPicker,
  variantCartLineLabel,
  type ProductVariantDto,
} from '../../services/api/variantService';
import { createKitchenOrder } from '../../services/api/kitchenOrderService';
import { autoOpenShiftApi } from '../../services/api/shiftService';
import {
  clearShiftAutoOpenFailure,
  getShiftAutoOpenFailureCode,
  publishShiftAutoOpenFailure,
  subscribeShiftAutoOpenFailure,
} from '../../services/shift/shiftAutoOpenNotice';
import { formatPrice } from '../../utils/formatPrice';
import { consumeMergeSheetRequest } from '../../utils/pendingPosNav';
import { isValidPosCashRegisterId, resolveAutoOpenShiftRegisterId } from '../../utils/posCashRegister';
import {
  parseShiftAutoOpenError,
  resolveRegisterSelectAutoOpenUx,
} from '../../utils/shiftAutoOpenError';
import { hasPermission } from '../../utils/posPermissions';
import {
  isReadinessRegisterDecommissioned,
  isReadinessOpenRegisterGateActive,
  isReadinessStartbelegGateActive,
  isReadinessMonatsbelegGateActive,
  registerGateAlertMessage,
  buildPosRegisterGateContext,
  POS_DECOMMISSIONED_SALES_BLOCK_MESSAGE_DE,
} from '../../utils/posRegisterGateCopy';
import { showConfirm } from '../../utils/alert';
import { collectOpenTableNumbers } from '../../utils/openTableNumbers';
import { resolveProductDisplayName } from '../../utils/productLocalization';
import type { ProductTextLocale } from '../../utils/productLocalization';

/** POS modifier selection (quantity independent from product qty). Cart is source of truth. */
type SelectedModifier = { id: string; name: string; price: number; quantity?: number };

const CashRegisterStylesContext = React.createContext<ReturnType<typeof createCashRegisterStyles> | null>(
  null
);

function useCashRegisterStyles() {
  const styles = React.useContext(CashRegisterStylesContext);
  if (!styles) {
    throw new Error('useCashRegisterStyles must be used within CashRegisterStylesContext');
  }
  return styles;
}

/** Presentational: step number + section title (used for Category and Summary headers). */
function SectionHeader({
  step,
  title,
  rowStyle,
  stepStyle,
  titleStyle,
}: {
  step: string;
  title: string;
  rowStyle?: ViewStyle;
  stepStyle?: TextStyle;
  titleStyle?: TextStyle;
}) {
  const styles = useCashRegisterStyles();
  return (
    <View style={[styles.sectionTitleRow, rowStyle]}>
      <Text style={[styles.stepLabel, stepStyle]}>{step}</Text>
      <Text style={[styles.sectionTitle, titleStyle]} accessibilityRole="header">
        {title}
      </Text>
    </View>
  );
}

/** Presentational: cart summary block (critical strip + CartDisplay + CartSummary). */
function POSSummaryBlock({
  activeTableId,
  summaryTotals,
  cart,
  cartLoading,
  cartError,
  onQuantityUpdate,
  onItemRemove,
  onClearCart,
  onRemoveModifier,
  incrementModifier,
  decrementModifier,
  onPayment,
  onSendToKitchen,
  sendingToKitchen,
  paddingBottom,
  saleCustomer,
  onOpenCustomerSheet,
  onClearCustomer,
  onOpenSplitSheet,
  onOpenMergeSheet,
  benefitSummaryCount,
  pinCheckout = false,
  showTables = true,
  t,
}: {
  activeTableId: number;
  showTables?: boolean;
  summaryTotals: { itemCount: number; grandTotalGross: number };
  cart: any;
  cartLoading: boolean;
  cartError: string | null;
  onQuantityUpdate: (itemId: string, action: 'increment' | 'decrement') => Promise<void>;
  onItemRemove: (itemId: string) => Promise<void>;
  onClearCart: () => Promise<void>;
  onRemoveModifier: (itemId: string, m: { id: string }) => void;
  incrementModifier: (itemId: string, modifierId: string) => void;
  decrementModifier: (itemId: string, modifierId: string) => void;
  onPayment: () => void;
  onSendToKitchen?: () => void;
  sendingToKitchen?: boolean;
  paddingBottom: number;
  saleCustomer?: { id: string; name: string; customerNumber?: string } | null;
  onOpenCustomerSheet?: () => void;
  onClearCustomer?: () => void;
  onOpenSplitSheet?: () => void;
  onOpenMergeSheet?: () => void;
  /** Assignment count from benefit-summary; show badge when > 0. */
  benefitSummaryCount?: number | null;
  /** Wide layout: receipt scrolls, pay stays at the bottom of the order column. */
  pinCheckout?: boolean;
  t: (key: string, options?: Record<string, string | number>) => string;
}) {
  const styles = useCashRegisterStyles();
  const theme = useSoftTheme();
  const [dockHeight, setDockHeight] = useState(0);
  const showBenefitBadge = (benefitSummaryCount ?? 0) > 0;
  const benefitBadgeText =
    (benefitSummaryCount ?? 0) === 1
      ? t('checkout:posFlow.personal.benefitSingle')
      : (benefitSummaryCount ?? 0) > 1
        ? t('checkout:posFlow.personal.benefitMultiple', { count: benefitSummaryCount ?? 0 })
        : '';
  const receiptBody = (
    <>
      <View style={styles.summaryBlockHeader}>
        <Text style={styles.stepLabel}>4</Text>
        <Text style={styles.summaryBlockTitle} accessibilityRole="header">
          {t('checkout:posFlow.section.summary')}
        </Text>
        {showTables ? <CashRegisterTableBadge tableNumber={activeTableId} tone="onCard" /> : null}
      </View>
      {onOpenCustomerSheet && (
        <View style={styles.personalStrip}>
          <Text style={styles.personalLabel}>{t('checkout:posFlow.personal.label')}</Text>
          {saleCustomer ? (
            <>
              <Text style={styles.personalValue} numberOfLines={1}>
                {saleCustomer.name}
              </Text>
              {showBenefitBadge && benefitBadgeText ? (
                <Text style={styles.benefitBadge} numberOfLines={1}>
                  {benefitBadgeText}
                </Text>
              ) : null}
              <Pressable style={styles.personalBtn} onPress={onOpenCustomerSheet}>
                <Text style={styles.personalBtnText}>{t('checkout:posFlow.personal.change')}</Text>
              </Pressable>
              <Pressable style={styles.personalBtn} onPress={onClearCustomer}>
                <Text style={styles.personalBtnText}>{t('checkout:posFlow.personal.remove')}</Text>
              </Pressable>
            </>
          ) : (
            <>
              <Text style={styles.personalValue}>{t('checkout:posFlow.personal.none')}</Text>
              <Pressable style={styles.personalSetzenBtn} onPress={onOpenCustomerSheet}>
                <Text style={styles.personalSetzenText}>{t('checkout:posFlow.personal.set')}</Text>
              </Pressable>
            </>
          )}
        </View>
      )}
      {(onOpenSplitSheet || onOpenMergeSheet) && summaryTotals.itemCount > 0 ? (
        <View style={styles.tableOpsRow}>
          {onOpenSplitSheet ? (
            <Pressable
              style={styles.tableOpsBtn}
              onPress={onOpenSplitSheet}
              accessibilityRole="button"
              accessibilityLabel={t('tables:billSplitMerge.split')}>
              <Ionicons name="git-branch-outline" size={16} color={theme.accent} />
              <Text style={styles.tableOpsBtnText}>{t('tables:billSplitMerge.split')}</Text>
            </Pressable>
          ) : null}
          {onOpenMergeSheet ? (
            <Pressable
              style={styles.tableOpsBtn}
              onPress={onOpenMergeSheet}
              accessibilityRole="button"
              accessibilityLabel={t('tables:billSplitMerge.merge')}>
              <Ionicons name="git-merge-outline" size={16} color={theme.accent} />
              <Text style={styles.tableOpsBtnText}>{t('tables:billSplitMerge.merge')}</Text>
            </Pressable>
          ) : null}
        </View>
      ) : null}
      <View style={styles.criticalStrip}>
        <Text style={styles.criticalStripText} numberOfLines={1} ellipsizeMode="tail">
          {showTables
            ? t('checkout:posFlow.summaryStrip', {
                table: activeTableId,
                itemCount: summaryTotals.itemCount,
                total: formatPrice(summaryTotals.grandTotalGross),
              })
            : t('checkout:posFlow.summaryStripNoTable', {
                itemCount: summaryTotals.itemCount,
                total: formatPrice(summaryTotals.grandTotalGross),
              })}
        </Text>
      </View>
      <CartDisplay
        cart={cart}
        selectedTable={activeTableId}
        showTable={showTables}
        loading={cartLoading}
        error={cartError}
        onQuantityUpdate={onQuantityUpdate}
        onItemRemove={onItemRemove}
        onClearCart={onClearCart}
        onRemoveModifier={onRemoveModifier}
        onIncrementModifier={incrementModifier}
        onDecrementModifier={decrementModifier}
      />
      {onSendToKitchen && summaryTotals.itemCount > 0 ? (
        <BusyButton
          busy={sendingToKitchen === true}
          label={
            sendingToKitchen
              ? t('verticalProfiles:screens.kitchen.sending')
              : t('verticalProfiles:screens.kitchen.send')
          }
          style={styles.kitchenSendBtn}
          textStyle={styles.kitchenSendText}
          spinnerColor={theme.accentDark}
          onPress={onSendToKitchen}
          accessibilityLabel={t('verticalProfiles:screens.kitchen.send')}
        />
      ) : null}
    </>
  );
  const checkoutDock = (
    <CartSummary cart={cart} loading={cartLoading} error={cartError} onPayment={onPayment} />
  );

  if (pinCheckout) {
    return (
      <View
        testID="pos-order-panel"
        style={[styles.summaryBlock, styles.summaryBlockPinned]}>
        <View style={styles.summaryScrollClip}>
          <ScrollView
            testID="pos-order-scroll"
            style={styles.summaryScroll}
            contentContainerStyle={[
              styles.summaryScrollContent,
              { paddingBottom: dockHeight + SoftSpacing.sm },
            ]}
            nestedScrollEnabled
            keyboardShouldPersistTaps="handled">
            {receiptBody}
          </ScrollView>
        </View>
        <View
          testID="pos-checkout-dock"
          style={[styles.checkoutDock, styles.checkoutDockPinned]}
          onLayout={(event) => {
            const next = Math.ceil(event.nativeEvent.layout.height);
            setDockHeight((prev) => (prev === next ? prev : next));
          }}>
          {checkoutDock}
        </View>
      </View>
    );
  }

  return (
    <View style={[styles.summaryBlock, { paddingBottom }]}>
      {receiptBody}
      {checkoutDock}
    </View>
  );
}

// -----------------------------------------------------------------------------
// Hook: Sepet ekleme + modifier pending state (tek tık akışı, minimal re-render)
// -----------------------------------------------------------------------------
function usePOSOrderFlow(
  addItem: (
    productId: string,
    qty?: number,
    options?: { productName?: string; unitPrice?: number; variantId?: string }
  ) => Promise<void>,
  activeTableId: number,
  addToast: (
    type: 'error' | 'success' | 'info' | 'warning',
    message: string,
    duration?: number
  ) => void,
  t: (key: string, options?: Record<string, string | number>) => string,
  displayLocale: ProductTextLocale,
  showTables: boolean
) {
  const [pendingModifiersByProduct, setPendingModifiersByProduct] = useState<
    Record<string, SelectedModifier[]>
  >({});

  const handleAddProduct = useCallback(
    async (
      product: Product,
      variant?: { id: string; label: string; unitPrice: number },
      quantity: number = 1
    ) => {
      if (!activeTableId) {
        addToast('error', t('checkout:posFlow.toast.selectTableFirst'), 3000);
        return;
      }
      try {
        const baseName = resolveProductDisplayName(product, displayLocale);
        const displayName = variant ? variantCartLineLabel(baseName, variant.label) : baseName;
        const qty = Number.isFinite(quantity) && quantity >= 1 ? Math.floor(quantity) : 1;
        await addItem(product.id, qty, {
          productName: displayName,
          unitPrice: variant?.unitPrice ?? product.price ?? 0,
          variantId: variant?.id,
        });
        addToast(
          'success',
          showTables
            ? t('checkout:posFlow.toast.productAddedToTable', {
                name: displayName,
                table: activeTableId,
              })
            : t('checkout:posFlow.toast.baseProductAdded', { name: displayName }),
          2000
        );
        setPendingModifiersByProduct((prev) => {
          const next = { ...prev };
          delete next[product.id];
          return next;
        });
      } catch (error: any) {
        addToast(
          'error',
          t('checkout:posFlow.toast.productAddError', {
            name: resolveProductDisplayName(product, displayLocale),
            reason: error?.message || t('common:error'),
          }),
          5000
        );
      }
    },
    [addItem, activeTableId, addToast, t, displayLocale, showTables]
  );

  const handleAddAddOn = useCallback(
    async (addOn: AddOnSelection) => {
      if (!activeTableId) {
        addToast('error', t('checkout:posFlow.toast.selectTableFirst'), 3000);
        return;
      }
      try {
        await addItem(addOn.productId, 1, {
          productName: addOn.productName,
          unitPrice: addOn.price,
        });
        addToast(
          'success',
          t('checkout:posFlow.toast.addOnAdded', { name: addOn.productName }),
          2000
        );
      } catch (e: any) {
        addToast('error', e?.message ?? t('checkout:posFlow.toast.addOnAddFailed'), 3000);
      }
    },
    [activeTableId, addItem, addToast, t]
  );

  return {
    pendingModifiersByProduct,
    handleAddProduct,
    handleAddAddOn,
  };
}

/**
 * POS cash register — always operational.
 * No working-hours check, no closed-hours early return, no order intake gate.
 * (Restaurant schedule is display-only via Header / WorkingHoursStatus.)
 */
export default function CashRegisterScreen() {
  const theme = useSoftTheme();
  const styles = useMemo(() => createCashRegisterStyles(theme), [theme]);
  const { t } = useTranslation([
    'checkout',
    'common',
    'receipts',
    'settings',
    'verticalProfiles',
    'cart',
    'tables',
  ]);
  const { posLayout, posFeatures, profileId, posChrome } = useVerticalFeatures();
  const tableOpsEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_TABLE_OPS);
  const quickQuantityEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY);
  const cartOnRight = posChrome.cartPosition === 'right';
  const tableCount = posChrome.tableCount;
  const showTables =
    posFeatures.tables === true ||
    profileId === 'gastronomy-tables' ||
    posLayout === 'tables';
  const [sendingToKitchen, setSendingToKitchen] = useState(false);
  const router = useRouter();
  const [tableSelectionLoading, setTableSelectionLoading] = useState<number | null>(null);
  const [customerSheetVisible, setCustomerSheetVisible] = useState(false);
  const [splitMergeVisible, setSplitMergeVisible] = useState(false);
  const [monatsbelegHardBlockVisible, setMonatsbelegHardBlockVisible] = useState(false);
  const [shortcutHelpVisible, setShortcutHelpVisible] = useState(false);
  const [screenFocused, setScreenFocused] = useState(true);
  const [generateTickets, setGenerateTickets] = useState(true);
  const [splitMergeMode, setSplitMergeMode] = useState<'split' | 'merge' | 'move'>('split');
  const { favorites, removeFavorite, toggleFavorite, isFavorite } = useFavorites();
  const [selectedCategoryId, setSelectedCategoryId] = useState<string | null>(null);
  const [imeiValue, setImeiValue] = useState('');
  const [pendingImeiProduct, setPendingImeiProduct] = useState<Product | null>(null);
  const [pendingVariantProduct, setPendingVariantProduct] = useState<Product | null>(null);
  const { reserve: reserveImei } = useImeiSelections();
  /** Add-on bottom sheet: product with add-on groups; on Fertig → addItemWithAddOns (base + add-on lines). */
  const [modifierSheetProduct, setModifierSheetProduct] = useState<Product | null>(null);
  /** Long-press quantity sheet: 1–10 units in one add. */
  const [quickQuantityProduct, setQuickQuantityProduct] = useState<Product | null>(null);
  const [pendingAddQuantity, setPendingAddQuantity] = useState(1);
  /** Assignment-level benefit count for current sale customer; null when not loaded or guest. */
  const [benefitSummaryCount, setBenefitSummaryCount] = useState<number | null>(null);
  const benefitFetchRef = useRef<string | null>(null);

  const { categories, products } = useProductsUnified();
  const [taxiProductId, setTaxiProductId] = useState<string | null>(null);
  const notify = useNotify();
  const addToast = useCallback(
    (type: 'error' | 'success' | 'info' | 'warning', message: string, _duration?: number) => {
      notify.toast(type, message);
    },
    [notify]
  );
  const {
    recoveryData,
    isLoading: recoveryLoading,
    error: recoveryError,
    provisioningMessage: recoveryProvisioningMessage,
    refreshTableOrders,
  } = useTableOrdersRecoveryOptimized();
  const shiftFailureCode = useSyncExternalStore(
    subscribeShiftAutoOpenFailure,
    getShiftAutoOpenFailureCode,
    getShiftAutoOpenFailureCode
  );
  const [shiftRetrying, setShiftRetrying] = useState(false);
  const [manualSaleOpen, setManualSaleOpen] = useState(false);
  const [manualSaleBusy, setManualSaleBusy] = useState(false);
  const [manualSaleSuccess, setManualSaleSuccess] = useState<string | null>(null);
  const [manualSaleError, setManualSaleError] = useState<string | null>(null);
  const shiftOpenUx = shiftFailureCode ? resolveRegisterSelectAutoOpenUx(shiftFailureCode) : null;
  const {
    activeTableId,
    currentCart,
    cartsByTable,
    loading: cartLoading,
    error: cartError,
    switchTable,
    addItem,
    addItemWithAddOns,
    removeByItemId,
    clearCart,
    fetchTableCart,
    getCartForTable,
    updateItemQuantityByItemId,
    incrementModifier,
    decrementModifier,
    removeModifier,
    isPaymentModalVisible,
    setIsPaymentModalVisible,
    saleCustomer,
    setSaleCustomer,
    splitCartItems,
    mergeTableCarts,
    moveTableCart,
  } = useCart();

  const posReadiness = usePosRegisterReadiness();
  const manualRegisterId = posReadiness.data?.effectiveRegisterId?.trim() || '';
  const outage = useCashRegisterOutage(manualRegisterId || null);
  const { user } = useAuth();
  const showManualSale = canOpenManualSale(outage.active, user?.role, user?.roles);
  const submitManualSale = useCallback(
    async (draft: ManualSaleDraft) => {
      if (!manualRegisterId) {
        setManualSaleError(t('checkout:posFlow.payment.manualSale.failed'));
        return;
      }
      setManualSaleBusy(true);
      setManualSaleError(null);
      try {
        const result = await postManualSale({ ...draft, cashRegisterId: manualRegisterId });
        setManualSaleSuccess(
          t('checkout:posFlow.payment.manualSale.success', { number: result.receiptNumber })
        );
      } catch {
        setManualSaleError(t('checkout:posFlow.payment.manualSale.failed'));
      } finally {
        setManualSaleBusy(false);
      }
    },
    [manualRegisterId, t]
  );
  const retryShiftOpen = useCallback(async () => {
    setShiftRetrying(true);
    try {
      await autoOpenShiftApi(resolveAutoOpenShiftRegisterId(user?.currentCashRegisterId));
      clearShiftAutoOpenFailure();
    } catch (err: unknown) {
      publishShiftAutoOpenFailure(parseShiftAutoOpenError(err).code);
    } finally {
      setShiftRetrying(false);
    }
  }, [user?.currentCashRegisterId]);
  const { canTakeOrders } = usePosPermissions();
  const canOpenReceiptList = hasPermission(user, 'sale.view');

  useFocusEffect(
    useCallback(() => {
      if (!POS_ENSURE_READY_ON_ENTRY) return undefined;
      let cancelled = false;
      void (async () => {
        await posReadiness.refreshAsync();
        if (cancelled) return;
      })();
      return () => {
        cancelled = true;
      };
    }, [posReadiness.refreshAsync])
  );

  useFocusEffect(
    useCallback(() => {
      if (consumeMergeSheetRequest()) {
        setSplitMergeMode('merge');
        setSplitMergeVisible(true);
      }
    }, [])
  );

  const kitchenBillInFlightRef = useRef(false);
  const tableLoadingClearRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => {
    return () => {
      if (tableLoadingClearRef.current) {
        clearTimeout(tableLoadingClearRef.current);
      }
    };
  }, []);
  useFocusEffect(
    useCallback(() => {
      const bill = peekKitchenBill();
      if (!bill || kitchenBillInFlightRef.current) return undefined;
      kitchenBillInFlightRef.current = true;
      void (async () => {
        try {
          await openKitchenBillPayment({
            tableNumber: bill.tableNumber,
            activeTableId,
            switchTable,
            fetchTableCart,
            openModal: () => setIsPaymentModalVisible(true),
            onEmpty: () => addToast('info', t('verticalProfiles:screens.kitchen.noOpenItems'), 3000),
            onError: (error) => {
              console.error('Kitchen bill cart load failed', error);
              addToast('error', t('verticalProfiles:screens.kitchen.billLoadFailed'), 3500);
            },
          });
        } finally {
          consumeKitchenBill();
          kitchenBillInFlightRef.current = false;
        }
      })();
      return undefined;
    }, [activeTableId, addToast, fetchTableCart, setIsPaymentModalVisible, switchTable, t])
  );

  useFocusEffect(
    useCallback(() => {
      const pending = consumeOpenPayment();
      if (!pending) return undefined;
      let cancelled = false;
      void (async () => {
        if (activeTableId !== pending.tableNumber) {
          await switchTable(pending.tableNumber);
        }
        await fetchTableCart(pending.tableNumber, true);
        if (!cancelled) setIsPaymentModalVisible(true);
      })();
      return () => {
        cancelled = true;
      };
    }, [activeTableId, fetchTableCart, setIsPaymentModalVisible, switchTable])
  );

  const handleOpenPaymentHistory = useCallback(() => {
    const registerId = posReadiness.data?.effectiveRegisterId?.trim();
    if (!isValidPosCashRegisterId(registerId)) {
      notify.warning(
        notifyMessage(
          'Keine Kasse ausgewählt',
          'Bitte wählen Sie zuerst unter Einstellungen → Kasse eine Registrierkasse aus oder starten Sie eine Schicht.'
        )
      );
      return;
    }
    router.push('/(screens)/PaymentHistoryScreen' as const);
  }, [notify, posReadiness.data?.effectiveRegisterId, router]);

  const handleOpenReceiptList = useCallback(() => {
    const registerId = posReadiness.data?.effectiveRegisterId?.trim();
    if (!isValidPosCashRegisterId(registerId)) {
      notify.warning(
        notifyMessage(t('receipts:noRegister'), t('settings:paymentHistory.noRegisterMessage'))
      );
      return;
    }
    router.push('/(tabs)/receipt-list' as const);
  }, [notify, posReadiness.data?.effectiveRegisterId, router, t]);

  // Fetch benefit-summary when sale customer changes (skip guest); request guard to avoid race.
  useEffect(() => {
    const customerId = saleCustomer?.id ?? null;
    if (!customerId || isWalkInCustomerId(customerId)) {
      setBenefitSummaryCount(null);
      benefitFetchRef.current = null;
      return;
    }
    benefitFetchRef.current = customerId;
    let cancelled = false;
    (async () => {
      try {
        const summary = await customerService.getBenefitSummary(customerId);
        if (cancelled || benefitFetchRef.current !== customerId) return;
        setBenefitSummaryCount(summary?.assignedBenefitCount ?? 0);
      } catch (_e) {
        if (cancelled || benefitFetchRef.current !== customerId) return;
        setBenefitSummaryCount(0);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [saleCustomer?.id]);

  // Use context's currentCart so summary/checkout always follow active table (no stale table cart)
  const cart = currentCart;
  const insets = useSafeAreaInsets();
  const { width: windowWidth, height: windowHeight } = useWindowDimensions();
  const splitLayout = posLayout !== 'taxi' && isPosSplitLayout(windowWidth, windowHeight);
  const splitCartSize = posSplitCartColumnSize(windowWidth);
  const footerBottomPadding = TAB_BAR_HEIGHT + insets.bottom;

  // ——— Derived UI state (from cart / tables) ———
  const summaryTotals = useMemo(() => getCartDisplayTotals(cart), [cart]);
  /** productId → modifiers on the last cart line (for chip selection display). */
  const lastCartItemModifiersByProductId = useMemo(() => {
    const map: Record<string, { id: string; name: string; price: number }[]> = {};
    const items = cart?.items ?? [];
    for (let i = items.length - 1; i >= 0; i--) {
      const item = items[i];
      if (!item.productId) continue;
      if (!(item.productId in map)) map[item.productId] = item.modifiers ?? [];
    }
    return map;
  }, [cart?.items]);

  const productDisplayLocale = useProductDisplayLocale();

  const { pendingModifiersByProduct, handleAddProduct, handleAddAddOn } = usePOSOrderFlow(
    addItem,
    activeTableId,
    addToast,
    t,
    productDisplayLocale,
    showTables
  );

  const guardTakeOrder = useCallback((): boolean => {
    if (canTakeOrders) return true;
    addToast('error', t('checkout:posFlow.toast.noOrderPermission'), 3000);
    return false;
  }, [addToast, canTakeOrders, t]);

  const onAddProductGuarded = useCallback(
    (product: Parameters<typeof handleAddProduct>[0], quantity: number = 1) => {
      if (!guardTakeOrder()) return;
      const qty = Number.isFinite(quantity) && quantity >= 1 ? Math.floor(quantity) : 1;
      if (productRequiresVariantPicker(product)) {
        setPendingAddQuantity(qty);
        setPendingVariantProduct(product);
        return;
      }
      if (productRequiresImeiPicker(product)) {
        setPendingImeiProduct(product);
        return;
      }
      return handleAddProduct(product, undefined, qty);
    },
    [guardTakeOrder, handleAddProduct]
  );

  const onImeiPicked = useCallback(
    async (imei: string) => {
      if (!pendingImeiProduct) return;
      reserveImei(pendingImeiProduct.id, imei);
      const product = pendingImeiProduct;
      setPendingImeiProduct(null);
      await handleAddProduct(product);
    },
    [handleAddProduct, pendingImeiProduct, reserveImei]
  );

  const onVariantPicked = useCallback(
    async (variant: ProductVariantDto) => {
      if (!pendingVariantProduct) return;
      const product = pendingVariantProduct;
      setPendingVariantProduct(null);
      await handleAddProduct(
        product,
        {
          id: variant.id,
          label: variant.variantLabel,
          unitPrice: (product.price ?? 0) + variant.priceDelta,
        },
        pendingAddQuantity
      );
      setPendingAddQuantity(1);
    },
    [handleAddProduct, pendingAddQuantity, pendingVariantProduct]
  );

  const onAddAddOnGuarded = useCallback(
    (addOn: Parameters<typeof handleAddAddOn>[0]) => {
      if (!guardTakeOrder()) return;
      return handleAddAddOn(addOn);
    },
    [guardTakeOrder, handleAddAddOn]
  );
  /** Merged modifier selection per product: last cart line or pending (for inline chips). */
  const selectedModifiersForProduct = useMemo(() => {
    const out: Record<string, SelectedModifier[]> = {};
    const pids = new Set([
      ...Object.keys(lastCartItemModifiersByProductId),
      ...Object.keys(pendingModifiersByProduct),
    ]);
    pids.forEach((pid) => {
      out[pid] = lastCartItemModifiersByProductId[pid]?.length
        ? lastCartItemModifiersByProductId[pid]
        : (pendingModifiersByProduct[pid] ?? []);
    });
    return out;
  }, [lastCartItemModifiersByProductId, pendingModifiersByProduct]);

  const handleApplyWithBase = useCallback(
    async (
      base: { productId: string; productName: string; price: number },
      addOns: { productId: string; productName: string; price: number }[]
    ) => {
      if (!guardTakeOrder()) {
        setModifierSheetProduct(null);
        return;
      }
      try {
        await addItemWithAddOns(base.productId, base.productName, base.price, addOns);
        addToast(
          'success',
          t('checkout:posFlow.toast.baseProductAdded', { name: base.productName }),
          2000
        );
      } catch (e: any) {
        addToast('error', e?.message ?? t('checkout:posFlow.toast.addingFailed'), 3000);
      }
      setModifierSheetProduct(null);
    },
    [addItemWithAddOns, addToast, guardTakeOrder, t]
  );

  /** Table number → { items, totalItems } for table selector badges. */
  const tableCartsMap = useMemo(() => {
    const map = new Map<number, { items: any[]; totalItems: number }>();
    for (const [tableNumStr, cartData] of Object.entries(cartsByTable)) {
      const tableNum = Number(tableNumStr);
      const items = cartData?.items ?? [];
      const totalItems = items.reduce((s: number, i: any) => s + (i.qty ?? 0), 0);
      map.set(tableNum, { items, totalItems });
    }
    return map;
  }, [cartsByTable]);

  // ——— Event handlers ———
  const handleCategoryChange = useCallback((categoryId: string | null) => {
    setSelectedCategoryId(categoryId);
  }, []);

  // Contract: User can always switch table; having items on current table must not block.
  const handleTableSelect = useCallback(
    async (tableNumber: number) => {
      if (!tableNumber || tableNumber < 1 || tableNumber > tableCount) {
        addToast('error', t('checkout:posFlow.toast.invalidTableNumber'), 3000);
        return;
      }

      if (activeTableId === tableNumber) {
        return;
      }

      setTableSelectionLoading(tableNumber);
      const clearLoading = () => {
        setTableSelectionLoading(null);
      };
      const loadingTimeout = setTimeout(clearLoading, 8000);
      let switchTimeout: ReturnType<typeof setTimeout> | undefined;

      try {
        // Timeout so loading always clears even if fetch hangs (regression: stuck loading blocked other tables)
        await Promise.race([
          switchTable(tableNumber),
          new Promise<never>((_, reject) => {
            switchTimeout = setTimeout(() => {
              reject(new Error('Table switch timeout'));
            }, 6000);
          }),
        ]);
        addToast(
          'info',
          t('checkout:posFlow.toast.switchingToTable', { table: tableNumber }),
          2000
        );
      } catch (error) {
        console.error('❌ Masa seçim hatası:', error);
        addToast('error', t('checkout:posFlow.toast.tableSwitchFailed'), 3000);
      } finally {
        clearTimeout(loadingTimeout);
        if (switchTimeout) clearTimeout(switchTimeout);
        if (tableLoadingClearRef.current) clearTimeout(tableLoadingClearRef.current);
        tableLoadingClearRef.current = setTimeout(clearLoading, 300);
      }
    },
    [activeTableId, switchTable, addToast, tableCount]
  );

  const handleQuantityUpdate = useCallback(
    async (itemId: string, action: 'increment' | 'decrement') => {
      if (!activeTableId) return;

      const currentCart = getCartForTable(activeTableId);
      const item = currentCart?.items?.find(
        (i: any) => (i.itemId || i.id || i.productId) === itemId
      );
      if (!item) return;

      const currentQty = (item as any).quantity ?? item.qty ?? 0;
      const newQty = action === 'increment' ? currentQty + 1 : currentQty - 1;

      try {
        await updateItemQuantityByItemId(itemId, newQty);
      } catch (err: any) {
        addToast('error', t('checkout:posFlow.toast.updateFailed'), 2000);
      }
    },
    [activeTableId, getCartForTable, updateItemQuantityByItemId, addToast]
  );

  const handleItemRemove = useCallback(
    async (itemId: string) => {
      if (!activeTableId) return;
      try {
        await removeByItemId(itemId);
        addToast('success', t('checkout:posFlow.toast.itemRemoved'), 2000);
      } catch {
        addToast('error', t('checkout:posFlow.toast.itemRemoveFailed'), 3000);
      }
    },
    [activeTableId, removeByItemId, addToast]
  );

  const handleClearCart = useCallback(async () => {
    if (!activeTableId) {
      addToast('error', t('checkout:posFlow.toast.selectTableFirst'), 3000);
      return;
    }

    try {
      await clearCart(activeTableId);
      addToast(
        'success',
        t('checkout:posFlow.toast.cartClearedForTable', { table: activeTableId }),
        2000
      );
    } catch (err) {
      console.error(`❌ Error clearing table ${activeTableId}:`, err);
      addToast(
        'error',
        t('checkout:posFlow.toast.tableClearFailed', { table: activeTableId }),
        3000
      );
    }
  }, [activeTableId, clearCart, addToast]);

  const handleSendToKitchen = useCallback(async () => {
    const items = (currentCart?.items ?? []).filter((item) => (item.qty ?? 0) > 0);
    if (items.length === 0) {
      addToast('error', t('verticalProfiles:screens.kitchen.sendEmpty'), 3000);
      return;
    }
    const registerId = posReadiness.data?.effectiveRegisterId?.trim();
    if (!registerId || !isValidPosCashRegisterId(registerId)) {
      addToast('error', t('verticalProfiles:screens.kitchen.noRegister'), 3000);
      return;
    }
    setSendingToKitchen(true);
    try {
      let cartRowId = currentCart?.cartRowId ?? null;
      if (!cartRowId && activeTableId) {
        const loaded = await fetchTableCart(activeTableId, true);
        cartRowId = loaded?.cartRowId ?? null;
      }
      await createKitchenOrder({
        cartId: cartRowId,
        tableNumber: activeTableId ? String(activeTableId) : null,
        cashRegisterId: registerId,
        items: items.map((item) => ({
          productId: item.productId,
          productName: item.productName,
          quantity: item.qty,
          notes: item.notes,
        })),
      });
      addToast('success', t('verticalProfiles:screens.kitchen.sendSuccess'), 2000);
    } catch (err) {
      console.error('Kitchen order create failed', err);
      addToast('error', t('verticalProfiles:screens.kitchen.sendFailed'), 3000);
    } finally {
      setSendingToKitchen(false);
    }
  }, [activeTableId, addToast, currentCart, fetchTableCart, posReadiness.data?.effectiveRegisterId, t]);

  const handleClearAllTables = useCallback(() => {
    const openTables = collectOpenTableNumbers(cartsByTable, recoveryData);
    if (openTables.length === 0) {
      addToast('info', t('checkout:posFlow.toast.noOpenTables'), 2500);
      return;
    }

    showConfirm(
      t('checkout:posFlow.toast.clearAllConfirmTitle'),
      t('checkout:posFlow.toast.clearAllConfirmMessage', { count: openTables.length }),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('checkout:posFlow.tableSelector.clearAll'),
          style: 'destructive',
          onPress: () => {
            void (async () => {
              let cleared = 0;
              for (const tableId of openTables) {
                try {
                  await clearCart(tableId);
                  cleared += 1;
                } catch (err) {
                  console.error(`Error clearing table ${tableId}:`, err);
                }
              }

              if (cleared === 0) {
                addToast('error', t('checkout:posFlow.toast.tableClearGenericFailed'), 3000);
                return;
              }

              try {
                await refreshTableOrders();
              } catch (err) {
                console.error('Table recovery refresh after clear-all failed', err);
              }

              if (cleared < openTables.length) {
                addToast(
                  'warning',
                  t('checkout:posFlow.toast.tablesClearedPartial', {
                    cleared,
                    total: openTables.length,
                  }),
                  3500
                );
                return;
              }

              addToast(
                'success',
                t('checkout:posFlow.toast.tablesCleared', { count: cleared }),
                3000
              );
            })();
          },
        },
      ]
    );
  }, [addToast, cartsByTable, clearCart, recoveryData, refreshTableOrders, t]);

  const handlePayment = useCallback(() => {
    if (!cart?.items?.length) {
      addToast('warning', t('checkout:posFlow.toast.emptyCart'), 3000);
      return;
    }

    if (!activeTableId) {
      addToast('error', t('checkout:posFlow.toast.selectTableFirst'), 3000);
      return;
    }

    if (isReadinessRegisterDecommissioned(posReadiness.data)) {
      notify.warning(notifyMessage('Verkauf', POS_DECOMMISSIONED_SALES_BLOCK_MESSAGE_DE));
      return;
    }
    if (
      isReadinessMonatsbelegGateActive(posReadiness.data, {
        ensureReadyEnabled: POS_ENSURE_READY_ON_ENTRY,
      })
    ) {
      setMonatsbelegHardBlockVisible(true);
      return;
    }
    if (
      isReadinessStartbelegGateActive(posReadiness.data, {
        ensureReadyEnabled: POS_ENSURE_READY_ON_ENTRY,
      })
    ) {
      notify.warning(
        notifyMessage(
          'Startbeleg erforderlich',
          'Bitte zuerst den fiskalischen Startbeleg erstellen, bevor Sie zur Zahlung wechseln.'
        )
      );
      return;
    }
    if (
      isReadinessOpenRegisterGateActive(posReadiness.data, {
        ensureReadyEnabled: POS_ENSURE_READY_ON_ENTRY,
      })
    ) {
      const gateCtx = buildPosRegisterGateContext({
        settingsLoadFailed: false,
        registerListFailureKind: null,
        registerListLoading: false,
        registerPicklistCount: 0,
        readiness: {
          loading: false,
          error: false,
          nextAction: posReadiness.data?.nextAction ?? null,
          messageCode: posReadiness.data?.messageCode ?? null,
          registerStatus: posReadiness.data?.registerStatus ?? null,
        },
      });
      notify.warning(notifyMessage('Kasse geschlossen', registerGateAlertMessage(gateCtx)));
      return;
    }

    setIsPaymentModalVisible(true);
  }, [
    cart?.items?.length,
    activeTableId,
    setIsPaymentModalVisible,
    addToast,
    notify,
    posReadiness.data,
    t,
  ]);

  // --- Web keyboard shortcuts (F1-F7, Esc, ?) ---------------------------------
  // The payment modal lives in (tabs)/_layout and owns the keyboard while it is open.
  useFocusEffect(
    useCallback(() => {
      setScreenFocused(true);
      return () => setScreenFocused(false);
    }, [])
  );

  const shortcutOverlayOpen =
    customerSheetVisible ||
    splitMergeVisible ||
    monatsbelegHardBlockVisible ||
    pendingVariantProduct != null ||
    pendingImeiProduct != null ||
    modifierSheetProduct != null;

  const closeTopOverlay = useCallback((): boolean => {
    if (shortcutHelpVisible) {
      setShortcutHelpVisible(false);
    } else if (customerSheetVisible) {
      setCustomerSheetVisible(false);
    } else if (splitMergeVisible) {
      setSplitMergeVisible(false);
    } else if (pendingVariantProduct != null) {
      setPendingVariantProduct(null);
    } else if (pendingImeiProduct != null) {
      setPendingImeiProduct(null);
    } else if (modifierSheetProduct != null) {
      setModifierSheetProduct(null);
    } else if (monatsbelegHardBlockVisible) {
      setMonatsbelegHardBlockVisible(false);
    } else {
      return false;
    }
    return true;
  }, [
    customerSheetVisible,
    modifierSheetProduct,
    monatsbelegHardBlockVisible,
    pendingImeiProduct,
    pendingVariantProduct,
    shortcutHelpVisible,
    splitMergeVisible,
  ]);

  const handleClearCartShortcut = useCallback(() => {
    if (!cart?.items?.length) {
      addToast('warning', t('checkout:posFlow.toast.emptyCart'), 3000);
      return;
    }
    showConfirm(
      t('checkout:posFlow.shortcuts.clearCartConfirmTitle'),
      t('checkout:posFlow.shortcuts.clearCartConfirmMessage', { table: activeTableId }),
      [
        { text: t('common:cancel'), style: 'cancel' },
        {
          text: t('cart:display.clearLabel'),
          style: 'destructive',
          onPress: () => {
            void handleClearCart();
          },
        },
      ]
    );
  }, [activeTableId, addToast, cart?.items?.length, handleClearCart, t]);

  const availableShortcuts = useMemo<PosShortcutAction[]>(() => {
    const list: PosShortcutAction[] = ['help', 'customer'];
    if (canOpenReceiptList) list.push('receipts');
    if (posFeatures.kitchenDisplay) list.push('kitchen');
    list.push('clearCart', 'pay');
    if (showTables) list.push('nextTable');
    list.push('escape');
    return list;
  }, [canOpenReceiptList, posFeatures.kitchenDisplay, showTables]);

  const shortcutHandlers = useMemo<PosShortcutHandlers>(() => {
    if (shortcutHelpVisible) {
      return { escape: closeTopOverlay, help: () => setShortcutHelpVisible(false) };
    }
    // While a sheet or picker is open only Esc is active, so F6 cannot start a payment underneath it.
    if (shortcutOverlayOpen) return { escape: closeTopOverlay };

    const handlers: PosShortcutHandlers = {
      escape: closeTopOverlay,
      help: () => setShortcutHelpVisible(true),
      customer: () => setCustomerSheetVisible(true),
      clearCart: handleClearCartShortcut,
      pay: () => {
        if (cartLoading) return;
        if (posLayout === 'taxi' && !guardTakeOrder()) return;
        handlePayment();
      },
    };
    if (canOpenReceiptList) handlers.receipts = handleOpenReceiptList;
    if (showTables) {
      // F7 cycles 1..tableCount and wraps. Ignored while a table switch is still loading so rapid presses cannot stack.
      handlers.nextTable = () => {
        if (tableSelectionLoading != null) return;
        void handleTableSelect(getNextTableNumber(activeTableId, tableCount));
      };
    }
    if (posFeatures.kitchenDisplay) {
      handlers.kitchen = () => {
        if (sendingToKitchen) return;
        void handleSendToKitchen();
      };
    }
    return handlers;
  }, [
    activeTableId,
    canOpenReceiptList,
    cartLoading,
    closeTopOverlay,
    guardTakeOrder,
    handleClearCartShortcut,
    handleOpenReceiptList,
    handlePayment,
    handleSendToKitchen,
    handleTableSelect,
    posFeatures.kitchenDisplay,
    tableCount,
    posLayout,
    sendingToKitchen,
    shortcutHelpVisible,
    shortcutOverlayOpen,
    showTables,
    tableSelectionLoading,
  ]);

  usePosKeyboardShortcuts(shortcutHandlers, screenFocused && !isPaymentModalVisible);

  const tablePane = showTables ? (
    <>
      <TableSelector
        selectedTable={activeTableId}
        onTableSelect={handleTableSelect}
        tableCarts={tableCartsMap}
        recoveryData={recoveryData}
        tableSelectionLoading={tableSelectionLoading}
        onClearAllTables={handleClearAllTables}
        layout={splitLayout ? 'wrap' : 'scroll'}
        fill={splitLayout}
        onMergeTables={
          tableOpsEnabled
            ? () => {
                setSplitMergeMode('merge');
                setSplitMergeVisible(true);
              }
            : undefined
        }
        onMoveTable={
          tableOpsEnabled
            ? () => {
                setSplitMergeMode('move');
                setSplitMergeVisible(true);
              }
            : undefined
        }
      />
      {shiftOpenUx ? (
        <View style={styles.tableNotice}>
          <Text style={styles.tableNoticeText}>{t(shiftOpenUx.messageKey)}</Text>
          <Pressable
            accessibilityRole="button"
            disabled={shiftRetrying}
            onPress={() => {
              void retryShiftOpen();
            }}
            style={styles.tableNoticeButton}>
            <Text style={styles.tableNoticeButtonText}>
              {shiftRetrying ? t('common:loading') : t('common:retry')}
            </Text>
          </Pressable>
        </View>
      ) : null}
      {recoveryError && !recoveryLoading ? (
        <View style={styles.tableNotice}>
          <Text style={styles.tableNoticeText}>
            {t('checkout:posFlow.tableSelector.loadFailed')}
          </Text>
          <Pressable
            accessibilityRole="button"
            onPress={() => {
              void refreshTableOrders();
            }}
            style={styles.tableNoticeButton}>
            <Text style={styles.tableNoticeButtonText}>{t('common:retry')}</Text>
          </Pressable>
        </View>
      ) : null}
    </>
  ) : null;

  const orderPane = (
    <POSSummaryBlock
      activeTableId={activeTableId}
      showTables={showTables}
      summaryTotals={summaryTotals}
      cart={cart}
      cartLoading={cartLoading}
      cartError={cartError}
      onQuantityUpdate={handleQuantityUpdate}
      onItemRemove={handleItemRemove}
      onClearCart={handleClearCart}
      onRemoveModifier={(itemId, m) => removeModifier(itemId, m.id)}
      incrementModifier={incrementModifier}
      decrementModifier={decrementModifier}
      onPayment={handlePayment}
      onSendToKitchen={posFeatures.kitchenDisplay ? handleSendToKitchen : undefined}
      sendingToKitchen={sendingToKitchen}
      paddingBottom={footerBottomPadding}
      saleCustomer={saleCustomer}
      onOpenCustomerSheet={() => {
        setCustomerSheetVisible(true);
      }}
      onClearCustomer={() => {
        setSaleCustomer(null);
      }}
      onOpenSplitSheet={
        showTables && tableOpsEnabled
          ? () => {
              router.push({
                pathname: '/(screens)/SplitScreen',
                params: { tableNumber: String(activeTableId) },
              });
            }
          : undefined
      }
      onOpenMergeSheet={
        showTables && tableOpsEnabled
          ? () => {
              setSplitMergeMode('merge');
              setSplitMergeVisible(true);
            }
          : undefined
      }
      benefitSummaryCount={benefitSummaryCount}
      pinCheckout={splitLayout}
      t={t}
    />
  );

  // Top inset is applied once in (tabs)/_layout (licenseStatusBar); bottom by tab bar + footerBottomPadding.
  return (
    <CashRegisterStylesContext.Provider value={styles}>
    <View style={styles.container}>
      <LicenseModeIndicator />
      {outage.active ? (
        <View accessibilityRole="alert" testID="pos-outage-banner">
          <Text style={styles.outageBannerText}>{t('checkout:posFlow.payment.outageBanner')}</Text>
        </View>
      ) : null}
      {showManualSale ? (
        <Pressable
          testID="pos-manual-sale"
          accessibilityRole="button"
          onPress={() => {
            setManualSaleSuccess(null);
            setManualSaleError(null);
            setManualSaleOpen(true);
          }}
          style={styles.manualSaleButton}
        >
          <Text style={styles.manualSaleButtonText}>{t('checkout:posFlow.payment.manualSale.open')}</Text>
        </Pressable>
      ) : null}
      <ManualSaleForm
        visible={manualSaleOpen}
        products={products.map((product) => ({ id: product.id, name: product.name }))}
        defaultSaleDate={new Date().toISOString().slice(0, 10)}
        submitting={manualSaleBusy}
        successMessage={manualSaleSuccess}
        errorMessage={manualSaleError}
        onClose={() => setManualSaleOpen(false)}
        onSubmit={(draft) => {
          void submitManualSale(draft);
        }}
      />
      <VariantPickerModal
        visible={pendingVariantProduct != null}
        productId={pendingVariantProduct?.id ?? null}
        productName={pendingVariantProduct?.name}
        productPrice={pendingVariantProduct?.price ?? 0}
        onClose={() => {
          setPendingVariantProduct(null);
          setPendingAddQuantity(1);
        }}
        onSelect={(variant) => {
          void onVariantPicked(variant);
        }}
      />

      <ImeiPickerModal
        visible={pendingImeiProduct != null}
        productId={pendingImeiProduct?.id ?? null}
        productName={pendingImeiProduct?.name}
        onClose={() => setPendingImeiProduct(null)}
        onSelect={(imei) => {
          void onImeiPicked(imei);
        }}
      />

      {/* Customer identification sheet for customer attachment */}
      <CustomerSelectionSheet
        visible={customerSheetVisible}
        onClose={() => {
          setCustomerSheetVisible(false);
        }}
        onSelect={(c) => {
          setSaleCustomer(c);
          setCustomerSheetVisible(false);
        }}
      />

      <BillSplitMergeSheet
        visible={tableOpsEnabled && splitMergeVisible}
        mode={splitMergeMode}
        activeTableId={activeTableId}
        cartItems={cart?.items ?? []}
        occupiedTables={Array.from(tableCartsMap.entries())
          .filter(([, data]) => (data.totalItems ?? 0) > 0)
          .map(([tableNum]) => tableNum)}
        onClose={() => {
          setSplitMergeVisible(false);
        }}
        onSplitItems={async (target, ids) => {
          await splitCartItems(activeTableId, target, ids);
          addToast(
            'success',
            t('tables:billSplitMerge.toasts.split', { source: activeTableId, target }),
            3000
          );
        }}
        onMergeTables={async (source, target) => {
          await mergeTableCarts(source, target);
          await switchTable(target);
          addToast(
            'success',
            t('tables:billSplitMerge.toasts.merged', { source, target }),
            3000
          );
        }}
        onMoveTable={async (source, target) => {
          await moveTableCart(source, target);
          await switchTable(target);
          addToast(
            'success',
            t('tables:billSplitMerge.toasts.moved', { source, target }),
            3000
          );
        }}
      />

      <QuickQuantitySheet
        visible={quickQuantityEnabled && quickQuantityProduct != null}
        product={quickQuantityProduct}
        isFavorite={quickQuantityProduct ? isFavorite(quickQuantityProduct.id) : false}
        onToggleFavorite={() => {
          if (!quickQuantityProduct) return;
          const product = quickQuantityProduct;
          const wasFavorite = isFavorite(product.id);
          void toggleFavorite(product.id)
            .then(() => {
              addToast(
                'info',
                wasFavorite
                  ? t('checkout:quickQuantity.favoriteRemovedToast')
                  : t('checkout:quickQuantity.favoriteAddedToast'),
                2000
              );
            })
            .catch(() => {
              addToast('error', t('checkout:quickQuantity.favoriteSaveError'), 3000);
            });
        }}
        onClose={() => {
          setQuickQuantityProduct(null);
        }}
        onConfirm={(quantity) => {
          const product = quickQuantityProduct;
          setQuickQuantityProduct(null);
          if (!product) return;
          onAddProductGuarded(product, quantity);
        }}
      />

      {/* Add-on selection bottom sheet: base + add-ons as flat cart lines */}
      {modifierSheetProduct && (
        <ModifierSelectionBottomSheet
          visible
          productId={modifierSheetProduct.id}
          productName={resolveProductDisplayName(modifierSheetProduct, productDisplayLocale)}
          productPrice={modifierSheetProduct.price ?? 0}
          modifierGroups={modifierSheetProduct.modifierGroups ?? undefined}
          onClose={() => {
            setModifierSheetProduct(null);
          }}
          onApplyWithBase={handleApplyWithBase}
        />
      )}

      {/* Header */}
      <CashRegisterHeader
        selectedTable={showTables ? activeTableId : 0}
        recoveryLoading={recoveryLoading}
        provisioningMessage={recoveryProvisioningMessage}
        onOpenPaymentHistory={handleOpenPaymentHistory}
        onOpenReceiptList={canOpenReceiptList ? handleOpenReceiptList : undefined}
        onOpenShortcutHelp={Platform.OS === 'web' ? () => setShortcutHelpVisible(true) : undefined}
      />
      <PosShortcutsHelpModal
        visible={shortcutHelpVisible}
        onClose={() => setShortcutHelpVisible(false)}
        available={availableShortcuts}
      />

      <MonatsbelegSalesWarningBanner />
      <MonatsbelegSessionBlockModal
        forcedVisible={monatsbelegHardBlockVisible}
        onRequestClose={() => setMonatsbelegHardBlockVisible(false)}
      />

      {/* Root List - ProductList acts as the main scrollable container */}
      {/* Stock info intentionally hidden from cashier UI. Stock management is handled in admin panel. Kept in code for potential future POS usage. */}
      {posLayout === 'taxi' ? (
        <TaxiSalePanel
          products={products}
          selectedProductId={taxiProductId}
          onSelectProduct={(product) => {
            setTaxiProductId(product.id);
            onAddProductGuarded(product);
          }}
          onPayment={handlePayment}
          canPay={canTakeOrders && (cart?.items?.length ?? 0) > 0}
        />
      ) : (
      <View
        testID={posSplitTestId(splitLayout, cartOnRight ? 'right' : 'left')}
        style={[
          splitLayout ? styles.splitRow : styles.stackFill,
          splitLayout && posSplitDirection(cartOnRight ? 'right' : 'left') === 'row-reverse'
            ? styles.splitRowReverse
            : null,
        ]}>
        {splitLayout ? (
          <View
            testID={
              splitCartSize.width === 280 ? 'pos-split-cart-narrow' : 'pos-split-cart-wide'
            }
            style={[
              styles.splitCartColumn,
              {
                width: splitCartSize.width,
                minWidth: splitCartSize.minWidth,
                maxWidth: splitCartSize.maxWidth,
              },
              cartOnRight ? styles.splitCartColumnOnRight : null,
            ]}>
            <View style={styles.splitOrderPane}>{orderPane}</View>
          </View>
        ) : null}
        <View style={splitLayout ? styles.splitCatalogColumn : styles.stackFill}>
          {splitLayout && tablePane ? (
            <View
              testID="pos-split-tables"
              style={[
                styles.splitTablesBand,
                { height: posSplitTablesPaneMaxHeight(tableCount, windowHeight) },
              ]}>
              {tablePane}
            </View>
          ) : null}
      <ProductList
        categoryFilterId={selectedCategoryId}
        pendingModifiersByProduct={selectedModifiersForProduct}
        onAddProduct={onAddProductGuarded}
        onAddAddOn={onAddAddOnGuarded}
        onOpenAddOnSheet={(product) => {
          if (!guardTakeOrder()) return;
          setModifierSheetProduct(product);
        }}
        onLongPressProduct={
          quickQuantityEnabled
            ? (product) => {
                if (!guardTakeOrder()) return;
                setQuickQuantityProduct(product);
              }
            : undefined
        }
        showStockInfo={false}
        showTaxInfo
        ListHeaderComponent={
          <>
            <FavoritesBar
              favorites={favorites}
              removeFavorite={removeFavorite}
              canAddToCart={canTakeOrders}
              onAddDenied={() => {
                addToast('error', t('checkout:posFlow.toast.noOrderPermission'), 3000);
              }}
              onProductAdded={(name) => {
                addToast(
                  'success',
                  showTables
                    ? t('checkout:posFlow.toast.productAddedToTable', {
                        name,
                        table: activeTableId,
                      })
                    : t('checkout:posFlow.toast.baseProductAdded', { name }),
                  2000
                );
              }}
            />
            {profileId === 'mobile-services' ? (
              <MobileServiceRoutePanel
                customerName={saleCustomer?.name}
                customerId={saleCustomer?.id}
              />
            ) : null}
            {profileId === 'beherbergung' ? (
              <RoomPicker
                customerName={saleCustomer?.name}
                customerId={saleCustomer?.id}
              />
            ) : null}
            {profileId === 'beherbergung' ? (
              <FolioChargeBar
                amount={summaryTotals.grandTotalGross}
                customerId={saleCustomer?.id ?? null}
                description={
                  (currentCart?.items ?? [])
                    .filter((item) => (item.qty ?? 0) > 0 && item.productName)
                    .map((item) => `${item.qty}× ${item.productName}`)
                    .join(', ')
                    .slice(0, 255) || undefined
                }
                onCharged={() => {
                  if (!activeTableId) return;
                  void clearCart(activeTableId).catch(() => undefined);
                }}
              />
            ) : null}

            {splitLayout ? null : tablePane}

            <IfVerticalFeature feature="ticketScan">
              <TicketSeatBoard
                onError={(notice) =>
                  addToast(
                    'error',
                    ticketSeatToastMessage(t, notice),
                    3000,
                  )
                }
              />
              <View style={styles.verticalFieldSection}>
                <View style={styles.ticketToggleRow}>
                  <Text style={styles.ticketToggleLabel}>
                    {t('verticalProfiles:screens.tickets.generateToggle')}
                  </Text>
                  <Switch
                    value={generateTickets}
                    onValueChange={setGenerateTickets}
                    accessibilityLabel={t('verticalProfiles:screens.tickets.generateToggle')}
                  />
                </View>
              </View>
            </IfVerticalFeature>

            <IfVerticalFeature feature="imeiTracking">
              <View style={styles.verticalFieldSection}>
                <DynamicField
                  name="imei"
                  entity="product"
                  value={imeiValue}
                  onChangeText={setImeiValue}
                  autoCapitalize="characters"
                />
              </View>
            </IfVerticalFeature>

            {/* Step 2: Category – flow: Tisch → Kategorie → Produkte → Zusammenfassung */}
            <View style={styles.categorySection}>
              <View style={styles.categoryHeaderRow}>
                <SectionHeader step="2" title={t('checkout:posFlow.section.category')} />
                <GastroExtraButton />
                <ProductBarcodeScan
                  enabled={posFeatures.barcodeScan === true}
                  scanBlocked={pendingVariantProduct != null}
                  onProduct={onAddProductGuarded}
                  onNotify={(kind, message) => addToast(kind, message, 3000)}
                />
              </View>
              <CategoryFilter
                categories={categories}
                selectedCategoryId={selectedCategoryId}
                onCategoryChange={handleCategoryChange}
              />
            </View>
          </>
        }
        ListFooterComponent={
          splitLayout ? <View style={{ height: footerBottomPadding }} /> : orderPane
        }
      />
        </View>
      </View>
      )}
    </View>
    </CashRegisterStylesContext.Provider>
  );
}

function createCashRegisterStyles(theme: SoftPalette) {
  return StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: theme.bgPrimary,
  },
  outageBannerText: {
    backgroundColor: '#7A1F1F',
    color: '#FFFFFF',
    paddingVertical: 8,
    paddingHorizontal: 12,
    fontWeight: '700',
    textAlign: 'center',
  },
  manualSaleButton: {
    minHeight: 44,
    backgroundColor: '#1F4B2E',
    alignItems: 'center',
    justifyContent: 'center',
  },
  manualSaleButtonText: {
    color: '#FFFFFF',
    fontWeight: '700',
  },
  stackFill: {
    flex: 1,
    minHeight: 0,
  },
  splitRow: {
    flex: 1,
    flexDirection: 'row',
    alignItems: 'stretch',
    minHeight: 0,
  },
  splitRowReverse: {
    flexDirection: 'row-reverse',
  },
  splitCartColumn: {
    minHeight: 0,
    flexDirection: 'column',
    borderRightWidth: 1,
    borderRightColor: theme.borderLight,
    backgroundColor: theme.bgCard,
  },
  splitCartColumnOnRight: {
    borderRightWidth: 0,
    borderLeftWidth: 1,
    borderLeftColor: theme.borderLight,
  },
  splitTablesBand: {
    flexGrow: 0,
    flexShrink: 0,
    minHeight: 0,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
    backgroundColor: theme.bgCard,
  },
  splitOrderPane: {
    flex: 1,
    minHeight: 240,
    minWidth: 0,
  },
  splitCatalogColumn: {
    flex: 1,
    minWidth: 300,
    minHeight: 0,
  },
  summaryBlockPinned: {
    flex: 1,
    flexDirection: 'column',
    minHeight: 0,
    marginTop: 0,
    marginHorizontal: 0,
    marginBottom: 0,
    borderRadius: 0,
    borderWidth: 0,
    elevation: 0,
    shadowOpacity: 0,
  },
  summaryScrollClip: {
    flexGrow: 1,
    flexShrink: 1,
    flexBasis: 0,
    minHeight: 0,
    overflow: 'hidden',
  },
  summaryScroll: {
    flex: 1,
    minHeight: 0,
  },
  summaryScrollContent: {
    flexGrow: 1,
  },
  checkoutDock: {
    marginTop: 'auto',
    flexShrink: 0,
    zIndex: 2,
    backgroundColor: theme.bgCard,
  },
  checkoutDockPinned: {
    position: 'absolute',
    left: 0,
    right: 0,
    bottom: 0,
  },

  tableOpsRow: {
    flexDirection: 'row',
    gap: SoftSpacing.sm,
    marginBottom: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.xs,
  },
  tableOpsBtn: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: 4,
    paddingVertical: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.sm,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.border,
    backgroundColor: theme.bgCard,
  },
  tableOpsBtnText: {
    fontSize: 13,
    fontWeight: '600',
    color: theme.accent,
  },
  tableNotice: {
    marginHorizontal: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    padding: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.border,
    gap: SoftSpacing.sm,
  },
  tableNoticeText: {
    fontSize: 14,
    lineHeight: 20,
    color: theme.textPrimary,
  },
  tableNoticeButton: {
    alignSelf: 'flex-start',
    minHeight: 44,
    paddingHorizontal: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    backgroundColor: theme.accent,
    alignItems: 'center',
    justifyContent: 'center',
  },
  tableNoticeButtonText: {
    color: '#FFFFFF',
    fontSize: 14,
    fontWeight: '700',
  },
  categoryHeaderRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    gap: SoftSpacing.sm,
  },
  categorySection: {
    backgroundColor: theme.bgCard,
    paddingVertical: SoftSpacing.md,
    paddingHorizontal: SoftSpacing.md,
    marginBottom: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  sectionTitleRow: {
    flexDirection: 'row',
    alignItems: 'baseline',
    gap: SoftSpacing.xs,
    marginBottom: Space8[1],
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
  summaryBlock: {
    backgroundColor: theme.bgCard,
    marginTop: SoftSpacing.md,
    marginHorizontal: SoftSpacing.sm,
    marginBottom: SoftSpacing.lg,
    borderRadius: SoftRadius.md,
    borderWidth: 1,
    borderColor: theme.borderLight,
    overflow: 'hidden',
    ...SoftShadows.sm,
  },
  verticalFieldSection: {
    backgroundColor: theme.bgCard,
    paddingHorizontal: SoftSpacing.md,
    paddingTop: SoftSpacing.md,
  },
  ticketToggleRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'space-between',
    paddingBottom: SoftSpacing.sm,
  },
  ticketToggleLabel: {
    ...SoftTypography.body,
    color: theme.textPrimary,
    flex: 1,
    paddingRight: SoftSpacing.md,
  },
  summaryBlockHeader: {
    flexDirection: 'row',
    alignItems: 'center',
    gap: SoftSpacing.xs,
    paddingHorizontal: SoftSpacing.md,
    paddingTop: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  summaryBlockTitle: {
    ...SoftTypography.h2,
    color: theme.textPrimary,
    flex: 1,
  },
  criticalStrip: {
    paddingHorizontal: SoftSpacing.md,
    paddingBottom: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  criticalStripText: {
    ...SoftTypography.label,
    color: theme.textSecondary,
  },
  personalStrip: {
    flexDirection: 'row',
    alignItems: 'center',
    flexWrap: 'wrap',
    gap: SoftSpacing.sm,
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.sm,
    borderBottomWidth: 1,
    borderBottomColor: theme.borderLight,
  },
  personalLabel: {
    ...SoftTypography.label,
    color: theme.textSecondary,
  },
  personalValue: {
    flex: 1,
    minWidth: 60,
    ...SoftTypography.bodySmall,
    color: theme.textPrimary,
  },
  personalBtn: {
    paddingHorizontal: SoftSpacing.sm,
    paddingVertical: 4,
  },
  personalBtnText: {
    ...SoftTypography.label,
    color: theme.accent,
  },
  personalSetzenBtn: {
    paddingHorizontal: SoftSpacing.md,
    paddingVertical: SoftSpacing.xs,
    borderWidth: 1,
    borderColor: theme.accent,
    borderRadius: SoftRadius.sm,
  },
  personalSetzenText: {
    ...SoftTypography.label,
    color: theme.accent,
  },
  benefitBadge: {
    ...SoftTypography.caption,
    color: theme.textSecondary,
  },
  kitchenSendBtn: {
    marginHorizontal: SoftSpacing.md,
    marginTop: SoftSpacing.sm,
    backgroundColor: theme.bgCard,
    borderWidth: 1,
    borderColor: theme.accent,
    borderRadius: SoftRadius.md,
    paddingVertical: SoftSpacing.sm,
    alignItems: 'center',
  },
  kitchenSendText: {
    color: theme.accentDark,
    fontWeight: '600',
  },
});
}
