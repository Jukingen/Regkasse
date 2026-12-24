'use client';

import { Tag } from 'antd';
import Link from 'next/link';
import React from 'react';

import { useI18n } from '@/i18n';

export type TenantFiskalyCredentialBadgeProps = {
  tenantId: string;
  status?: string | null;
  canOpenCredentialPage: boolean;
  showPresent?: boolean;
};

export function fiskalyCredentialEntryHref(tenantId: string): string {
  return `/admin/tenants/${tenantId}/onboarding`;
}

export function TenantFiskalyCredentialBadge({
  tenantId,
  status,
  canOpenCredentialPage,
  showPresent = false,
}: TenantFiskalyCredentialBadgeProps) {
  const { t } = useI18n();

  if (status !== 'missing' && !(showPresent && status === 'present')) {
    return null;
  }

  const missing = status === 'missing';

  return (
    <span>
      <Tag variant="filled" color={missing ? 'warning' : 'success'}>
        {missing
          ? t('tenants.fiskalyCredentials.missing')
          : t('tenants.fiskalyCredentials.present')}
      </Tag>
      {missing && canOpenCredentialPage ? (
        <Link href={fiskalyCredentialEntryHref(tenantId)}>
          {t('tenants.fiskalyCredentials.link')}
        </Link>
      ) : null}
    </span>
  );
}
