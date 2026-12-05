export const TABLE_STRIP_ROWS = 2;
export const TABLE_STRIP_TILE_WIDTH = 80;
export const TABLE_STRIP_TILE_GAP = 8;
export const TABLE_STRIP_MAX_HEIGHT = 96;
export const TABLE_WRAP_LIMIT = 10;

/** True when a horizontal table strip still has content past the right edge. */
export function canScrollTablesFurther(
  scrollX: number,
  viewportWidth: number,
  contentWidth: number,
  epsilon: number = 8
): boolean {
  if (viewportWidth <= 0 || contentWidth <= viewportWidth) return false;
  return scrollX + viewportWidth < contentWidth - epsilon;
}

/** Visible table index range for a 2-row horizontal strip (1-based, inclusive). */
export function visibleStripTableRange(
  scrollX: number,
  viewportWidth: number,
  totalTables: number,
  tileWidth: number = TABLE_STRIP_TILE_WIDTH,
  gap: number = TABLE_STRIP_TILE_GAP,
  rows: number = TABLE_STRIP_ROWS
): { start: number; end: number } {
  if (totalTables <= 0) return { start: 0, end: 0 };
  const colWidth = tileWidth + gap;
  const firstCol = Math.max(0, Math.floor(Math.max(0, scrollX) / colWidth));
  const visibleCols = Math.max(1, Math.ceil(Math.max(viewportWidth, colWidth) / colWidth));
  const start = Math.min(totalTables, firstCol * rows + 1);
  const end = Math.min(totalTables, (firstCol + visibleCols) * rows);
  return { start, end: Math.max(start, end) };
}
