import { beforeAll, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render } from '@testing-library/react-native';
import React from 'react';

import { ManualSaleForm } from '../components/ManualSaleForm';
import { changeLanguage } from '../i18n';
import { canOpenManualSale } from '../utils/manualSaleAccess';

describe('manual sale entry', () => {
  beforeAll(async () => {
    await changeLanguage('de');
  });

  it('shows Manuelle Erfassung for an outage or a manager', () => {
    expect(canOpenManualSale(true, 'Cashier')).toBe(true);
    expect(canOpenManualSale(false, 'Cashier')).toBe(false);
    expect(canOpenManualSale(false, 'Manager')).toBe(true);
    expect(canOpenManualSale(false, 'Cashier', ['SuperAdmin'])).toBe(true);
  });

  it('submits the paper receipt and shows the new receipt number', async () => {
    const onSubmit = jest.fn();
    const view = await render(
      <ManualSaleForm
        visible
        products={[{ id: 'p1', name: 'Schnitzel' }]}
        defaultSaleDate="2026-03-02"
        onClose={() => undefined}
        onSubmit={onSubmit}
      />
    );

    expect(view.getByText('Manuelle Erfassung')).toBeTruthy();
    await fireEvent.press(view.getByTestId('manual-sale-product-p1'));
    await fireEvent.changeText(view.getByTestId('manual-sale-quantity'), '2');
    await fireEvent.press(view.getByTestId('manual-sale-card'));
    await fireEvent.changeText(view.getByTestId('manual-sale-paper-number'), 'PAPIER-17');
    await fireEvent.press(view.getByTestId('manual-sale-submit'));

    expect(onSubmit).toHaveBeenCalledWith({
      productId: 'p1',
      quantity: 2,
      paymentMethod: 'card',
      manualReceiptNumber: 'PAPIER-17',
      saleDate: '2026-03-02',
      notes: '',
    });

    await view.rerender(
      <ManualSaleForm
        visible
        products={[{ id: 'p1', name: 'Schnitzel' }]}
        defaultSaleDate="2026-03-02"
        successMessage="Beleg R-100 erfasst."
        onClose={() => undefined}
        onSubmit={onSubmit}
      />
    );
    expect(view.getByText('Beleg R-100 erfasst.')).toBeTruthy();
  });
});
