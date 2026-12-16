'use client';

import { DeleteOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Button } from 'antd';
import { useState } from 'react';

import { deleteLoadTestUsers, previewLoadTestUsers } from '@/features/users/api/devCleanup';
import { listQueryKey } from '@/features/users/api/usersGateway';
import { useAntdApp } from '@/hooks/useAntdApp';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n/I18nProvider';
import { technicalConsole } from '@/shared/dev/technicalConsole';

type LoadTestUsersCleanupButtonProps = {
  /** Super-admin unified users view (invalidates platform user queries). */
  invalidatePlatformUsers?: boolean;
  onTenantListRefetch?: () => void;
};

export function LoadTestUsersCleanupButton({
  invalidatePlatformUsers = false,
  onTenantListRefetch,
}: LoadTestUsersCleanupButtonProps) {
  const isDevelopmentBuild = process.env.NODE_ENV === 'development';
  const { message, modal } = useAntdApp();
  const { isSuperAdmin } = usePermissions();
  const { t } = useI18n();
  const queryClient = useQueryClient();
  const [previewing, setPreviewing] = useState(false);

  const cleanupMutation = useMutation({
    mutationFn: deleteLoadTestUsers,
    onSuccess: async (result) => {
      const counts = {
        deleted: result.deleted,
        skippedFiscal: result.skippedFiscal,
        skippedCustomerLink: result.skippedCustomerLink,
        skippedRestrict: result.skippedRestrict,
      };
      if (result.deleted > 0) {
        message.success(t('users.dev.loadTestCleanupSuccess', counts));
      } else {
        message.warning(t('users.dev.loadTestCleanupNoneDeleted', counts));
      }
      if (invalidatePlatformUsers) {
        await queryClient.invalidateQueries({ queryKey: ['admin', 'users'] });
      } else {
        await queryClient.invalidateQueries({ queryKey: listQueryKey });
      }
      onTenantListRefetch?.();
    },
    onError: (error) => {
      technicalConsole.error('Dev load-test user cleanup failed', error);
      message.error(t('users.dev.loadTestCleanupError'));
    },
  });

  if (!isDevelopmentBuild || !isSuperAdmin) {
    return null;
  }

  const handleClick = async () => {
    setPreviewing(true);
    try {
      const preview = await previewLoadTestUsers();
      modal.confirm({
        title: t('users.dev.loadTestCleanupConfirmTitle'),
        content: t('users.dev.loadTestCleanupConfirmContent', {
          deletable: preview.deletable,
          skippedFiscal: preview.skippedFiscal,
          skippedCustomerLink: preview.skippedCustomerLink,
          skippedRestrict: preview.skippedRestrict,
        }),
        okText: t('users.dev.loadTestCleanupConfirmOk'),
        cancelText: t('users.dev.loadTestCleanupConfirmCancel'),
        okButtonProps: { danger: true },
        onOk: () => cleanupMutation.mutateAsync(),
      });
    } catch (error) {
      technicalConsole.error('Dev load-test user preview failed', error);
      message.error(t('users.dev.loadTestCleanupError'));
    } finally {
      setPreviewing(false);
    }
  };

  return (
    <Button
      danger
      icon={<DeleteOutlined />}
      loading={previewing || cleanupMutation.isPending}
      onClick={() => {
        void handleClick();
      }}
    >
      {t('users.dev.loadTestCleanupButton')}
    </Button>
  );
}
