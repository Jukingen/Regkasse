'use client';

import { Alert, Form, Input, InputNumber } from 'antd';
import React from 'react';

import { useI18n } from '@/i18n';

export function StartbelegStep({
  rksvRequired,
  registerNumber,
}: {
  rksvRequired: boolean;
  registerNumber: string;
}) {
  const { t } = useI18n();

  return (
    <>
      {rksvRequired ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 16 }}
          title={t('tenants.posOnboarding.startbelegHint', { register: registerNumber })}
        />
      ) : (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={t('tenants.posOnboarding.startbelegSkippedNonAt')}
        />
      )}
      {rksvRequired ? (
        <Form.Item
          name="startbelegReason"
          label={t('tenants.posOnboarding.fields.startbelegReason')}
        >
          <Input maxLength={450} />
        </Form.Item>
      ) : null}
      <Form.Item
        name="openingBalance"
        label={t('tenants.posOnboarding.fields.openingBalance')}
        rules={[{ required: true, message: t('tenants.posOnboarding.validation.openingBalance') }]}
      >
        <InputNumber min={0} step={0.01} style={{ width: '100%' }} />
      </Form.Item>
    </>
  );
}
