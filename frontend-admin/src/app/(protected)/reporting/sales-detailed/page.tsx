'use client';

import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, DatePicker, Dropdown, Empty, Row, Select, Space, Statistic, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { Dayjs } from 'dayjs';
import dayjs from 'dayjs';
import utc from 'dayjs/plugin/utc';
import React, { useMemo, useState } from 'react';

import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import {
  downloadAccountingExport,
  downloadSalesDetailedExport,
  getSalesDetailedReport,
  salesDetailedQueryKey,
  type SalesDetailedRow,
  type SalesGroupBy,
} from '@/features/reporting/api/salesDetailed';
import { ReportAmountBars, ReportGrossLine } from '@/features/reporting/components/ReportAmountCharts';
import { salesDetailedChart } from '@/features/reporting/reportChartPoints';
import {
  defaultSalesRange,
  formatVatRate,
  triggerBlobDownload,
} from '@/features/reporting/salesDetailedDisplay';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { formatCurrency } from '@/i18n/formatting';
import { DAYJS_DATE_FORMAT } from '@/lib/dateFormatter';
import { adminOverviewCrumb } from '@/shared/adminShellLabels';
import { PERMISSIONS } from '@/shared/auth/permissions';

dayjs.extend(utc);

const { RangePicker } = DatePicker;

export default function SalesDetailedPage() {
  const { t, formatLocale } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const canExport = hasPermission(PERMISSIONS.REPORT_EXPORT);

  const [range, setRange] = useState<[Dayjs, Dayjs]>(() => defaultSalesRange());
  const [draftRange, setDraftRange] = useState<[Dayjs | null, Dayjs | null] | null>(null);
  const [groupBy, setGroupBy] = useState<SalesGroupBy>('product');
  const [exporting, setExporting] = useState<'csv' | 'xlsx' | 'accounting' | null>(null);

  const fromUtc = range[0].startOf('day').utc().toISOString();
  const toUtc = range[1].add(1, 'day').startOf('day').utc().toISOString();

  const reportQuery = useQuery({
    queryKey: [...salesDetailedQueryKey, fromUtc, toUtc, groupBy],
    queryFn: () => getSalesDetailedReport({ fromUtc, toUtc, groupBy }),
  });

  const rows = reportQuery.data?.rows ?? [];
  const totals = reportQuery.data?.totals;
  const money = (value: number) => formatCurrency(value, formatLocale, { currency: 'EUR' });
  const chart = useMemo(
    () => salesDetailedChart(reportQuery.data?.rows ?? [], groupBy),
    [reportQuery.data, groupBy]
  );
  const chartTitle =
    groupBy === 'day'
      ? t('reporting.salesDetailed.chartTitleDay')
      : groupBy === 'category'
        ? t('reporting.salesDetailed.chartTitleCategory')
        : t('reporting.salesDetailed.chartTitleProduct');

  const columns: ColumnsType<SalesDetailedRow> = useMemo(() => {
    const formatMoney = (value: number) => formatCurrency(value, formatLocale, { currency: 'EUR' });
    const base: ColumnsType<SalesDetailedRow> = [
      { title: t('reporting.salesDetailed.columns.name'), dataIndex: 'name', key: 'name' },
      {
        title: t('reporting.salesDetailed.columns.quantity'),
        dataIndex: 'quantity',
        key: 'quantity',
        align: 'right',
      },
      {
        title: t('reporting.salesDetailed.columns.gross'),
        dataIndex: 'gross',
        key: 'gross',
        align: 'right',
        render: (value: number) => formatMoney(value),
      },
      {
        title: t('reporting.salesDetailed.columns.net'),
        dataIndex: 'net',
        key: 'net',
        align: 'right',
        render: (value: number) => formatMoney(value),
      },
      {
        title: t('reporting.salesDetailed.columns.vat'),
        dataIndex: 'vat',
        key: 'vat',
        align: 'right',
        render: (value: number) => formatMoney(value),
      },
      {
        title: t('reporting.salesDetailed.columns.vatRate'),
        key: 'vatRate',
        align: 'right',
        render: (_value: unknown, row: SalesDetailedRow) => formatVatRate(row.net, row.vat),
      },
    ];
    if (groupBy === 'day') {
      base.push({
        title: t('reporting.salesDetailed.columns.date'),
        dataIndex: 'date',
        key: 'date',
      });
    }
    return base;
  }, [groupBy, t, formatLocale]);

  const handleSalesExport = async (format: 'csv' | 'xlsx') => {
    setExporting(format);
    try {
      const blob = await downloadSalesDetailedExport({ fromUtc, toUtc, groupBy, format });
      triggerBlobDownload(blob, `sales-detailed-${dayjs().format('YYYYMMDD')}.${format}`);
      notify.successKey('reporting.salesDetailed.exportSuccess');
    } catch (err) {
      notify.apiError(err, {
        logContext: 'SalesDetailed.export',
        fallbackKey: 'reporting.salesDetailed.exportFailed',
      });
    } finally {
      setExporting(null);
    }
  };

  const handleAccountingExport = async () => {
    setExporting('accounting');
    try {
      const blob = await downloadAccountingExport({ fromUtc, toUtc });
      triggerBlobDownload(blob, `buchungen-${dayjs().format('YYYYMMDD')}.csv`);
      notify.successKey('reporting.salesDetailed.accountingExportSuccess');
    } catch (err) {
      notify.apiError(err, {
        logContext: 'SalesDetailed.accountingExport',
        fallbackKey: 'reporting.salesDetailed.accountingExportFailed',
      });
    } finally {
      setExporting(null);
    }
  };

  const breadcrumbs = [
    adminOverviewCrumb(t),
    { title: t('nav.operationalReports'), href: '/reporting' },
    { title: t('reporting.salesDetailed.pageTitle') },
  ];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 24 }}>
      <AdminPageHeader title={t('reporting.salesDetailed.pageTitle')} breadcrumbs={breadcrumbs} />

      <Card>
        <Space wrap style={{ marginBottom: 16 }}>
          <Typography.Text>{t('reporting.salesDetailed.period')}</Typography.Text>
          <RangePicker
            value={draftRange ?? range}
            format={DAYJS_DATE_FORMAT}
            onChange={(values) => {
              if (values?.[0] && values[1]) setRange([values[0], values[1]]);
              setDraftRange(null);
            }}
            onCalendarChange={(values) => {
              setDraftRange(values);
              if (values?.[0] && values[1]) setRange([values[0], values[1]]);
            }}
            onOpenChange={(open) => {
              if (!open) setDraftRange(null);
            }}
          />
          <Typography.Text>{t('reporting.salesDetailed.groupBy')}</Typography.Text>
          <Select<SalesGroupBy>
            value={groupBy}
            style={{ minWidth: 160 }}
            onChange={setGroupBy}
            options={[
              { value: 'product', label: t('reporting.salesDetailed.groupProduct') },
              { value: 'category', label: t('reporting.salesDetailed.groupCategory') },
              { value: 'day', label: t('reporting.salesDetailed.groupDay') },
            ]}
          />
          {canExport ? (
            <>
              <Dropdown
                menu={{
                  items: [
                    {
                      key: 'csv',
                      label: t('reporting.salesDetailed.exportCsv'),
                      onClick: () => void handleSalesExport('csv'),
                    },
                    {
                      key: 'xlsx',
                      label: t('reporting.salesDetailed.exportXlsx'),
                      onClick: () => void handleSalesExport('xlsx'),
                    },
                  ],
                }}
              >
                <Button icon={<DownloadOutlined />} loading={exporting === 'csv' || exporting === 'xlsx'}>
                  {t('reporting.salesDetailed.export')}
                </Button>
              </Dropdown>
              <Button
                icon={<DownloadOutlined />}
                loading={exporting === 'accounting'}
                onClick={() => void handleAccountingExport()}
              >
                {t('reporting.salesDetailed.accountingExport')}
              </Button>
            </>
          ) : (
            <Typography.Text type="secondary">
              {t('reporting.salesDetailed.exportPermissionHint')}
            </Typography.Text>
          )}
        </Space>

        {reportQuery.isError ? (
          <Alert type="error" showIcon title={t('reporting.salesDetailed.loadFailed')} style={{ marginBottom: 16 }} />
        ) : null}

        <Row gutter={[16, 16]} style={{ marginBottom: 16 }}>
          <Col xs={24} md={6}>
            <Statistic
              title={t('reporting.salesDetailed.receipts')}
              value={totals?.receiptCount ?? 0}
              loading={reportQuery.isLoading}
            />
          </Col>
          <Col xs={24} md={6}>
            <Statistic
              title={t('reporting.salesDetailed.totalQuantity')}
              value={totals?.quantity ?? 0}
              loading={reportQuery.isLoading}
            />
          </Col>
          <Col xs={24} md={4}>
            <Statistic
              title={t('reporting.salesDetailed.totalNet')}
              value={totals?.net ?? 0}
              formatter={(value) => money(Number(value))}
              loading={reportQuery.isLoading}
            />
          </Col>
          <Col xs={24} md={4}>
            <Statistic
              title={t('reporting.salesDetailed.totalVat')}
              value={totals?.vat ?? 0}
              formatter={(value) => money(Number(value))}
              loading={reportQuery.isLoading}
            />
          </Col>
          <Col xs={24} md={4}>
            <Statistic
              title={t('reporting.salesDetailed.totalGross')}
              value={totals?.gross ?? 0}
              formatter={(value) => money(Number(value))}
              loading={reportQuery.isLoading}
            />
          </Col>
        </Row>

        {chart.points.length > 0 ? (
          <div style={{ marginBottom: 16 }}>
            <Typography.Title level={5}>{chartTitle}</Typography.Title>
            {chart.kind === 'line' ? (
              <ReportGrossLine
                points={chart.points}
                seriesLabel={t('reporting.salesDetailed.chartSeriesGross')}
                formatValue={money}
              />
            ) : (
              <ReportAmountBars
                points={chart.points}
                seriesLabel={t('reporting.salesDetailed.chartSeriesGross')}
                formatValue={money}
              />
            )}
            {chart.truncated ? (
              <Typography.Text type="secondary">{t('reporting.salesDetailed.chartTopHint')}</Typography.Text>
            ) : null}
          </div>
        ) : null}

        <Table<SalesDetailedRow>
          rowKey={(row) => `${row.name}-${row.date ?? ''}`}
          columns={columns}
          dataSource={rows}
          loading={reportQuery.isLoading}
          pagination={{ pageSize: 50, showSizeChanger: false }}
          locale={{ emptyText: <Empty description={t('reporting.salesDetailed.empty')} /> }}
          summary={() => (
            <Table.Summary.Row>
              <Table.Summary.Cell index={0}>{t('reporting.salesDetailed.totalsRow')}</Table.Summary.Cell>
              <Table.Summary.Cell index={1} align="right">
                {totals?.quantity ?? 0}
              </Table.Summary.Cell>
              <Table.Summary.Cell index={2} align="right">
                {money(totals?.gross ?? 0)}
              </Table.Summary.Cell>
              <Table.Summary.Cell index={3} align="right">
                {money(totals?.net ?? 0)}
              </Table.Summary.Cell>
              <Table.Summary.Cell index={4} align="right">
                {money(totals?.vat ?? 0)}
              </Table.Summary.Cell>
              <Table.Summary.Cell index={5} />
              {groupBy === 'day' ? <Table.Summary.Cell index={6} /> : null}
            </Table.Summary.Row>
          )}
        />
      </Card>
    </div>
  );
}
