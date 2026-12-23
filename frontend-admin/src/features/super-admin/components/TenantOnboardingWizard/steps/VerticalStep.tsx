'use client';

import { Form, Select } from 'antd';
import React from 'react';

import { VERTICAL_PROFILE_CATALOG } from '@/features/vertical-profiles/verticalProfileCatalog';
import { useI18n } from '@/i18n';

export function VerticalStep() {
  const { t } = useI18n();

  return (
    <Form.Item
      name="profileId"
      label={t('tenants.posOnboarding.fields.profileId')}
      rules={[{ required: true, message: t('tenants.posOnboarding.validation.profileId') }]}
    >
      <Select
        options={VERTICAL_PROFILE_CATALOG.map((entry) => ({
          value: entry.id,
          label: t(entry.labelKey),
        }))}
      />
    </Form.Item>
  );
}
