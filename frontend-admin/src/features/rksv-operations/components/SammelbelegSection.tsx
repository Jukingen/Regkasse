'use client';

import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Button, Card, Empty, Space, Table, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import React, { useMemo } from 'react';

import {
  createSammelbeleg,
  fetchSammelbelegPreview,
  type SammelbelegPreview,
} from '@/features/rksv-operations/api/sammelbeleg';
import { useNotify } from '@/hooks/useNotify';
import { useI18n } from '@/i18n';

const euro = new Intl.NumberFormat('de-AT', { style: 'currency', currency: 'EUR' });

type SammelbelegSectionProps = {
  cashRegisterId?: string | null;
};

export function SammelbelegSection({ cashRegisterId }: SammelbelegSectionProps) {
  const { t } = useI18n();
  const notify = useNotify();
  const queryClient = useQueryClient();
  const registerId = cashRegisterId?.trim() ?? '';

  const query = useQuery({
    queryKey: ['rksv-sammelbeleg', registerId],
    queryFn: () => fetchSammelbelegPreview(registerId),
    enabled: registerId.length > 0,
  });

  const columns = useMemo<ColumnsType<SammelbelegPreview>>(
    () => [
      {
        title: t('rksvHub.sonderbelege.sammelbeleg.episode'),
        dataIndex: 'episodeId',
        render: (value: string) => <span data-testid="sammelbeleg-episode">{value.slice(0, 8)}</span>,
      },
      {
        title: t('rksvHub.sonderbelege.sammelbeleg.count'),
        dataIndex: 'outageReceiptCount',
        render: (value: number) => <span data-testid="sammelbeleg-count">{value}</span>,
      },
      {
        title: t('rksvHub.sonderbelege.sammelbeleg.gross'),
        dataIndex: 'grossTotal',
        render: (value: number) => <span data-testid="sammelbeleg-gross">{euro.format(value)}</span>,
      },
      {
        title: t('rksvHub.sonderbelege.sammelbeleg.receipt'),
        dataIndex: 'sammelbelegReceiptNumber',
        render: (value: string | null) => (
          <span data-testid="sammelbeleg-receipt">{value?.trim() ? value : '—'}</span>
        ),
      },
      {
        title: t('rksvHub.sonderbelege.sammelbeleg.action'),
        key: 'action',
        render: (_, row) =>
          row.canCreate ? (
            <Button
              type="primary"
              data-testid="sammelbeleg-create"
              onClick={() => {
                void createSammelbeleg(row.episodeId, row.cashRegisterId)
                  .then(async (result) => {
                    notify.success(
                      result.receiptNumber
                        ? t('rksvHub.sonderbelege.sammelbeleg.created', {
                            receiptNumber: result.receiptNumber,
                          })
                        : t('rksvHub.sonderbelege.sammelbeleg.createdWithoutNumber')
                    );
                    await queryClient.invalidateQueries({ queryKey: ['rksv-sammelbeleg', registerId] });
                  })
                  .catch((error: unknown) => {
                    notify.apiError(error, {
                      logContext: 'Sammelbeleg.create',
                      fallbackKey: 'rksvHub.sonderbelege.sammelbeleg.failed',
                    });
                  });
              }}
            >
              {t('rksvHub.sonderbelege.sammelbeleg.create')}
            </Button>
          ) : (
            <Typography.Text type="secondary">
              {row.sammelbelegReceiptNumber
                ? t('rksvHub.sonderbelege.sammelbeleg.alreadySigned')
                : t('rksvHub.sonderbelege.sammelbeleg.nothingToSign')}
            </Typography.Text>
          ),
      },
    ],
    [notify, queryClient, registerId, t]
  );

  return (
    <div data-testid="sammelbeleg-section">
    <Card
      title={t('rksvHub.sonderbelege.sammelbeleg.title')}
      style={{ marginBottom: 16 }}
    >
      <Space orientation="vertical" style={{ width: '100%' }} size="middle">
        <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
          {t('rksvHub.sonderbelege.sammelbeleg.lead')}
        </Typography.Paragraph>
        {!registerId ? (
          <Empty description={t('rksvHub.sonderbelege.selectRegisterFirst')} />
        ) : (
          <Table<SammelbelegPreview>
            rowKey="episodeId"
            loading={query.isLoading}
            columns={columns}
            dataSource={query.data ?? []}
            pagination={false}
            locale={{ emptyText: t('rksvHub.sonderbelege.sammelbeleg.empty') }}
          />
        )}
      </Space>
    </Card>
    </div>
  );
}
