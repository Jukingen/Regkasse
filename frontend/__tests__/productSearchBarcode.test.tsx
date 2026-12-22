import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import React from 'react';

import AdvancedProductSearch from '../components/AdvancedProductSearch';
import QuickProductSearch from '../components/QuickProductSearch';
import { ThemeProvider } from '../contexts/ThemeContext';
import { changeLanguage } from '../i18n';
import type { Product } from '../services/api/productService';

const mockGetByBarcode = jest.fn<(barcode: string) => Promise<unknown>>();
const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_BARCODE_SCAN: 'EnableBarcodeScan',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

jest.mock('../services/api/productService', () => ({
  getProductByBarcode: (barcode: string) => mockGetByBarcode(barcode),
}));

jest.mock('../components/BarcodeScannerModal', () => {
  const React = require('react');
  const { Pressable, Text } = require('react-native');
  return {
    BarcodeScannerModal: (props: {
      visible: boolean;
      mode?: string;
      onScan: (code: string) => void;
    }) =>
      React.createElement(
        Pressable,
        {
          accessibilityLabel: props.visible ? `scanner-${props.mode}` : 'scanner-closed',
          onPress: () => props.onScan('4001234567890'),
        },
        React.createElement(Text, null, props.visible ? props.mode : 'closed')
      ),
  };
});

const milk: Product = {
  id: 'p-milk',
  name: 'Milch',
  price: 1.49,
  stockQuantity: 10,
  minStockLevel: 1,
  unit: 'Stk',
  barcode: '4001234567890',
  category: 'Molkerei',
  taxType: 'Reduced',
  isActive: true,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  cost: 0.8,
  taxRate: 10,
  isFiscalCompliant: true,
  isTaxable: true,
  rksvProductType: 'Reduced',
};

describe('product search barcode scan', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockGetByBarcode.mockReset();
    mockUseFeatureFlag.mockReset();
    mockUseFeatureFlag.mockReturnValue(true);
  });

  it('adds the scanned product to the cart from QuickProductSearch', async () => {
    const onProductSelect = jest.fn();
    await render(
      <ThemeProvider>
        <QuickProductSearch products={[milk]} onProductSelect={onProductSelect} />
      </ThemeProvider>
    );

    fireEvent.press(screen.getByTestId('product-search-barcode-scan'));
    fireEvent.press(await screen.findByLabelText('scanner-product'));

    await waitFor(() => {
      expect(onProductSelect).toHaveBeenCalledWith(expect.objectContaining({ id: 'p-milk' }));
    });
    expect(mockGetByBarcode).not.toHaveBeenCalled();
  });

  it('adds the scanned product to the cart from AdvancedProductSearch', async () => {
    const onProductSelect = jest.fn();
    await render(
      <ThemeProvider>
        <AdvancedProductSearch
          products={[milk]}
          onProductSelect={onProductSelect}
          onSearch={jest.fn()}
          onFilterChange={jest.fn()}
        />
      </ThemeProvider>
    );

    fireEvent.press(screen.getByTestId('product-search-barcode-scan'));
    fireEvent.press(await screen.findByLabelText('scanner-product'));

    await waitFor(() => {
      expect(onProductSelect).toHaveBeenCalledWith(expect.objectContaining({ id: 'p-milk' }));
    });
  });

  it('shows Produkt nicht gefunden when the barcode is unknown', async () => {
    mockGetByBarcode.mockRejectedValue({
      response: { status: 404, data: { code: 'BARCODE_NOT_FOUND' } },
    });
    const onProductSelect = jest.fn();
    await render(
      <ThemeProvider>
        <QuickProductSearch products={[]} onProductSelect={onProductSelect} />
      </ThemeProvider>
    );

    fireEvent.press(screen.getByTestId('product-search-barcode-scan'));
    fireEvent.press(await screen.findByLabelText('scanner-product'));

    await waitFor(() => {
      expect(screen.getByText('Produkt nicht gefunden')).toBeTruthy();
    });
    expect(onProductSelect).not.toHaveBeenCalled();
  });

  it('hides the search barcode button when EnableBarcodeScan is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    await render(
      <ThemeProvider>
        <QuickProductSearch products={[milk]} onProductSelect={jest.fn()} />
      </ThemeProvider>
    );
    expect(screen.queryByTestId('product-search-barcode-scan')).toBeNull();
  });

  it('shows the search barcode button when EnableBarcodeScan is true', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await render(
      <ThemeProvider>
        <QuickProductSearch products={[milk]} onProductSelect={jest.fn()} />
      </ThemeProvider>
    );
    expect(screen.getByTestId('product-search-barcode-scan')).toBeTruthy();
    expect(mockUseFeatureFlag).toHaveBeenCalledWith('EnableBarcodeScan');
  });
});
