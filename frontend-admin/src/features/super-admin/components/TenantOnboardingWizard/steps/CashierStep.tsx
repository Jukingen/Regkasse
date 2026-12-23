'use client';

import { Alert, Form, Input } from 'antd';
import React from 'react';

import { useI18n } from '@/i18n';

export function CashierStep({
  registerNumber,
  existingCashier,
}: {
  registerNumber: string;
  existingCashier?: string;
}) {
  const { t } = useI18n();

  return (
    <>
      <Alert
        type="info"
        showIcon
        style={{ marginBottom: 16 }}
        title={t('tenants.posOnboarding.cashierHint', { register: registerNumber })}
      />
      {existingCashier ? (
        <Alert
          type="success"
          showIcon
          style={{ marginBottom: 16 }}
          title={t('tenants.posOnboarding.existingCashier', { email: existingCashier })}
        />
      ) : null}
      <Form.Item
        name="cashierEmail"
        label={t('tenants.posOnboarding.fields.cashierEmail')}
        rules={[
          { required: true, message: t('tenants.posOnboarding.validation.emailRequired') },
          { type: 'email', message: t('tenants.posOnboarding.validation.emailInvalid') },
        ]}
      >
        <Input type="email" autoComplete="email" />
      </Form.Item>
      <Form.Item name="cashierUserName" label={t('tenants.posOnboarding.fields.cashierUserName')}>
        <Input maxLength={50} />
      </Form.Item>
    </>
  );
}
