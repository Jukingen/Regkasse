'use client';

import { DownloadOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Badge, Button, Card, Input, Modal, Select, Space, Table, Tag } from 'antd';
import { useState } from 'react';

import { dateColumnRender } from '@/components/DateColumn';
import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { AdminPageShell } from '@/components/admin-layout/AdminPageShell';
import { downloadAdminLogExport } from '@/features/errors/api/downloadAdminLogExport';
import { type ElmahErrorRow, useElmahErrors } from '@/features/errors/hooks/useElmahErrors';
import { useAntdApp } from '@/hooks/useAntdApp';
import { useNotify } from '@/hooks/useNotify';
import { useI18n } from '@/i18n';
import { buildPlatformAdminBreadcrumbs } from '@/shared/adminPlatformBreadcrumbs';
import { customInstance } from '@/lib/axios';

const STATUS_FILTER_CODES = [400, 401, 403, 404, 409, 500, 503] as const;

export default function ElmahErrorsPage() {
  const { t } = useI18n();
  const notify = useNotify();
  const { modal } = useAntdApp();
  const queryClient = useQueryClient();
  const [selectedError, setSelectedError] = useState<ElmahErrorRow | null>(null);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);
  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const [statusCode, setStatusCode] = useState<number | undefined>(undefined);
  const { data, isLoading, refetch } = useElmahErrors({
    page,
    pageSize,
    search: search || undefined,
    statusCode,
  });
  const [modalVisible, setModalVisible] = useState(false);
  const [exporting, setExporting] = useState<'txt' | 'csv' | 'json' | null>(null);

  const clearMutation = useMutation({
    mutationFn: async () => {
      await customInstance({ url: '/api/admin/errors', method: 'DELETE' });
    },
    onSuccess: async () => {
      notify.success(t('adminShell.elmah.clearSuccess'));
      await queryClient.invalidateQueries({ queryKey: ['elmah-errors'] });
    },
    onError: () => {
      notify.error(t('adminShell.elmah.clearFailed'));
    },
  });

  const handleExport = async (format: 'txt' | 'csv' | 'json') => {
    setExporting(format);
    try {
      await downloadAdminLogExport(format);
      notify.success(t('adminShell.elmah.exportSuccess'));
    } catch {
      notify.error(t('adminShell.elmah.exportFailed'));
    } finally {
      setExporting(null);
    }
  };

  const handleClear = () => {
    modal.confirm({
      title: t('adminShell.elmah.clearConfirmTitle'),
      content: t('adminShell.elmah.clearConfirmBody'),
      okText: t('common.buttons.delete'),
      okButtonProps: { danger: true },
      cancelText: t('common.buttons.cancel'),
      onOk: () => clearMutation.mutateAsync(),
    });
  };

  const applySearch = (value: string) => {
    setSearchInput(value);
    setSearch(value.trim());
    setPage(1);
  };

  const columns = [
    {
      title: t('adminShell.elmah.columns.date'),
      dataIndex: 'timeUtc',
      key: 'timeUtc',
      render: dateColumnRender('short'),
    },
    {
      title: t('adminShell.elmah.columns.status'),
      dataIndex: 'statusCode',
      key: 'statusCode',
      render: (code: number) => (
        <Badge color={code >= 500 ? 'red' : code >= 400 ? 'orange' : 'green'} text={String(code)} />
      ),
    },
    {
      title: t('adminShell.elmah.columns.message'),
      dataIndex: 'message',
      key: 'message',
      ellipsis: true,
    },
    {
      title: t('adminShell.elmah.columns.type'),
      dataIndex: 'type',
      key: 'type',
      render: (type: string) => <Tag color="blue">{type}</Tag>,
    },
    {
      title: t('adminShell.elmah.columns.user'),
      dataIndex: 'user',
      key: 'user',
    },
    {
      title: t('adminShell.elmah.columns.actions'),
      key: 'actions',
      render: (_: unknown, record: ElmahErrorRow) => (
        <Button
          size="small"
          onClick={() => {
            setSelectedError(record);
            setModalVisible(true);
          }}
        >
          {t('adminShell.elmah.details')}
        </Button>
      ),
    },
  ];

  return (
    <AdminPageShell>
      <AdminPageHeader
        title={t('nav.errorLogs')}
        breadcrumbs={buildPlatformAdminBreadcrumbs(t, 'monitoringLogs', { title: t('nav.errorLogs') })}
      />
      <Card
        title={t('nav.errorLogs')}
        extra={
          <Space wrap>
            <Button
              icon={<DownloadOutlined />}
              loading={exporting === 'txt'}
              disabled={!!exporting}
              onClick={() => void handleExport('txt')}
            >
              {t('adminShell.elmah.exportTxt')}
            </Button>
            <Button
              icon={<DownloadOutlined />}
              loading={exporting === 'csv'}
              disabled={!!exporting}
              onClick={() => void handleExport('csv')}
            >
              {t('adminShell.elmah.exportCsv')}
            </Button>
            <Button
              icon={<DownloadOutlined />}
              loading={exporting === 'json'}
              disabled={!!exporting}
              onClick={() => void handleExport('json')}
            >
              {t('adminShell.elmah.exportJson')}
            </Button>
            <Button onClick={() => refetch()}>{t('common.buttons.refresh')}</Button>
            <Button danger loading={clearMutation.isPending} onClick={handleClear}>
              {t('adminShell.elmah.clearLogs')}
            </Button>
          </Space>
        }
      >
        <Space wrap style={{ marginBottom: 12 }}>
          <Input.Search
            placeholder={t('adminShell.elmah.searchPlaceholder')}
            style={{ width: 280 }}
            value={searchInput}
            onChange={(event) => setSearchInput(event.target.value)}
            onSearch={applySearch}
            allowClear
          />
          <Select<number | 'all'>
            placeholder={t('adminShell.elmah.statusFilter')}
            style={{ width: 160 }}
            value={statusCode ?? 'all'}
            onChange={(value) => {
              setStatusCode(value === 'all' ? undefined : value);
              setPage(1);
            }}
            options={[
              { value: 'all', label: t('adminShell.elmah.statusAll') },
              ...STATUS_FILTER_CODES.map((code) => ({ value: code, label: String(code) })),
            ]}
          />
        </Space>
        <Table
          columns={columns}
          dataSource={data?.items ?? []}
          loading={isLoading}
          rowKey="errorId"
          pagination={{
            current: page,
            pageSize,
            total: data?.totalCount ?? 0,
            showSizeChanger: true,
            onChange: (nextPage, nextPageSize) => {
              setPage(nextPage);
              setPageSize(nextPageSize);
            },
          }}
        />
      </Card>

      <Modal
        title={t('adminShell.elmah.detailsTitle')}
        open={modalVisible}
        onCancel={() => setModalVisible(false)}
        footer={[
          <Button key="close" onClick={() => setModalVisible(false)}>
            {t('common.buttons.close')}
          </Button>,
        ]}
        width={800}
        destroyOnHidden
      >
        {selectedError && (
          <pre style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>
            {JSON.stringify(selectedError, null, 2)}
          </pre>
        )}
      </Modal>
    </AdminPageShell>
  );
}
