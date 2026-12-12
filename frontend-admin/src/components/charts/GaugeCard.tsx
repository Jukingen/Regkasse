'use client';

import { Card, Typography, theme } from 'antd';
import type { ReactNode } from 'react';
import { PolarAngleAxis, RadialBar, RadialBarChart, ResponsiveContainer } from 'recharts';

import { useI18n } from '@/i18n/I18nProvider';
import { FORMAT_EMPTY_DISPLAY, formatNumber } from '@/i18n/formatting';

import { resolveGaugeColor } from './gaugeColor';

const CHART_HEIGHT = 132;

export type GaugeCardProps = {
  title: ReactNode;
  value: number | null | undefined;
  precision?: number;
  higherIsBetter: boolean;
  goodAt: number;
  warnAt: number;
  /** Optional goal. Renders the shared “target” caption when finite. */
  target?: number;
  /**
   * When set, color follows this flag (SLA met / not met) instead of goodAt/warnAt.
   */
  targetMet?: boolean;
  caption?: ReactNode;
  /**
   * No denominator (or an explicit empty flag). Shows an em dash and a neutral track,
   * never a red 0%.
   */
  empty?: boolean;
};

export default function GaugeCard({
  title,
  value,
  precision = 0,
  higherIsBetter,
  goodAt,
  warnAt,
  target,
  targetMet,
  caption,
  empty = false,
}: GaugeCardProps) {
  const { token } = theme.useToken();
  const { t, formatLocale } = useI18n();

  const isEmpty = empty || value == null || !Number.isFinite(value);
  const numeric = isEmpty ? 0 : value;
  const barValue = Math.min(100, Math.max(0, numeric));
  const color = isEmpty
    ? token.colorFillSecondary
    : resolveGaugeColor({
        value: numeric,
        higherIsBetter,
        goodAt,
        warnAt,
        targetMet,
        success: token.colorSuccess,
        warning: token.colorWarning,
        error: token.colorError,
      });
  const labelColor = isEmpty ? token.colorTextSecondary : color;
  const formatted = formatNumber(numeric, formatLocale, {
    minimumFractionDigits: precision,
    maximumFractionDigits: precision,
  });
  const targetLabel =
    target != null && Number.isFinite(target)
      ? formatNumber(target, formatLocale, { maximumFractionDigits: 2 })
      : null;
  const ariaLabel =
    typeof title === 'string'
      ? `${title}: ${isEmpty ? FORMAT_EMPTY_DISPLAY : `${formatted}%`}`
      : undefined;

  return (
    <Card size="small" title={title} style={{ height: '100%' }}>
      <div
        role="img"
        aria-label={ariaLabel}
        style={{ position: 'relative', width: '100%', height: CHART_HEIGHT }}
      >
        <ResponsiveContainer width="100%" height="100%">
          <RadialBarChart
            data={[{ name: 'gauge', value: barValue, fill: color }]}
            startAngle={180}
            endAngle={0}
            cx="50%"
            cy="88%"
            innerRadius="68%"
            outerRadius="100%"
            barSize={14}
            margin={{ top: 4, right: 8, bottom: 0, left: 8 }}
          >
            <PolarAngleAxis
              type="number"
              domain={[0, 100]}
              tick={false}
              tickLine={false}
              axisLine={false}
              allowDataOverflow
            />
            <RadialBar
              dataKey="value"
              cornerRadius={8}
              background={{ fill: token.colorFillSecondary }}
              fill={color}
              isAnimationActive={false}
            />
          </RadialBarChart>
        </ResponsiveContainer>
        <div
          style={{
            position: 'absolute',
            left: 0,
            right: 0,
            bottom: 0,
            textAlign: 'center',
            pointerEvents: 'none',
          }}
        >
          <Typography.Text
            strong
            style={{ fontSize: token.fontSizeHeading4, color: labelColor, lineHeight: 1 }}
          >
            {isEmpty ? FORMAT_EMPTY_DISPLAY : `${formatted}%`}
          </Typography.Text>
        </div>
      </div>
      {targetLabel != null ? (
        <Typography.Paragraph
          type="secondary"
          style={{ marginTop: 8, marginBottom: caption ? 4 : 0, textAlign: 'center' }}
        >
          {t('common.gauge.target', { target: targetLabel })}
        </Typography.Paragraph>
      ) : null}
      {caption ? (
        <Typography.Paragraph type="secondary" style={{ marginBottom: 0, textAlign: 'center' }}>
          {caption}
        </Typography.Paragraph>
      ) : null}
    </Card>
  );
}
