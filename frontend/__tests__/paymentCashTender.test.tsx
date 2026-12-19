import { afterEach, describe, expect, it, jest } from '@jest/globals';
import { cleanup, fireEvent, render, screen } from '@testing-library/react-native';
import React from 'react';

import { PaymentCashTender } from '../components/PaymentCashTender';
import { cashTenderPresets } from '../utils/posSplitPayment';

const labels = {
  receivedLabel: 'Erhaltener Betrag',
  receivedA11y: 'Erhaltener Betrag in Euro',
  placeholder: '0,00',
  optionalHint: 'Optional',
  belowTotalMessage: 'zu niedrig',
  changeLabel: 'Wechselgeld:',
  exactLabel: 'Exakt',
};

afterEach(() => {
  cleanup();
});

async function renderTender(
  overrides: Partial<React.ComponentProps<typeof PaymentCashTender>> = {}
) {
  const onPresetPress = jest.fn();
  const onExactPress = jest.fn();
  await render(
    <PaymentCashTender
      presets={cashTenderPresets([10, 20, 50])}
      exactAmount={15}
      amountReceived=""
      onAmountChange={jest.fn()}
      onPresetPress={onPresetPress}
      onExactPress={onExactPress}
      changeAmount={null}
      insufficient={false}
      disabled={false}
      {...labels}
      {...overrides}
    />
  );
  return { onPresetPress, onExactPress };
}

describe('PaymentCashTender', () => {
  it.each([10, 20, 50, 100])('sets the cash amount from the %s euro button', async (amount) => {
    const { onPresetPress } = await renderTender();
    fireEvent.press(screen.getByTestId(`payment-quick-amount-${amount}`));
    expect(onPresetPress).toHaveBeenCalledWith(amount);
  });

  it('sets the exact total and shows Wechselgeld when the tender is higher', async () => {
    const { onExactPress } = await renderTender({
      amountReceived: '20',
      changeAmount: 5,
    });

    fireEvent.press(screen.getByTestId('payment-quick-amount-exact'));
    expect(onExactPress).toHaveBeenCalledTimes(1);
    expect(screen.getByTestId('payment-wechselgeld')).toBeTruthy();
    expect(screen.getByText(/Wechselgeld:/)).toBeTruthy();
    expect(screen.getByText(/5,00/)).toBeTruthy();
  });
});
