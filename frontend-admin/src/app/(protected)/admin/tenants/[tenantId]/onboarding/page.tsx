'use client';

import { ArrowLeftOutlined } from '@ant-design/icons';
import { Alert, Button } from 'antd';
import Link from 'next/link';
import { useParams } from 'next/navigation';

import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { AdminPageShell } from '@/components/admin-layout/AdminPageShell';
import { isSuperAdmin } from '@/features/auth/constants/roles';
import { useAuth } from '@/features/auth/hooks/useAuth';
import { TenantOnboardingWizard } from '@/features/super-admin/components/TenantOnboardingWizard/TenantOnboardingWizard';
import { useI18n } from '@/i18n';
import { buildPlatformAdminBreadcrumbs } from '@/shared/adminPlatformBreadcrumbs';
import { PERMISSIONS, hasPermission } from '@/shared/auth/permissions';

export default function TenantOnboardingResumePage() {
  const { t } = useI18n();
  const { user } = useAuth();
  const params = useParams();
  const tenantId = typeof params.tenantId === 'string' ? params.tenantId : '';
  const canAccess = isSuperAdmin(user?.role) || hasPermission(user, PERMISSIONS.SYSTEM_CRITICAL);

  if (!canAccess) {
    return (
      <AdminPageShell>
        <Alert
          type="error"
          title={t('tenants.accessDenied.title')}
          description={t('tenants.accessDenied.body')}
        />
      </AdminPageShell>
    );
  }

  if (!tenantId) {
    return (
      <AdminPageShell>
        <Alert type="error" title={t('tenants.users.errors.invalidTenant')} />
      </AdminPageShell>
    );
  }

  return (
    <AdminPageShell>
      <AdminPageHeader
        title={t('tenants.posOnboarding.title')}
        breadcrumbs={buildPlatformAdminBreadcrumbs(t, 'administration', [
          { title: t('tenants.page.title'), href: '/admin/tenants' },
          { title: tenantId, href: `/admin/tenants/${tenantId}` },
          { title: t('tenants.posOnboarding.title') },
        ])}
        actions={
          <Link href={`/admin/tenants/${tenantId}`}>
            <Button icon={<ArrowLeftOutlined />}>{t('tenants.users.actions.back')}</Button>
          </Link>
        }
      />
      <Alert type="info" showIcon style={{ marginBottom: 16 }} title={t('tenants.posOnboarding.subtitle')} />
      <TenantOnboardingWizard tenantId={tenantId} />
    </AdminPageShell>
  );
}
