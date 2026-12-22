'use client';

import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { PosPinSettings } from '@/features/settings/components/PosPinSettings';
import { useI18n } from '@/i18n';
import { adminOverviewCrumb } from '@/shared/adminShellLabels';

export default function PosPinSettingsPage() {
  const { t } = useI18n();
  const breadcrumbs = [
    adminOverviewCrumb(t),
    { title: t('nav.settingsHub'), href: '/settings' },
    { title: t('settings.posPin.pageTitle') },
  ];

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 24 }}>
      <AdminPageHeader title={t('settings.posPin.pageTitle')} breadcrumbs={breadcrumbs} />
      <PosPinSettings />
    </div>
  );
}
