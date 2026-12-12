'use client';

import { Card, Empty, theme } from 'antd';
import {
  Bar,
  BarChart,
  CartesianGrid,
  Legend,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';

import type { BackupPerformanceDailyOutcome } from '@/features/backup/logic/backupPerformancePresentation';
import { useI18n } from '@/i18n';

export type BackupPerformanceOutcomeChartProps = {
  days: BackupPerformanceDailyOutcome[];
  succeededTotal: number;
  failedTotal: number;
};

export function BackupPerformanceOutcomeChart({
  days,
  succeededTotal,
  failedTotal,
}: BackupPerformanceOutcomeChartProps) {
  const { t } = useI18n();
  const { token } = theme.useToken();
  const hasRuns = days.some((day) => day.success > 0 || day.failed > 0);

  return (
    <Card size="small" title={t('backupDr.performance.outcomeTitle')}>
      {!hasRuns ? (
        <Empty description={t('backupDr.performance.outcomeEmpty')} />
      ) : (
        <div data-testid="backup-performance-outcomes" style={{ width: '100%', height: 260 }}>
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={days}>
              <CartesianGrid strokeDasharray="3 3" />
              <XAxis dataKey="date" tick={{ fontSize: 11 }} minTickGap={24} />
              <YAxis allowDecimals={false} tick={{ fontSize: 11 }} width={40} />
              <Tooltip />
              <Legend />
              <Bar
                dataKey="success"
                name={t('backupDr.performance.seriesSuccess', { count: succeededTotal })}
                stackId="outcome"
                fill={token.colorSuccess}
                isAnimationActive={false}
              />
              <Bar
                dataKey="failed"
                name={t('backupDr.performance.seriesFailed', { count: failedTotal })}
                stackId="outcome"
                fill={token.colorError}
                isAnimationActive={false}
              />
            </BarChart>
          </ResponsiveContainer>
        </div>
      )}
    </Card>
  );
}
