'use client';

import { DeleteOutlined } from '@ant-design/icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Button } from 'antd';
import { useState } from 'react';

import { deleteLoadTestCashRegisters, previewLoadTestCashRegisters } from '@/features/users/api/devCleanup';
import { useAntdApp } from '@/hooks/useAntdApp';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n/I18nProvider';
import { technicalConsole } from '@/shared/dev/technicalConsole';

export function LoadTestCashRegistersCleanupButton() {
  const isDevelopmentBuild = process.env.NODE_ENV === 'development';
  const { message, modal } = useAntdApp();
  const { isSuperAdmin } = usePermissions();
  const { t } = useI18n();
  const queryClient = useQueryClient();
  const [previewing, setPreviewing] = useState(false);

  const cleanupMutation = useMutation({
    mutationFn: deleteLoadTestCashRegisters,
    onSuccess: async (result) => {
      message.success(
        t('users.dev.loadTestRegisterCleanupSuccess', {
          registers: result.deletedRegisters,
          rows: result.deletedDependentRows,
        })
      );
      await queryClient.invalidateQueries({ queryKey: ['admin', 'cash-registers'] });
    },
    onError: (error) => {
      technicalConsole.error('Dev load-test cash register cleanup failed', error);
      message.error(t('users.dev.loadTestRegisterCleanupError'));
    },
  });

  if (!isDevelopmentBuild || !isSuperAdmin) {
    return null;
  }

  const handleClick = async () => {
    setPreviewing(true);
    try {
      const preview = await previewLoadTestCashRegisters();
      modal.confirm({
        title: t('users.dev.loadTestRegisterCleanupConfirmTitle'),
        content: t('users.dev.loadTestRegisterCleanupConfirmContent', {
          registers: preview.totalRegisters,
          rows: preview.totalDependentRows,
        }),
        okText: t('users.dev.loadTestRegisterCleanupConfirmOk'),
        cancelText: t('users.dev.loadTestRegisterCleanupConfirmCancel'),
        okButtonProps: { danger: true },
        onOk: () => cleanupMutation.mutateAsync(),
      });
    } catch (error) {
      technicalConsole.error('Dev load-test cash register preview failed', error);
      message.error(t('users.dev.loadTestRegisterCleanupError'));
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
      {t('users.dev.loadTestRegisterCleanupButton')}
    </Button>
  );
}
