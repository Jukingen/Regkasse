'use client';

import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Dropdown, Empty, Select, Space, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { Dayjs } from 'dayjs';
import dayjs from 'dayjs';
import utc from 'dayjs/plugin/utc';
import React, { useMemo, useState } from 'react';

import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { InitialTableSkeleton } from '@/components/Skeleton';
import {
  downloadAccountingExport,
  downloadSalesDetailedExport,
  getSalesDetailedReport,
  salesDetailedQueryKey,
  type ReportFileFormat,
  type SalesDetailedRow,
  type SalesDetailedTotals,
  type SalesGroupBy,
} from '@/features/reporting/api/salesDetailed';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { formatCurrency } from '@/i18n/formatting';
import { DAYJS_DATE_FORMAT } from '@/lib/dateFormatter';
import { adminOverviewCrumb } from '@/shared/adminShellLabels';
import { PERMISSIONS } from '@/shared/auth/permissions';

dayjs.extend(utc);

const { RangePicker } = DatePicker;

function last30Days(): [Dayjs, Dayjs] {
  return [dayjs().subtract(29, 'day').startOf('day'), dayjs().endOf('day')];
}

function toUtcRange(range: [Dayjs, Dayjs]) {
  return {
    fromUtc: range[0].startOf('day').utc().toISOString(),
    toUtc: range[1].add(1, 'day').startOf('day').utc().toISOString(),
  };
}

function triggerBlobDownload(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}

function formatVatRate(rate: number | null | undefined, locale: string) {
  if (rate == null) return '—';
  return `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(rate)} %`;
}

export default function SalesDetailedPage() {
  const { t, formatLocale } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const canExportAccounting = hasPermission(PERMISSIONS.REPORT_EXPORT);

  const [range, setRange] = useState<[Dayjs, Dayjs]>(last30Days);
  const [accountingRange, setAccountingRange] = useState<[Dayjs, Dayjs]>(last30Days);
  const [groupBy, setGroupBy] = useState<SalesGroupBy>('product');
  const [exporting, setExporting] = useState<'csv' | 'xlsx' | 'accounting-csv' | 'accounting-xlsx' | null>(null);

  const { fromUtc, toUtc } = toUtcRange(range);

  const reportQuery = useQuery({
    queryKey: [...salesDetailedQueryKey, fromUtc, toUtc, groupBy],
    queryFn: () => getSalesDetailedReport({ fromUtc, toUtc, groupBy }),
  });

  const rows = reportQuery.data?.rows ?? [];
  const totals = reportQuery.data?.totals;

  const columns: ColumnsType<SalesDetailedRow> = useMemo(() => {
    const formatMoney = (value: number) => formatCurrency(value, formatLocale, { currency: 'EUR' });
    return [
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
        dataIndex: 'vatRate',
        key: 'vatRate',
        align: 'right',
        render: (value: number | null | undefined) => formatVatRate(value, formatLocale),
      },
    ];
  }, [t, formatLocale]);

  const handleSalesExport = async (format: ReportFileFormat) => {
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

  const handleAccountingExport = async (format: ReportFileFormat) => {
    setExporting(format === 'csv' ? 'accounting-csv' : 'accounting-xlsx');
    try {
      const period = toUtcRange(accountingRange);
      const blob = await downloadAccountingExport({ ...period, format });
      triggerBlobDownload(blob, `buchungen-${dayjs().format('YYYYMMDD')}.${format}`);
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
    <div data-testid="sales-detailed-page" style={{ display: 'flex', flexDirection: 'column', gap: 24 }}>
      <AdminPageHeader title={t('reporting.salesDetailed.pageTitle')} breadcrumbs={breadcrumbs} />

      <Card>
        <Space wrap style={{ marginBottom: 16 }}>
          <Typography.Text>{t('reporting.salesDetailed.period')}</Typography.Text>
          <span data-testid="sales-detailed-range">
            <RangePicker
              value={range}
              format={DAYJS_DATE_FORMAT}
              allowClear={false}
              onChange={(values) => {
                if (values?.[0] && values[1]) setRange([values[0], values[1]]);
              }}
            />
          </span>
          <Typography.Text>{t('reporting.salesDetailed.groupBy')}</Typography.Text>
          <span data-testid="sales-detailed-group">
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
          </span>
          <Dropdown
            menu={{
              items: [
                {
                  key: 'csv',
                  label: t('reporting.salesDetailed.exportCsv'),
                  onClick: () => {
                    void handleSalesExport('csv');
                  },
                },
                {
                  key: 'xlsx',
                  label: t('reporting.salesDetailed.exportXlsx'),
                  onClick: () => {
                    void handleSalesExport('xlsx');
                  },
                },
              ],
            }}
          >
            <Button
              data-testid="sales-export-button"
              icon={<DownloadOutlined />}
              loading={exporting === 'csv' || exporting === 'xlsx'}
            >
              {t('reporting.salesDetailed.export')}
            </Button>
          </Dropdown>
        </Space>

        {reportQuery.isError ? (
          <Alert
            type="error"
            showIcon
            title={t('reporting.salesDetailed.loadFailed')}
            style={{ marginBottom: 16 }}
          />
        ) : (
          <div data-testid="sales-detailed-table">
            <InitialTableSkeleton loading={reportQuery.isLoading} rowCount={rows.length} rows={8} cols={6}>
              <Table<SalesDetailedRow>
                rowKey={(row) => `${row.name}-${row.vatRate ?? 'mix'}-${row.date ?? ''}`}
                columns={columns}
                dataSource={rows}
                pagination={{ pageSize: 50, showSizeChanger: false }}
                locale={{ emptyText: <Empty description={t('reporting.salesDetailed.empty')} /> }}
                summary={() =>
                  totals ? (
                    <Table.Summary>
                      <TotalsRow totals={totals} locale={formatLocale} label={t('reporting.salesDetailed.totals')} />
                    </Table.Summary>
                  ) : null
                }
              />
            </InitialTableSkeleton>
          </div>
        )}
      </Card>

      <Card title={t('reporting.salesDetailed.accountingTitle')}>
        <Typography.Paragraph type="secondary">
          {t('reporting.salesDetailed.accountingHint')}
        </Typography.Paragraph>
        <Space wrap>
          <Typography.Text>{t('reporting.salesDetailed.period')}</Typography.Text>
          <span data-testid="accounting-export-range">
            <RangePicker
              value={accountingRange}
              format={DAYJS_DATE_FORMAT}
              allowClear={false}
              onChange={(values) => {
                if (values?.[0] && values[1]) setAccountingRange([values[0], values[1]]);
              }}
            />
          </span>
          {canExportAccounting ? (
            <Dropdown
              menu={{
                items: [
                  {
                    key: 'csv',
                    label: t('reporting.salesDetailed.exportCsv'),
                    onClick: () => {
                      void handleAccountingExport('csv');
                    },
                  },
                  {
                    key: 'xlsx',
                    label: t('reporting.salesDetailed.exportXlsx'),
                    onClick: () => {
                      void handleAccountingExport('xlsx');
                    },
                  },
                ],
              }}
            >
              <Button
                data-testid="accounting-export-button"
                icon={<DownloadOutlined />}
                loading={exporting === 'accounting-csv' || exporting === 'accounting-xlsx'}
              >
                {t('reporting.salesDetailed.export')}
              </Button>
            </Dropdown>
          ) : (
            <Typography.Text type="secondary">
              {t('reporting.salesDetailed.exportPermissionHint')}
            </Typography.Text>
          )}
        </Space>
      </Card>
    </div>
  );
}

function TotalsRow({
  totals,
  locale,
  label,
}: {
  totals: SalesDetailedTotals;
  locale: string;
  label: string;
}) {
  const money = (value: number) => formatCurrency(value, locale, { currency: 'EUR' });
  return (
    <Table.Summary.Row>
      <Table.Summary.Cell index={0}>{label}</Table.Summary.Cell>
      <Table.Summary.Cell index={1} align="right">
        {totals.quantity}
      </Table.Summary.Cell>
      <Table.Summary.Cell index={2} align="right">
        {money(totals.gross)}
      </Table.Summary.Cell>
      <Table.Summary.Cell index={3} align="right">
        {money(totals.net)}
      </Table.Summary.Cell>
      <Table.Summary.Cell index={4} align="right">
        {money(totals.vat)}
      </Table.Summary.Cell>
      <Table.Summary.Cell index={5} />
    </Table.Summary.Row>
  );
}
