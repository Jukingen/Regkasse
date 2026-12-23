'use client';

import { Form, Input } from 'antd';
import React from 'react';

import { useCountryVatIdValidation } from '@/features/settings/hooks/useCountryVatIdValidation';
import { useI18n } from '@/i18n';

export function CompanyStep({ country }: { country?: string }) {
  const { t } = useI18n();
  const { rules: vatRules } = useCountryVatIdValidation({ country, required: false });

  return (
    <>
      <Form.Item
        name="companyName"
        label={t('tenants.posOnboarding.fields.companyName')}
        rules={[{ required: true, message: t('tenants.posOnboarding.validation.companyName') }]}
      >
        <Input maxLength={100} />
      </Form.Item>
      <Form.Item
        name="companyAddress"
        label={t('tenants.posOnboarding.fields.companyAddress')}
        rules={[{ required: true, message: t('tenants.posOnboarding.validation.companyAddress') }]}
      >
        <Input maxLength={200} />
      </Form.Item>
      <Form.Item
        name="companyTaxNumber"
        label={t('tenants.posOnboarding.fields.companyTaxNumber')}
        rules={[
          { required: true, message: t('tenants.posOnboarding.validation.companyTaxNumber') },
          ...vatRules,
        ]}
      >
        <Input maxLength={20} />
      </Form.Item>
      <Form.Item name="companyVatNumber" label={t('tenants.posOnboarding.fields.companyVatNumber')}>
        <Input maxLength={20} />
      </Form.Item>
      <Form.Item name="thankYouMessage" label={t('tenants.posOnboarding.fields.thankYouMessage')}>
        <Input.TextArea maxLength={500} rows={2} />
      </Form.Item>
    </>
  );
}
