'use client';

import { Form, Input, Select, Switch, Typography } from 'antd';
import Link from 'next/link';
import React from 'react';

import { useI18n } from '@/i18n';

export function OptionalStep({ tenantId }: { tenantId: string }) {
  const { t } = useI18n();

  return (
    <>
      <Typography.Paragraph type="secondary">
        {t('tenants.posOnboarding.optionalHint')}
      </Typography.Paragraph>
      <Form.Item name="posStorno" label={t('tenants.posOnboarding.fields.posStorno')} valuePropName="checked">
        <Switch />
      </Form.Item>
      <Form.Item
        name="posVoucher"
        label={t('tenants.posOnboarding.fields.posVoucher')}
        valuePropName="checked"
      >
        <Switch />
      </Form.Item>
      <Form.Item name="cartPosition" label={t('tenants.posOnboarding.fields.cartPosition')}>
        <Select
          options={[
            { value: 'left', label: t('tenants.posOnboarding.fields.cartLeft') },
            { value: 'right', label: t('tenants.posOnboarding.fields.cartRight') },
          ]}
        />
      </Form.Item>
      <Form.Item name="fiskalyApiKey" label={t('tenants.posOnboarding.fields.fiskalyApiKey')}>
        <Input autoComplete="off" />
      </Form.Item>
      <Form.Item name="fiskalyApiSecret" label={t('tenants.posOnboarding.fields.fiskalyApiSecret')}>
        <Input.Password autoComplete="new-password" />
      </Form.Item>
      <Form.Item name="fiskalyScuId" label={t('tenants.posOnboarding.fields.fiskalyScuId')}>
        <Input autoComplete="off" />
      </Form.Item>
      <Form.Item
        name="finanzOnlineUsername"
        label={t('tenants.posOnboarding.fields.finanzOnlineUsername')}
      >
        <Input autoComplete="off" />
      </Form.Item>
      <Form.Item
        name="finanzOnlinePassword"
        label={t('tenants.posOnboarding.fields.finanzOnlinePassword')}
      >
        <Input.Password autoComplete="new-password" />
      </Form.Item>
      <Typography.Paragraph>
        <Link href={`/tenant/${tenantId}/domain`}>{t('tenants.posOnboarding.links.domain')}</Link>
        {' · '}
        <Link href={`/tenant/${tenantId}/digital`}>{t('tenants.posOnboarding.links.digital')}</Link>
      </Typography.Paragraph>
    </>
  );
}
