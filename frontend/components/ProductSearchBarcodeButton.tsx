import React, { useCallback, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Pressable, StyleSheet, Text } from 'react-native';

import { BarcodeScannerModal } from './BarcodeScannerModal';
import { SoftColors, SoftPosUi, SoftRadius, SoftSpacing } from '../constants/SoftTheme';
import { getProductByBarcode, type Product } from '../services/api/productService';
import {
  POS_FEATURE_FLAG_ENABLE_BARCODE_SCAN,
  useFeatureFlag,
} from '../hooks/useFeatureFlag';

type ProductSearchBarcodeButtonProps = {
  products: readonly Product[];
  onProduct: (product: Product) => void;
  onNotFound: () => void;
};

function findLocalProduct(products: readonly Product[], barcode: string): Product | undefined {
  const needle = barcode.trim();
  if (!needle) return undefined;
  return products.find((product) => (product.barcode ?? '').trim() === needle);
}

function isBarcodeNotFound(error: unknown): boolean {
  const response = (error as { response?: { status?: number; data?: { code?: string } } } | null)
    ?.response;
  if (response?.status === 404) return true;
  return error instanceof Error && error.message === 'PRODUCT_NOT_FOUND';
}

/**
 * Product-search barcode action. Reuses BarcodeScannerModal in product mode.
 * Local catalog match wins; otherwise GET /api/pos/products/by-barcode/{barcode}.
 */
export function ProductSearchBarcodeButton({
  products,
  onProduct,
  onNotFound,
}: ProductSearchBarcodeButtonProps) {
  const { t } = useTranslation(['products', 'verticalProfiles']);
  const barcodeScanEnabled = useFeatureFlag(POS_FEATURE_FLAG_ENABLE_BARCODE_SCAN);
  const [open, setOpen] = useState(false);

  const handleScan = useCallback(
    (code: string) => {
      const local = findLocalProduct(products, code);
      if (local) {
        onProduct(local);
        return;
      }
      void (async () => {
        try {
          const product = await getProductByBarcode(code);
          onProduct(product);
        } catch (error) {
          if (isBarcodeNotFound(error)) {
            onNotFound();
            return;
          }
          onNotFound();
        }
      })();
    },
    [onNotFound, onProduct, products]
  );

  if (!barcodeScanEnabled) return null;

  return (
    <>
      <Pressable
        testID="product-search-barcode-scan"
        onPress={() => setOpen(true)}
        style={styles.button}
        accessibilityRole="button"
        accessibilityLabel={t('products:scanBarcode')}>
        <Text style={styles.buttonText}>{t('products:scanBarcode')}</Text>
      </Pressable>
      <BarcodeScannerModal
        visible={open}
        mode="product"
        title={t('verticalProfiles:screens.barcode.scanProductTitle')}
        onClose={() => setOpen(false)}
        onScan={handleScan}
      />
    </>
  );
}

const styles = StyleSheet.create({
  button: {
    minHeight: SoftPosUi.touchTargetMin,
    paddingHorizontal: SoftSpacing.md,
    borderRadius: SoftRadius.md,
    backgroundColor: SoftColors.accentDark,
    alignItems: 'center',
    justifyContent: 'center',
  },
  buttonText: {
    color: SoftColors.textInverse,
    fontWeight: '600',
  },
});
