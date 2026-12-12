export type ReportChartPoint = {
  axisLabel: string;
  fullLabel: string;
  value: number;
};

export type SalesChartGroupBy = 'product' | 'category' | 'day';

const AXIS_MAX = 28;

export function toAxisLabel(label: string): string {
  const trimmed = label.trim();
  if (trimmed.length === 0) return '—';
  if (trimmed.length <= AXIS_MAX) return trimmed;
  return `${trimmed.slice(0, AXIS_MAX - 1)}…`;
}

function finiteAmount(value: number): number {
  return Number.isFinite(value) ? value : 0;
}

function toPoint(label: string, value: number): ReportChartPoint {
  const fullLabel = label.trim() || '—';
  return { axisLabel: toAxisLabel(fullLabel), fullLabel, value: finiteAmount(value) };
}

export function salesDetailedChart(
  rows: readonly { name: string; gross: number; date?: string | null }[],
  groupBy: SalesChartGroupBy,
  topN = 10
): { kind: 'line' | 'bar'; points: ReportChartPoint[]; truncated: boolean } {
  if (groupBy === 'day') {
    const points = rows
      .map((row) => toPoint(row.date ?? row.name, row.gross))
      .sort((a, b) => a.fullLabel.localeCompare(b.fullLabel));
    return { kind: 'line', points, truncated: false };
  }

  const ranked = rows
    .map((row) => toPoint(row.name, row.gross))
    .sort((a, b) => b.value - a.value || a.fullLabel.localeCompare(b.fullLabel));
  return {
    kind: 'bar',
    points: ranked.slice(0, topN),
    truncated: ranked.length > topN,
  };
}

/** Rank by amount. Payment methods pass a high cap so every method stays visible. */
export function rankAmountBars(
  rows: readonly { label: string; amount: number }[],
  topN = 10
): { points: ReportChartPoint[]; truncated: boolean } {
  const ranked = rows
    .map((row) => toPoint(row.label, row.amount))
    .sort((a, b) => b.value - a.value || a.fullLabel.localeCompare(b.fullLabel));
  return { points: ranked.slice(0, topN), truncated: ranked.length > topN };
}
