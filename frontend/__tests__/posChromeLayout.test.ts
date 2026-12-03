import { posSplitDirection, posSplitTestId } from '../utils/posChromeLayout';

describe('POS cart position', () => {
  it('keeps the cart on the left by default', () => {
    expect(posSplitDirection('left')).toBe('row');
    expect(posSplitTestId(true, 'left')).toBe('pos-split-layout');
  });

  it('parks the cart on the right when the tenant asks for it', () => {
    expect(posSplitDirection('right')).toBe('row-reverse');
    expect(posSplitTestId(true, 'right')).toBe('pos-split-layout-cart-right');
  });

  it('stacks on a phone regardless of cart side', () => {
    expect(posSplitTestId(false, 'right')).toBe('pos-stack-layout');
  });
});
