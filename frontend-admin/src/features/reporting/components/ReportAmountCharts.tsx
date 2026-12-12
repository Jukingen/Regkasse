'use client';

import { theme } from 'antd';
import React from 'react';
import {
  Bar,
  BarChart,
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';

import type { ReportChartPoint } from '@/features/reporting/reportChartPoints';

type ChartProps = {
  points: ReportChartPoint[];
  seriesLabel: string;
  formatValue: (value: number) => string;
};

function tooltipLabel(label: unknown, payload: ReadonlyArray<{ payload?: ReportChartPoint }> | undefined): string {
  const full = payload?.[0]?.payload?.fullLabel;
  if (full) return full;
  return typeof label === 'string' ? label : '';
}

export function ReportGrossLine({ points, seriesLabel, formatValue }: ChartProps) {
  const { token } = theme.useToken();
  if (points.length === 0) return null;

  return (
    <ResponsiveContainer width="100%" height={280}>
      <LineChart data={points} margin={{ top: 8, right: 16, left: 0, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" stroke={token.colorSplit} />
        <XAxis dataKey="axisLabel" tick={{ fontSize: 11, fill: token.colorTextSecondary }} interval="preserveStartEnd" />
        <YAxis tick={{ fontSize: 11, fill: token.colorTextSecondary }} width={56} />
        <Tooltip
          formatter={(value) => [formatValue(Number(value ?? 0)), seriesLabel]}
          labelFormatter={tooltipLabel}
          contentStyle={{
            background: token.colorBgElevated,
            borderColor: token.colorBorder,
            color: token.colorText,
          }}
        />
        <Line type="monotone" dataKey="value" name={seriesLabel} stroke={token.colorPrimary} strokeWidth={2} dot={false} />
      </LineChart>
    </ResponsiveContainer>
  );
}

export function ReportAmountBars({ points, seriesLabel, formatValue }: ChartProps) {
  const { token } = theme.useToken();
  if (points.length === 0) return null;
  const height = Math.max(160, 36 + points.length * 32);

  return (
    <ResponsiveContainer width="100%" height={height}>
      <BarChart data={points} layout="vertical" margin={{ top: 8, right: 16, left: 8, bottom: 0 }}>
        <CartesianGrid strokeDasharray="3 3" stroke={token.colorSplit} horizontal={false} />
        <XAxis type="number" tick={{ fontSize: 11, fill: token.colorTextSecondary }} />
        <YAxis
          type="category"
          dataKey="axisLabel"
          width={168}
          tick={{ fontSize: 11, fill: token.colorTextSecondary }}
        />
        <Tooltip
          formatter={(value) => [formatValue(Number(value ?? 0)), seriesLabel]}
          labelFormatter={tooltipLabel}
          contentStyle={{
            background: token.colorBgElevated,
            borderColor: token.colorBorder,
            color: token.colorText,
          }}
        />
        <Bar dataKey="value" name={seriesLabel} fill={token.colorPrimary} radius={[0, 4, 4, 0]} maxBarSize={22} />
      </BarChart>
    </ResponsiveContainer>
  );
}
