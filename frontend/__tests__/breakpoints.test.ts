import { describe, expect, it } from '@jest/globals';

import {
  Breakpoints,
  isPosSplitLayout,
  POS_SPLIT_CART_WIDTH,
  POS_SPLIT_CART_WIDTH_NARROW,
  POS_SPLIT_MIN_HEIGHT,
  posSplitCartColumnSize,
  posSplitTablesPaneMaxHeight,
} from '../constants/breakpoints';

describe('isPosSplitLayout', () => {
  it('keeps phones on the stacked cash-register layout', () => {
    expect(isPosSplitLayout(0, 800)).toBe(false);
    expect(isPosSplitLayout(Breakpoints.lg - 1, 800)).toBe(false);
  });

  it('uses the split cash-register layout from the tablet breakpoint up', () => {
    expect(isPosSplitLayout(Breakpoints.lg, POS_SPLIT_MIN_HEIGHT)).toBe(true);
    expect(isPosSplitLayout(1280, 900)).toBe(true);
  });

  it('keeps phone landscape stacked even when width is tablet-wide', () => {
    // iPhone 15 landscape ≈ 844×390
    expect(isPosSplitLayout(844, 390)).toBe(false);
    expect(isPosSplitLayout(Breakpoints.lg, POS_SPLIT_MIN_HEIGHT - 1)).toBe(false);
  });

  it('defaults a missing height to tall so width-only callers still split on tablets', () => {
    expect(isPosSplitLayout(Breakpoints.lg)).toBe(true);
  });
});

describe('posSplitTablesPaneMaxHeight', () => {
  it('keeps a short wrap pane for ten or fewer tables', () => {
    expect(posSplitTablesPaneMaxHeight(10)).toBe(128);
  });

  it('grows the pane for the two-row strip and range label', () => {
    expect(posSplitTablesPaneMaxHeight(11)).toBe(168);
    expect(posSplitTablesPaneMaxHeight(50)).toBe(168);
  });

  it('gives the wide cash register a table band of about 38% of the window', () => {
    expect(posSplitTablesPaneMaxHeight(10, 600)).toBe(280);
    expect(posSplitTablesPaneMaxHeight(10, 1000)).toBe(380);
    expect(posSplitTablesPaneMaxHeight(10, 1400)).toBe(440);
  });
});

describe('posSplitCartColumnSize', () => {
  it('narrows the cart column on 768–900 tablets so the catalog keeps room', () => {
    expect(posSplitCartColumnSize(768)).toEqual({
      width: POS_SPLIT_CART_WIDTH_NARROW,
      minWidth: 280,
      maxWidth: '40%',
    });
    expect(posSplitCartColumnSize(900)).toEqual({
      width: POS_SPLIT_CART_WIDTH_NARROW,
      minWidth: 280,
      maxWidth: '40%',
    });
  });

  it('keeps the wider cart column on large tablets and desktop', () => {
    expect(posSplitCartColumnSize(901).width).toBe(POS_SPLIT_CART_WIDTH);
    expect(posSplitCartColumnSize(1280).width).toBe(POS_SPLIT_CART_WIDTH);
  });
});
