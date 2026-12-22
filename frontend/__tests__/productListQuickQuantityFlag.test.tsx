import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';

import { ProductList } from '../components/ProductList';
import { changeLanguage } from '../i18n';
import type { Product } from '../services/api/productService';

const mockUseFeatureFlag = jest.fn<(name: string) => boolean>();

jest.mock('../hooks/useFeatureFlag', () => ({
  POS_FEATURE_FLAG_ENABLE_QUICK_QUANTITY: 'EnableQuickQuantity',
  useFeatureFlag: (name: string) => mockUseFeatureFlag(name),
}));

jest.mock('../components/ProductGridCard', () => {
  const React = require('react') as typeof import('react');
  const { Pressable, Text } = require('react-native') as typeof import('react-native');
  return {
    ProductGridCard: ({
      product,
      onLongPressProduct,
    }: {
      product: { id: string; name: string };
      onLongPressProduct?: (product: { id: string; name: string }) => void;
    }) =>
      React.createElement(
        Pressable,
        {
          testID: `product-grid-card-${product.id}`,
          onLongPress: onLongPressProduct ? () => onLongPressProduct(product) : undefined,
        },
        React.createElement(Text, null, product.name),
        React.createElement(
          Text,
          { testID: `quick-qty-${product.id}` },
          onLongPressProduct ? 'long-press-on' : 'long-press-off'
        )
      ),
  };
});

jest.mock('../components/ProductRow', () => ({
  ProductRow: () => null,
}));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

const coffee = {
  id: 'p-kaffee',
  name: 'Kaffee',
  price: 3.5,
} as Product;

const catalogProducts = [coffee];

const mockCatalog = {
  products: catalogProducts,
  categories: [] as { id: string; name: string }[],
  loading: false,
  error: null as string | null,
  initialized: true,
  refreshData: jest.fn(async () => undefined),
  searchProducts: jest.fn(() => catalogProducts),
  getProductsByCategory: jest.fn(() => catalogProducts),
  loadProducts: jest.fn(),
  loadCategories: jest.fn(),
};

jest.mock('../hooks/useProductsUnified', () => ({
  useProductsUnified: () => mockCatalog,
}));

const mockPosChrome = {
  cartPosition: 'left' as const,
  hiddenCategories: [] as string[],
  quickCashButtons: [10, 20, 50],
  categoryOrder: [] as string[],
  tableCount: 10,
  tableNames: [] as string[],
  favoriteProductIds: [] as string[],
  tipOptions: [5, 10, 15],
};

jest.mock('../contexts/VerticalProfileContext', () => ({
  useVerticalProfileContext: () => ({
    posChrome: mockPosChrome,
  }),
}));

describe('ProductList quick quantity flag', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockUseFeatureFlag.mockReset();
  });

  it('does not pass long-press when EnableQuickQuantity is false', async () => {
    mockUseFeatureFlag.mockReturnValue(false);
    await render(
      <ProductList onAddProduct={jest.fn()} onLongPressProduct={jest.fn()} />
    );
    expect(await screen.findByTestId('quick-qty-p-kaffee')).toHaveTextContent('long-press-off');
  });

  it('passes long-press when EnableQuickQuantity is true', async () => {
    mockUseFeatureFlag.mockReturnValue(true);
    await render(
      <ProductList onAddProduct={jest.fn()} onLongPressProduct={jest.fn()} />
    );
    expect(await screen.findByTestId('quick-qty-p-kaffee')).toHaveTextContent('long-press-on');
    expect(mockUseFeatureFlag).toHaveBeenCalledWith('EnableQuickQuantity');
  });
});
