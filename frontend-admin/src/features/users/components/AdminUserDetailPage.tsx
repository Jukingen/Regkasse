'use client';

import { ArrowLeftOutlined, EditOutlined } from '@ant-design/icons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Descriptions, Space, Tag, Typography } from 'antd';
import Link from 'next/link';
import { useParams } from 'next/navigation';
import React, { useState } from 'react';

import { ConfirmDialog } from '@/components/ConfirmDialog';
import { CardSkeleton } from '@/components/Skeleton';
import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { AdminPageShell } from '@/components/admin-layout/AdminPageShell';
import { isSuperAdmin } from '@/features/auth/constants/roles';
import { useAuth } from '@/features/auth/hooks/useAuth';
import { useAdminUserSessionActions } from '@/features/sessions/hooks/useAdminSessions';
import { adminUsersQueryKeys, getAdminUserById, resetUserTableLayout } from '@/features/users/api/users';
import { EditUsernameModal } from '@/features/users/components/EditUsernameModal';
import { UserActivityTimeline } from '@/features/users/components/UserActivityTimeline';
import { UserTenantSummary } from '@/features/users/components/UserTenantSummary';
import { useAdminUserTenants } from '@/features/users/hooks/useAdminUserTenants';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { formatDateTime } from '@/i18n/formatting';
import { adminOverviewCrumb } from '@/shared/adminShellLabels';
import { PERMISSIONS } from '@/shared/auth/permissions';
import { useUsersPolicy } from '@/shared/auth/usersPolicy';

function isNotFoundError(error: unknown): boolean {
  const status =
    (error as { response?: { status?: number } })?.response?.status ??
    (error as { normalized?: { status?: number } })?.normalized?.status;
  return status === 404;
}

function displayName(
  firstName?: string | null,
  lastName?: string | null,
  userName?: string | null
): string {
  const name = `${firstName ?? ''} ${lastName ?? ''}`.trim();
  return name || userName?.trim() || '—';
}

export function AdminUserDetailPage() {
  const { t, formatLocale } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const params = useParams();
  const queryClient = useQueryClient();
  const { user: currentUser } = useAuth();
  const policy = useUsersPolicy();
  const userId = typeof params.id === 'string' ? params.id : '';

  const [usernameModalOpen, setUsernameModalOpen] = useState(false);
  const [sessionConfirm, setSessionConfirm] = useState<'terminateAll' | 'forceLogout' | null>(
    null
  );
  const [layoutConfirm, setLayoutConfirm] = useState(false);
  const canResetTableLayout = hasPermission(PERMISSIONS.POS_UI_MANAGE);

  const canAccess = policy.canView && isSuperAdmin(currentUser?.role);
  const { terminateAll: terminateUserSessions, forceLogout } = useAdminUserSessionActions(
    userId,
    canAccess && !!userId
  );
  const resetTableLayout = useMutation({
    mutationFn: () => resetUserTableLayout(userId),
    onSuccess: () => {
      notify.successKey('users.detail.resetTableLayoutSuccess');
      setLayoutConfirm(false);
    },
    onError: (error: unknown) => {
      notify.apiError(error, {
        fallbackKey: 'users.detail.resetTableLayoutError',
        logContext: 'AdminUserDetail.resetTableLayout',
      });
    },
  });

  const userQuery = useQuery({
    queryKey: adminUsersQueryKeys.detail(userId),
    queryFn: () => getAdminUserById(userId),
    enabled: canAccess && !!userId,
  });

  const { data: memberships = [], isLoading: tenantsLoading } = useAdminUserTenants(
    userId,
    canAccess && !!userId
  );

  const user = userQuery.data;
  const title = user
    ? displayName(user.firstName, user.lastName, user.userName)
    : t('users.page.title');

  const invalidateLists = () => {
    void queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
    void queryClient.invalidateQueries({ queryKey: adminUsersQueryKeys.detail(userId) });
  };

  if (!canAccess) {
    return (
      <AdminPageShell>
        <AdminPageHeader
          title={t('users.page.title')}
          breadcrumbs={[adminOverviewCrumb(t), { title: t('users.page.title') }]}
        />
        <Alert
          type="warning"
          showIcon
          title={t('users.page.accessDeniedTitle')}
          description={t('users.page.accessDeniedDescription')}
        />
      </AdminPageShell>
    );
  }

  return (
    <AdminPageShell>
      <AdminPageHeader
        title={title}
        breadcrumbs={[
          adminOverviewCrumb(t),
          { title: t('users.page.title'), href: '/admin/users' },
          { title },
        ]}
        actions={
          <Link href="/admin/users">
            <Button icon={<ArrowLeftOutlined />}>{t('users.detail.backToList')}</Button>
          </Link>
        }
      />

      {userQuery.isLoading ? <CardSkeleton count={1} /> : null}

      {userQuery.isError && isNotFoundError(userQuery.error) ? (
        <Alert
          type="warning"
          showIcon
          title={t('users.detail.notFoundTitle')}
          description={t('users.detail.notFoundDescription')}
          action={
            <Link href="/admin/users">
              <Button size="small">{t('users.detail.backToList')}</Button>
            </Link>
          }
        />
      ) : null}

      {userQuery.isError && !isNotFoundError(userQuery.error) ? (
        <Alert
          type="error"
          showIcon
          title={t('users.detail.errorLoadTitle')}
          action={
            <Button size="small" onClick={() => void userQuery.refetch()}>
              {t('users.list.retry')}
            </Button>
          }
        />
      ) : null}

      {user ? (
        <Space orientation="vertical" size="large" style={{ width: '100%' }}>
          <Card title={t('users.list.details')}>
            <Descriptions column={1} bordered size="small">
              <Descriptions.Item label={t('users.list.columnStatus')}>
                <Tag color={user.isActive ? 'green' : 'red'}>
                  {user.isActive ? t('users.list.statusActive') : t('users.list.statusInactive')}
                </Tag>
              </Descriptions.Item>
              <Descriptions.Item label={t('users.list.columnRole')}>
                <Tag color="gold">{user.role ?? '—'}</Tag>
              </Descriptions.Item>
              <Descriptions.Item label={t('users.tabs.tenant.columnTenant')}>
                <UserTenantSummary
                  userRole={user.role ?? undefined}
                  memberships={memberships}
                  loading={tenantsLoading}
                />
              </Descriptions.Item>
              <Descriptions.Item label={t('users.form.userName')}>
                <Space wrap>
                  <Typography.Text>{user.userName?.trim() || '—'}</Typography.Text>
                  {policy.canEdit && userId ? (
                    <Button
                      type="link"
                      size="small"
                      icon={<EditOutlined />}
                      onClick={() => setUsernameModalOpen(true)}
                    >
                      {t('users.username.editTitle')}
                    </Button>
                  ) : null}
                </Space>
              </Descriptions.Item>
              <Descriptions.Item label={t('users.list.columnEmail')}>
                {user.email ?? '—'}
              </Descriptions.Item>
              <Descriptions.Item label={t('users.form.employeeNumber')}>
                {user.employeeNumber ?? '—'}
              </Descriptions.Item>
              <Descriptions.Item label={t('users.list.columnLastLogin')}>
                {user.lastLoginAt ? formatDateTime(user.lastLoginAt, formatLocale) : '—'}
              </Descriptions.Item>
            </Descriptions>
          </Card>

          <Card title={t('users.sessions.cardTitle')}>
            <Space wrap>
              <Button
                danger
                loading={terminateUserSessions.isPending}
                onClick={() => setSessionConfirm('terminateAll')}
              >
                {t('users.sessions.terminateUserSessions')}
              </Button>
              <Button
                danger
                type="primary"
                loading={forceLogout.isPending}
                onClick={() => setSessionConfirm('forceLogout')}
              >
                {t('users.sessions.forceLogout')}
              </Button>
            </Space>
          </Card>

          {canResetTableLayout ? (
            <Card>
              <Button danger onClick={() => setLayoutConfirm(true)}>
                {t('users.detail.resetTableLayout')}
              </Button>
            </Card>
          ) : null}

          <Card
            title={t('users.activity.tabLabel')}
            extra={
              userId ? (
                <Link href={`/admin/reports/user-activity?userId=${encodeURIComponent(userId)}`}>
                  <Button type="link" size="small">
                    {t('users.activity.openFullReport')}
                  </Button>
                </Link>
              ) : null
            }
          >
            <UserActivityTimeline
              userId={userId}
              userName={displayName(user.firstName, user.lastName, user.userName)}
            />
          </Card>
        </Space>
      ) : null}

      {userId ? (
        <EditUsernameModal
          open={usernameModalOpen}
          userId={userId}
          currentUsername={user?.userName ?? ''}
          userEmail={user?.email}
          onClose={() => setUsernameModalOpen(false)}
          onSuccess={() => {
            invalidateLists();
            setUsernameModalOpen(false);
          }}
        />
      ) : null}

      <ConfirmDialog
        open={sessionConfirm === 'terminateAll'}
        title={t('users.sessions.terminateUserSessionsConfirmTitle')}
        message={t('users.sessions.terminateUserSessionsConfirmContent')}
        type="danger"
        confirmText={t('users.sessions.terminateUserSessions')}
        loading={terminateUserSessions.isPending}
        onConfirm={() => {
          void terminateUserSessions
            .mutateAsync()
            .then((result) => {
              notify.success(
                t('users.sessions.terminatedCount', { count: String(result.terminatedCount) })
              );
              setSessionConfirm(null);
            })
            .catch(() => notify.errorKey('users.sessions.terminateFailed'));
        }}
        onCancel={() => setSessionConfirm(null)}
      />
      <ConfirmDialog
        open={sessionConfirm === 'forceLogout'}
        title={t('users.sessions.forceLogoutConfirmTitle')}
        message={t('users.sessions.forceLogoutConfirmContent')}
        type="danger"
        confirmText={t('users.sessions.forceLogout')}
        loading={forceLogout.isPending}
        onConfirm={() => {
          void forceLogout
            .mutateAsync()
            .then(() => {
              notify.successKey('users.sessions.forceLogoutSuccess');
              setSessionConfirm(null);
            })
            .catch(() => notify.errorKey('users.sessions.forceLogoutFailed'));
        }}
        onCancel={() => setSessionConfirm(null)}
      />
      <ConfirmDialog
        open={layoutConfirm}
        title={t('users.detail.resetTableLayout')}
        message={t('users.detail.resetTableLayoutConfirm')}
        type="danger"
        confirmText={t('users.detail.resetTableLayout')}
        loading={resetTableLayout.isPending}
        onConfirm={() => {
          resetTableLayout.mutate();
        }}
        onCancel={() => setLayoutConfirm(false)}
      />
    </AdminPageShell>
  );
}
