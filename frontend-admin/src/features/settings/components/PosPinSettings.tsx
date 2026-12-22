'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, InputNumber, Switch, Table, Tag, Typography } from 'antd';
import { useEffect, useState } from 'react';

import {
  POS_PIN_ACTIONS,
  fetchPosPinAttemptConfig,
  fetchPosPinAudit,
  fetchPosPinStatus,
  resetPosPin,
  setPosPin,
  updatePosPinAttemptConfig,
  updatePosPinRequiredActions,
  type PosPinAction,
  type PosPinAttemptConfig,
} from '@/features/settings/api/posPinApi';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { PERMISSIONS } from '@/shared/auth/permissions';

const ACTION_LABEL_KEYS = {
  nullbeleg: 'settings.posPin.actions.nullbeleg',
  startbeleg: 'settings.posPin.actions.startbeleg',
  tagesbeleg: 'settings.posPin.actions.tagesbeleg',
  monatsbeleg: 'settings.posPin.actions.monatsbeleg',
  jahresbeleg: 'settings.posPin.actions.jahresbeleg',
  specialReceiptsView: 'settings.posPin.actions.specialReceiptsView',
  cashDrawerOpen: 'settings.posPin.actions.cashDrawerOpen',
  cashDrawerClose: 'settings.posPin.actions.cashDrawerClose',
  storno: 'settings.posPin.actions.storno',
  refund: 'settings.posPin.actions.refund',
  discountAboveLimit: 'settings.posPin.actions.discountAboveLimit',
} as const satisfies Record<PosPinAction, string>;

export function PosPinSettings() {
  const { t } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const canManage = hasPermission(PERMISSIONS.POS_UI_MANAGE);
  const queryClient = useQueryClient();
  const [newPin, setNewPin] = useState('');
  const [configForm] = Form.useForm<PosPinAttemptConfig>();

  const statusQuery = useQuery({
    queryKey: ['admin', 'pos-pin'],
    queryFn: fetchPosPinStatus,
  });
  const configQuery = useQuery({
    queryKey: ['admin', 'pos-pin', 'config'],
    queryFn: fetchPosPinAttemptConfig,
  });
  const auditQuery = useQuery({
    queryKey: ['admin', 'pos-pin', 'audit'],
    queryFn: fetchPosPinAudit,
  });

  useEffect(() => {
    if (configQuery.data) {
      configForm.setFieldsValue(configQuery.data);
    }
  }, [configQuery.data, configForm]);

  const invalidate = async () => {
    await queryClient.invalidateQueries({ queryKey: ['admin', 'pos-pin'] });
  };

  const changeMutation = useMutation({
    mutationFn: () => setPosPin(newPin),
    onSuccess: async () => {
      setNewPin('');
      notify.successKey('settings.posPin.changed');
      await invalidate();
    },
    onError: (err: unknown) =>
      notify.apiError(err, { logContext: 'PosPinSettings.change', fallbackKey: 'settings.posPin.changeFailed' }),
  });

  const resetMutation = useMutation({
    mutationFn: resetPosPin,
    onSuccess: async () => {
      notify.successKey('settings.posPin.resetDone');
      await invalidate();
    },
    onError: (err: unknown) =>
      notify.apiError(err, { logContext: 'PosPinSettings.reset', fallbackKey: 'settings.posPin.resetFailed' }),
  });

  const actionsMutation = useMutation({
    mutationFn: (requiredActions: string[]) => updatePosPinRequiredActions(requiredActions),
    onSuccess: async () => {
      notify.successKey('settings.posPin.actionsSaved');
      await invalidate();
    },
    onError: (err: unknown) =>
      notify.apiError(err, { logContext: 'PosPinSettings.actions', fallbackKey: 'settings.posPin.actionsFailed' }),
  });

  const configMutation = useMutation({
    mutationFn: (values: PosPinAttemptConfig) => updatePosPinAttemptConfig(values),
    onSuccess: async () => {
      notify.successKey('settings.posPin.configSaved');
      await queryClient.invalidateQueries({ queryKey: ['admin', 'pos-pin', 'config'] });
    },
    onError: (err: unknown) =>
      notify.apiError(err, { logContext: 'PosPinSettings.config', fallbackKey: 'settings.posPin.configFailed' }),
  });

  const status = statusQuery.data;
  const required = new Set(status?.requiredActions ?? []);

  const toggleAction = (action: PosPinAction, checked: boolean) => {
    const next = new Set(required);
    if (checked) next.add(action);
    else next.delete(action);
    actionsMutation.mutate([...next]);
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }} data-testid="pos-pin-settings">
      {statusQuery.isError ? (
        <Alert type="error" showIcon title={t('settings.posPin.loadFailed')} />
      ) : null}
      <Card title={t('settings.posPin.cardTitle')}>
        <Typography.Paragraph>{t('settings.posPin.description')}</Typography.Paragraph>
        <div style={{ display: 'flex', gap: 8, alignItems: 'center', marginBottom: 16 }}>
          <Tag color={status?.isSet ? 'green' : 'default'} data-testid="pos-pin-status">
            {status?.isSet ? t('settings.posPin.statusSet') : t('settings.posPin.statusUnset')}
          </Tag>
          {status?.isDefault ? (
            <Tag data-testid="pos-pin-default">{t('settings.posPin.isDefault')}</Tag>
          ) : null}
        </div>
        <Form layout="inline" onFinish={() => changeMutation.mutate()}>
          <Form.Item label={t('settings.posPin.change')}>
            <Input.Password
              value={newPin}
              onChange={(e) => setNewPin(e.target.value.replace(/[^0-9]/g, '').slice(0, 4))}
              maxLength={4}
              disabled={!canManage}
              data-testid="pos-pin-new"
              autoComplete="off"
            />
          </Form.Item>
          <Button
            type="primary"
            htmlType="submit"
            disabled={!canManage || !/^[0-9]{4}$/.test(newPin)}
            loading={changeMutation.isPending}
            data-testid="pos-pin-change">
            {t('settings.posPin.change')}
          </Button>
          <Button
            onClick={() => resetMutation.mutate()}
            disabled={!canManage}
            loading={resetMutation.isPending}
            data-testid="pos-pin-reset"
            style={{ marginLeft: 8 }}>
            {t('settings.posPin.reset')}
          </Button>
        </Form>
        {!canManage ? (
          <Typography.Paragraph type="secondary">{t('settings.posPin.readOnly')}</Typography.Paragraph>
        ) : null}
      </Card>

      <Card title={t('settings.posPin.configTitle')}>
        {configQuery.isError ? (
          <Alert type="error" showIcon title={t('settings.posPin.configLoadFailed')} />
        ) : null}
        <Form
          form={configForm}
          layout="vertical"
          initialValues={{ maxAttempts: 5, lockoutMinutes: 5 }}
          onFinish={(values) => configMutation.mutate(values)}>
          <Form.Item
            name="maxAttempts"
            label={t('settings.posPin.maxAttempts')}
            rules={[
              { required: true, message: t('settings.posPin.maxAttemptsRequired') },
              {
                type: 'number',
                min: 3,
                max: 10,
                message: t('settings.posPin.maxAttemptsRange'),
              },
            ]}>
            <InputNumber
              min={3}
              max={10}
              precision={0}
              disabled={!canManage}
              style={{ width: 160 }}
              data-testid="pos-pin-max-attempts"
            />
          </Form.Item>
          <Form.Item
            name="lockoutMinutes"
            label={t('settings.posPin.lockoutMinutes')}
            rules={[
              { required: true, message: t('settings.posPin.lockoutMinutesRequired') },
              {
                type: 'number',
                min: 1,
                max: 30,
                message: t('settings.posPin.lockoutMinutesRange'),
              },
            ]}>
            <InputNumber
              min={1}
              max={30}
              precision={0}
              disabled={!canManage}
              style={{ width: 160 }}
              data-testid="pos-pin-lockout-minutes"
            />
          </Form.Item>
          <Button
            type="primary"
            htmlType="submit"
            disabled={!canManage}
            loading={configMutation.isPending}
            data-testid="pos-pin-config-save">
            {t('common.buttons.save')}
          </Button>
        </Form>
      </Card>

      <Card title={t('settings.posPin.requiredFor')}>
        {POS_PIN_ACTIONS.map((action) => (
          <div
            key={action}
            style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 8 }}>
            <span>{t(ACTION_LABEL_KEYS[action])}</span>
            <Switch
              checked={required.has(action)}
              disabled={!canManage || actionsMutation.isPending}
              onChange={(checked) => toggleAction(action, checked)}
              data-testid={`pos-pin-action-${action}`}
            />
          </div>
        ))}
      </Card>

      <Card title={t('settings.posPin.auditTitle')}>
        <Table
          rowKey="id"
          dataSource={auditQuery.data ?? []}
          pagination={false}
          data-testid="pos-pin-audit"
          columns={[
            { title: t('settings.posPin.auditWhen'), dataIndex: 'timestampUtc' },
            { title: t('settings.posPin.auditWho'), dataIndex: 'userEmail' },
            { title: t('settings.posPin.auditAction'), dataIndex: 'action' },
            {
              title: t('settings.posPin.auditResult'),
              dataIndex: 'success',
              render: (success: boolean) =>
                success ? t('settings.posPin.auditSuccess') : t('settings.posPin.auditFailure'),
            },
          ]}
        />
      </Card>
    </div>
  );
}
