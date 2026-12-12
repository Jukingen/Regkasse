/**
 * Maps dashboard stats into the backup performance page view-model.
 */
import type { BackupDashboardStatsResponseDto } from '@/features/backup/logic/backupDashboardStatsApi';
import { resolveBackupRunStatusUiKey } from '@/features/backup/logic/backupRunTablePresentation';
import { formatDateTime } from '@/i18n/formatting';

export type BackupPerformanceHistoryRow = {
  key: string;
  date: string;
  duration: string;
  size: string;
  status: string;
  statusUiKey: string;
  runId: string;
};

export type BackupPerformanceDailyOutcome = {
  date: string;
  success: number;
  failed: number;
};

export type BackupPerformanceViewModel = {
  avgDurationSeconds: number | null;
  avgSizeMb: number | null;
  successRatePercent: number | null;
  /** Staging volume usage percent when known (not absolute GB). */
  storageUsedPercent: number | null;
  stagingDiskAlert: boolean;
  history: BackupPerformanceHistoryRow[];
  dailyOutcomes: BackupPerformanceDailyOutcome[];
  succeededRuns30Days: number;
  failedRuns30Days: number;
  sampleCount: number;
};

export function groupHistoryOutcomesByDay(
  points: readonly { completedAtUtc: string; success: number; failed: number }[] | null | undefined
): BackupPerformanceDailyOutcome[] {
  const buckets = new Map<string, { success: number; failed: number }>();
  for (const point of points ?? []) {
    const date = point.completedAtUtc.slice(0, 10);
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) continue;
    const current = buckets.get(date) ?? { success: 0, failed: 0 };
    current.success += Number.isFinite(point.success) ? point.success : 0;
    current.failed += Number.isFinite(point.failed) ? point.failed : 0;
    buckets.set(date, current);
  }
  return [...buckets.entries()]
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([date, counts]) => ({ date, success: counts.success, failed: counts.failed }));
}

function bytesToMb(bytes: number | null | undefined): number | null {
  if (bytes == null || bytes < 0) return null;
  return Math.round((bytes / (1024 * 1024)) * 10) / 10;
}

export function mapDashboardStatsToPerformance(
  stats: BackupDashboardStatsResponseDto | null | undefined,
  formatLocale: string,
  t: (key: string, options?: Record<string, string | number>) => string
): BackupPerformanceViewModel | null {
  if (!stats) return null;

  const history: BackupPerformanceHistoryRow[] = (stats.history30Days ?? [])
    .slice()
    .sort((a, b) => b.completedAtUtc.localeCompare(a.completedAtUtc))
    .map((p) => {
      const uiKey = resolveBackupRunStatusUiKey(p.status);
      const statusLabel =
        uiKey === 'unknown'
          ? t('backupDr.summary.unknown')
          : t(`backupDr.runsTable.statusLabels.${uiKey}`);
      return {
        key: p.runId,
        runId: p.runId,
        date: formatDateTime(p.completedAtUtc, formatLocale),
        duration: t('backupDr.performance.durationSeconds', {
          s: Math.round(p.durationSeconds),
        }),
        size: '—',
        status: statusLabel,
        statusUiKey: uiKey,
      };
    });

  return {
    avgDurationSeconds:
      stats.averageSucceededBackupDurationSeconds != null
        ? Math.round(stats.averageSucceededBackupDurationSeconds * 10) / 10
        : null,
    avgSizeMb: bytesToMb(stats.backupSizeBytes),
    successRatePercent:
      stats.successRate30DaysPercent != null
        ? Math.round(stats.successRate30DaysPercent * 10) / 10
        : null,
    storageUsedPercent:
      stats.stagingDiskUsedPercent != null
        ? Math.round(stats.stagingDiskUsedPercent * 10) / 10
        : null,
    stagingDiskAlert: Boolean(stats.stagingDiskAlert),
    history,
    dailyOutcomes: groupHistoryOutcomesByDay(stats.history30Days),
    succeededRuns30Days: stats.succeededRuns30Days ?? 0,
    failedRuns30Days: stats.failedRuns30Days ?? 0,
    sampleCount: stats.averageSucceededBackupDurationSampleCount ?? 0,
  };
}
