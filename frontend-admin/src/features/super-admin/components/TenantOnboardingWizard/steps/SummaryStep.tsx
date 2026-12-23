'use client';

import { Alert, Descriptions } from 'antd';
import React from 'react';

import { useI18n } from '@/i18n';

import type { TenantOnboardingWizardDraft } from '../wizardTypes';

export function SummaryStep({
  draft,
  tenantId,
  adminPassword,
  cashierPassword,
  optionalSkipped,
  profileLabel,
}: {
  draft: TenantOnboardingWizardDraft;
  tenantId: string;
  adminPassword?: string | null;
  cashierPassword?: string | null;
  optionalSkipped: boolean;
  profileLabel?: string;
}) {
  const { t } = useI18n();

  return (
    <>
      <Alert
        type="success"
        showIcon
        style={{ marginBottom: 16 }}
        title={t('tenants.posOnboarding.summaryHint')}
      />
      <Descriptions column={1} bordered size="small">
        <Descriptions.Item label={t('tenants.posOnboarding.steps.country')}>
          {draft.countryCode} / {draft.vatRegime}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.tenant')}>
          {draft.name} ({draft.slug})
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.company')}>
          {draft.companyName} · {draft.companyTaxNumber}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.vertical')}>
          {profileLabel ? t(profileLabel) : draft.profileId}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.cashier')}>
          {draft.cashierEmail}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.startbeleg')}>
          {draft.countryCode === 'AT'
            ? t('tenants.posOnboarding.summaryStartbelegDone')
            : t('tenants.posOnboarding.startbelegSkippedNonAt')}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.steps.optional')}>
          {optionalSkipped
            ? t('tenants.posOnboarding.optionalSkipped')
            : t('tenants.posOnboarding.optionalSaved')}
        </Descriptions.Item>
        <Descriptions.Item label={t('tenants.posOnboarding.fields.tenantId')}>{tenantId}</Descriptions.Item>
      </Descriptions>
      {adminPassword ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginTop: 16 }}
          title={t('tenants.posOnboarding.adminPasswordOnce', { password: adminPassword })}
        />
      ) : null}
      {cashierPassword ? (
        <Alert
          type="warning"
          showIcon
          style={{ marginTop: 8 }}
          title={t('tenants.posOnboarding.cashierPasswordOnce', { password: cashierPassword })}
        />
      ) : null}
    </>
  );
}
