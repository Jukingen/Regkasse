import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { render, screen } from '@testing-library/react-native';
import React from 'react';
import { Text } from 'react-native';

import { catalogGridColumns, catalogGridItemWidth, ProductList } from '../components/ProductList';
import { changeLanguage } from '../i18n';

jest.mock('../components/ProductGridCard', () => ({
  ProductGridCard: () => null,
}));

jest.mock('../components/ProductRow', () => ({
  ProductRow: () => null,
}));

jest.mock('../src/components/common/WaveLoader', () => ({
  WaveLoader: () => null,
}));

const mockCatalog = {
  products: [] as { id: string; name: string }[],
  categories: [] as { id: string; name: string }[],
  loading: false,
  error: null as string | null,
  initialized: false,
  refreshData: jest.fn(async () => undefined),
  searchProducts: jest.fn(() => []),
  getProductsByCategory: jest.fn(() => []),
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

describe('catalogGridItemWidth', () => {
  it('splits the catalog pane into equal columns', () => {
    expect(catalogGridItemWidth(900, 3, 16)).toBe(289);
    expect(catalogGridItemWidth(0, 3, 16)).toBe(0);
    expect(catalogGridItemWidth(300, 2, 16)).toBe(134);
  });

  it('adds columns on a wide catalog so product photos stay near 220px', () => {
    expect(catalogGridColumns(0, true)).toBe(3);
    expect(catalogGridColumns(500, false)).toBe(2);
    expect(catalogGridColumns(700, true)).toBe(3);
    expect(catalogGridColumns(1100, true)).toBe(5);
    expect(catalogGridColumns(1600, true)).toBe(6);
  });
});

describe('ProductList catalog error', () => {
  beforeEach(async () => {
    await changeLanguage('de');
    mockCatalog.error = 'Failed to load catalog';
    mockCatalog.products = [];
    mockCatalog.loading = false;
    mockPosChrome.favoriteProductIds = [];
  });

  it('pins catalog favorites and skips ids that are not in the catalog', async () => {
    mockCatalog.error = null;
    mockCatalog.products = [
      { id: 'cola', name: 'Cola' },
      { id: 'water', name: 'Wasser' },
    ];
    mockPosChrome.favoriteProductIds = ['missing', 'cola'];

    await render(<ProductList />);

    expect(await screen.findByText('Beliebte Produkte')).toBeTruthy();
    expect(screen.getByText('Cola')).toBeTruthy();
    expect(screen.queryByText('Wasser')).toBeNull();
    expect(screen.queryByText('missing')).toBeNull();
  });

  it('keeps the category header visible when the catalog request fails', async () => {
    await render(
      <ProductList
        ListHeaderComponent={<Text>Kategorie</Text>}
      />
    );

    expect(screen.getByText('Kategorie')).toBeTruthy();
    expect(screen.getByTestId('pos-catalog-error')).toBeTruthy();
    expect(screen.getByText('Failed to load catalog')).toBeTruthy();
    expect(screen.getByText('Produkte')).toBeTruthy();
  });

  it('shows a skeleton while the catalog is loading and still empty', async () => {
    mockCatalog.error = null;
    mockCatalog.loading = true;
    mockCatalog.products = [];

    await render(<ProductList />);

    expect(screen.getByTestId('pos-product-skeleton')).toBeTruthy();
  });
});
