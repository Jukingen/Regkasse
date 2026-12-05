import { beforeAll, describe, expect, it, jest } from '@jest/globals';
import { fireEvent, render } from '@testing-library/react-native';
import React from 'react';

import { TipSelection } from '../components/TipSelection';
import { changeLanguage } from '../i18n';
import { attachTipToPaymentRequest, buildTipLine } from '../utils/posTip';

async function renderTips(props: Partial<React.ComponentProps<typeof TipSelection>> = {}) {
  const onSelectPercent = jest.fn();
  const onCustomText = jest.fn();
  const view = await render(
    <TipSelection
      options={[5, 10, 15]}
      baseAmount={40}
      selectedPercent={null}
      customText=""
      onSelectPercent={onSelectPercent}
      onCustomText={onCustomText}
      {...props}
    />
  );
  return { onSelectPercent, onCustomText, view };
}

describe('tip selection', () => {
  beforeAll(async () => {
    await changeLanguage('de');
  });

  it('shows the tenant percentages and records a 10 percent choice', async () => {
    const { view, onSelectPercent, onCustomText } = await renderTips();
    expect(view.getByText('Trinkgeld')).toBeTruthy();
    expect(view.getByText('5 %')).toBeTruthy();
    expect(view.getByText('10 %')).toBeTruthy();
    expect(view.getByText('15 %')).toBeTruthy();
    expect(view.queryByTestId('tip-line')).toBeNull();

    fireEvent.press(view.getByTestId('tip-percent-10'));
    expect(onSelectPercent).toHaveBeenCalledWith(10);
    expect(onCustomText).toHaveBeenCalledWith('');
  });

  it('highlights Kein Trinkgeld when no tip is selected', async () => {
    const { view } = await renderTips({ selectedPercent: null, customText: '' });
    const none = view.getByTestId('tip-none');
    const style = Array.isArray(none.props.style)
      ? Object.assign({}, ...none.props.style.filter(Boolean))
      : none.props.style;
    expect(none.props.accessibilityState?.selected).toBe(true);
    expect(style.borderColor).toBeTruthy();
  });

  it('keeps tip controls at least 44dp tall for touch targets', async () => {
    const { view } = await renderTips();
    const percent = view.getByTestId('tip-percent-5');
    const custom = view.getByTestId('tip-custom');
    const percentStyle = Array.isArray(percent.props.style)
      ? Object.assign({}, ...percent.props.style.filter(Boolean))
      : percent.props.style;
    const customStyle = Array.isArray(custom.props.style)
      ? Object.assign({}, ...custom.props.style.filter(Boolean))
      : custom.props.style;
    expect(percentStyle.minHeight).toBeGreaterThanOrEqual(44);
    expect(percentStyle.minWidth).toBeGreaterThanOrEqual(44);
    expect(customStyle.minHeight).toBeGreaterThanOrEqual(44);
    expect(customStyle.paddingVertical).toBeGreaterThanOrEqual(12);
  });

  it('shows a Trinkgeld line for 10 percent of the bill', async () => {
    const { view } = await renderTips({ selectedPercent: 10 });
    expect(view.getByTestId('tip-line')).toBeTruthy();
    expect(view.getByText(/4,00/)).toBeTruthy();
    expect(buildTipLine(4)).toEqual({
      name: 'Trinkgeld',
      quantity: 1,
      unitPrice: 4,
      taxType: 'zerorate',
    });
  });

  it('uses a custom euro amount and puts that tip on the payment request', async () => {
    const { view, onCustomText, onSelectPercent } = await renderTips({ customText: '2.50' });
    expect(view.getByText(/2,50/)).toBeTruthy();
    fireEvent.changeText(view.getByTestId('tip-custom'), '3.00');
    expect(onCustomText).toHaveBeenCalledWith('3.00');
    expect(onSelectPercent).toHaveBeenCalledWith(null);

    const request = attachTipToPaymentRequest(
      {
        items: [{ productId: 'coffee', quantity: 1, taxType: 'reduced' as const }],
        notes: 'Tisch 1',
        totalAmount: 40,
      },
      2.5,
    );

    expect(request.tipAmount).toBe(2.5);
    expect(request.notes).toBe('Tisch 1\nTrinkgeld: 2.50');
    expect(request.items).toEqual([{ productId: 'coffee', quantity: 1, taxType: 'reduced' }]);
    expect(request.totalAmount).toBe(40);
  });

  it('offers a control that clears the tip', async () => {
    const { view, onSelectPercent, onCustomText } = await renderTips({ selectedPercent: 10 });
    expect(view.getByTestId('tip-line')).toBeTruthy();
    fireEvent.press(view.getByTestId('tip-none'));
    expect(onSelectPercent).toHaveBeenCalledWith(null);
    expect(onCustomText).toHaveBeenCalledWith('');
  });
});
