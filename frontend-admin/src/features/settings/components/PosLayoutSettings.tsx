'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Radio, Switch, Typography } from 'antd';
import { useEffect } from 'react';

import {
  fetchPosUiConfig,
  updatePosUiConfig,
  type PosUiConfig,
} from '@/features/settings/api/posLayoutApi';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { PERMISSIONS } from '@/shared/auth/permissions';

export function PosLayoutSettings() {
  const { t } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const canManage = hasPermission(PERMISSIONS.POS_UI_MANAGE);
  const queryClient = useQueryClient();
  const [form] = Form.useForm<PosUiConfig>();

  const query = useQuery({
    queryKey: ['admin', 'pos-ui'],
    queryFn: fetchPosUiConfig,
  });

  useEffect(() => {
    if (query.data) form.setFieldsValue(query.data);
  }, [query.data, form]);

  const save = useMutation({
    mutationFn: updatePosUiConfig,
    onSuccess: async (saved) => {
      form.setFieldsValue(saved);
      await queryClient.invalidateQueries({ queryKey: ['admin', 'pos-ui'] });
      notify.successKey('settings.posLayout.saveSuccess');
    },
    onError: () => {
      notify.errorKey('settings.posLayout.saveFailed');
    },
  });

  return (
    <Card title={t('settings.posLayout.cardTitle')} loading={query.isLoading}>
      {query.isError ? (
        <Alert type="error" showIcon title={t('settings.posLayout.loadFailed')} />
      ) : null}
      {!canManage ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={t('settings.posLayout.readOnly')}
        />
      ) : null}
      <Typography.Paragraph type="secondary">{t('settings.posLayout.description')}</Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        disabled={!canManage || query.isLoading}
        initialValues={{ storno: true, voucher: true, cartPosition: 'left' }}
        onFinish={(values) => {
          save.mutate(values);
        }}
      >
        <Form.Item
          name="storno"
          label={t('settings.posLayout.storno')}
          tooltip={t('settings.posLayout.stornoHelp')}
          valuePropName="checked"
        >
          <Switch data-testid="pos-layout-storno" aria-label={t('settings.posLayout.storno')} />
        </Form.Item>
        <Form.Item
          name="voucher"
          label={t('settings.posLayout.voucher')}
          tooltip={t('settings.posLayout.voucherHelp')}
          valuePropName="checked"
        >
          <Switch data-testid="pos-layout-voucher" aria-label={t('settings.posLayout.voucher')} />
        </Form.Item>
        <Form.Item name="cartPosition" label={t('settings.posLayout.cartPosition')}>
          <Radio.Group>
            <Radio.Button value="left" data-testid="pos-layout-cart-left">
              {t('settings.posLayout.cartLeft')}
            </Radio.Button>
            <Radio.Button value="right" data-testid="pos-layout-cart-right">
              {t('settings.posLayout.cartRight')}
            </Radio.Button>
          </Radio.Group>
        </Form.Item>
        <Button
          type="primary"
          htmlType="submit"
          data-testid="pos-layout-save"
          loading={save.isPending}
          disabled={!canManage}
        >
          {t('settings.posLayout.save')}
        </Button>
      </Form>
    </Card>
  );
}
