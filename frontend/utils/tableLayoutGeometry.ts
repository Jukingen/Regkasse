import { clampLayoutSize } from '../services/api/posTables';

/** Tablet floor plan starts at the same width as the POS split layout. */
export const TABLE_CANVAS_MIN_WIDTH = 768;

export function applyTableDrag(
  x: number,
  y: number,
  translationX: number,
  translationY: number
): { x: number; y: number } {
  return {
    x: Math.max(0, Math.round(x + translationX)),
    y: Math.max(0, Math.round(y + translationY)),
  };
}

export function applyTableResize(
  width: number,
  height: number,
  translationX: number,
  translationY: number
): { width: number; height: number } {
  return {
    width: clampLayoutSize(width + translationX),
    height: clampLayoutSize(height + translationY),
  };
}
