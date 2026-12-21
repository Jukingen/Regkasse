import { beforeEach, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render, screen, userEvent } from '@testing-library/react-native';
import React, { useState } from 'react';

import { ProductGridCard } from '../components/ProductGridCard';
import { QuickQuantitySheet } from '../components/QuickQuantitySheet';
import { changeLanguage } from '../i18n';
import type { Product } from '../services/api/productService';
import { formatPrice } from '../utils/formatPrice';

jest.mock('../components/ModifierOptionChips', () => ({
  ModifierOptionChips: () => null,
}));

const coffee: Product = {
  id: 'p-kaffee',
  name: 'Kaffee',
  price: 3.5,
  stockQuantity: 10,
  minStockLevel: 1,
  unit: 'Stk',
  category: 'Getränke',
  taxType: 'Reduced',
  isActive: true,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  cost: 1.2,
  taxRate: 10,
  isFiscalCompliant: true,
  isTaxable: true,
  rksvProductType: 'Reduced',
};

function QuickQuantityHarness({
  addItem,
}: {
  addItem: (product: Product, quantity: number) => void;
}) {
  const [sheetProduct, setSheetProduct] = useState<Product | null>(null);

  return (
    <>
      <ProductGridCard
        product={coffee}
        pendingModifiers={[]}
        onAdd={(product) => {
          addItem(product, 1);
        }}
        onLongPressProduct={(product) => {
          setSheetProduct(product);
        }}
      />
      <QuickQuantitySheet
        visible={sheetProduct != null}
        product={sheetProduct}
        onClose={() => {
          setSheetProduct(null);
        }}
        onConfirm={(quantity) => {
          if (sheetProduct) addItem(sheetProduct, quantity);
          setSheetProduct(null);
        }}
      />
    </>
  );
}

describe('POS quick quantity add', () => {
  beforeEach(async () => {
    await changeLanguage('de');
  });

  it('opens the quantity modal on long-press and adds the selected quantity', async () => {
    const addItem = jest.fn();
    const user = userEvent.setup();
    await render(<QuickQuantityHarness addItem={addItem} />);

    await user.longPress(screen.getByTestId('product-grid-card-p-kaffee'));

    expect(screen.getByTestId('quick-quantity-sheet')).toBeTruthy();
    expect(screen.getByText('Menge wählen')).toBeTruthy();
    expect(addItem).not.toHaveBeenCalled();

    await fireEvent.press(screen.getByTestId('quick-quantity-option-5'));
    await fireEvent.press(screen.getByTestId('quick-quantity-add'));

    expect(addItem).toHaveBeenCalledTimes(1);
    expect(addItem).toHaveBeenCalledWith(coffee, 5);
    expect(screen.queryByTestId('quick-quantity-sheet')).toBeNull();
  });

  it('still adds one item on a single tap', async () => {
    const addItem = jest.fn();
    await render(<QuickQuantityHarness addItem={addItem} />);

    await fireEvent.press(screen.getByTestId('product-grid-card-p-kaffee'));

    expect(addItem).toHaveBeenCalledTimes(1);
    expect(addItem).toHaveBeenCalledWith(coffee, 1);
    expect(screen.queryByTestId('quick-quantity-sheet')).toBeNull();
  });

  it('closes the modal on cancel without adding', async () => {
    const addItem = jest.fn();
    const user = userEvent.setup();
    await render(<QuickQuantityHarness addItem={addItem} />);

    await user.longPress(screen.getByTestId('product-grid-card-p-kaffee'));
    expect(screen.getByTestId('quick-quantity-sheet')).toBeTruthy();

    await fireEvent.press(screen.getByTestId('quick-quantity-cancel'));

    expect(addItem).not.toHaveBeenCalled();
    expect(screen.queryByTestId('quick-quantity-sheet')).toBeNull();
  });

  it('shows the product name and price in the modal', async () => {
    const addItem = jest.fn();
    const user = userEvent.setup();
    await render(<QuickQuantityHarness addItem={addItem} />);

    await user.longPress(screen.getByTestId('product-grid-card-p-kaffee'));

    expect(screen.getByTestId('quick-quantity-product-name')).toHaveTextContent('Kaffee');
    expect(screen.getByTestId('quick-quantity-product-price')).toHaveTextContent(
      formatPrice(coffee.price)
    );
  });
});
