'use client';

import { DeleteOutlined } from '@ant-design/icons';
import { useMutation } from '@tanstack/react-query';
import { Button } from 'antd';
import { useState } from 'react';

import { deleteOrphanedTseDevices, previewOrphanedTseDevices } from '@/features/users/api/devCleanup';
import { useAntdApp } from '@/hooks/useAntdApp';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n/I18nProvider';
import { technicalConsole } from '@/shared/dev/technicalConsole';

export function OrphanedTseDevicesCleanupButton() {
  const isDevelopmentBuild = process.env.NODE_ENV === 'development';
  const { message, modal } = useAntdApp();
  const { isSuperAdmin } = usePermissions();
  const { t } = useI18n();
  const [previewing, setPreviewing] = useState(false);

  const cleanupMutation = useMutation({
    mutationFn: deleteOrphanedTseDevices,
    onSuccess: (result) => {
      message.success(
        t('users.dev.orphanedTseCleanupSuccess', {
          devices: result.deletedDevices,
          samples: result.deletedHealthSamples,
        })
      );
    },
    onError: (error) => {
      technicalConsole.error('Dev orphaned TSE device cleanup failed', error);
      message.error(t('users.dev.orphanedTseCleanupError'));
    },
  });

  if (!isDevelopmentBuild || !isSuperAdmin) {
    return null;
  }

  const handleClick = async () => {
    setPreviewing(true);
    try {
      const preview = await previewOrphanedTseDevices();
      modal.confirm({
        title: t('users.dev.orphanedTseCleanupConfirmTitle'),
        content: t('users.dev.orphanedTseCleanupConfirmContent', {
          devices: preview.orphanedDevices,
          samples: preview.orphanedHealthSamples,
        }),
        okText: t('users.dev.orphanedTseCleanupConfirmOk'),
        cancelText: t('users.dev.orphanedTseCleanupConfirmCancel'),
        okButtonProps: { danger: true },
        onOk: () => cleanupMutation.mutateAsync(),
      });
    } catch (error) {
      technicalConsole.error('Dev orphaned TSE device preview failed', error);
      message.error(t('users.dev.orphanedTseCleanupError'));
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
      {t('users.dev.orphanedTseCleanupButton')}
    </Button>
  );
}
