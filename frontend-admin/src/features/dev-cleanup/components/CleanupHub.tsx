'use client';

import { Alert, Button, Card, Space, Typography } from 'antd';
import { useState } from 'react';

import { isDevelopment } from '@/features/auth/services/devTenant';
import {
  deleteLoadTestCashRegisters,
  deleteLoadTestTenants,
  deleteLoadTestUsers,
  deleteOrphanedTseDevices,
  previewLoadTestCashRegisters,
  previewLoadTestTenants,
  previewLoadTestUsers,
  previewOrphanedTseDevices,
} from '@/features/users/api/devCleanup';
import { useAntdApp } from '@/hooks/useAntdApp';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n/I18nProvider';
import { NotFoundAccessView } from '@/shared/auth/NotFoundAccessView';
import { technicalConsole } from '@/shared/dev/technicalConsole';

type CountMap = Record<string, number>;

type CleanupCardModel = {
  key: string;
  titleKey: 'users.dev.hubUsersTitle' | 'users.dev.hubRegistersTitle' | 'users.dev.hubTseTitle' | 'users.dev.hubTenantsTitle';
  descriptionKey:
    | 'users.dev.hubUsersDescription'
    | 'users.dev.hubRegistersDescription'
    | 'users.dev.hubTseDescription'
    | 'users.dev.hubTenantsDescription';
  warningKey:
    | 'users.dev.hubUsersWarning'
    | 'users.dev.hubRegistersWarning'
    | 'users.dev.hubTseWarning'
    | 'users.dev.hubTenantsWarning';
  previewPath: string;
  deletePath: string;
  deletedField: string;
  preview: () => Promise<CountMap>;
  remove: () => Promise<CountMap>;
};

const cards: CleanupCardModel[] = [
  {
    key: 'users',
    titleKey: 'users.dev.hubUsersTitle',
    descriptionKey: 'users.dev.hubUsersDescription',
    warningKey: 'users.dev.hubUsersWarning',
    previewPath: '/api/dev/cleanup/load-test-users',
    deletePath: '/api/dev/cleanup/load-test-users',
    deletedField: 'deleted',
    preview: () => numericFields(previewLoadTestUsers),
    remove: () => numericFields(deleteLoadTestUsers),
  },
  {
    key: 'registers',
    titleKey: 'users.dev.hubRegistersTitle',
    descriptionKey: 'users.dev.hubRegistersDescription',
    warningKey: 'users.dev.hubRegistersWarning',
    previewPath: '/api/dev/cleanup/load-test-cash-registers',
    deletePath: '/api/dev/cleanup/load-test-cash-registers',
    deletedField: 'deletedRegisters',
    preview: () => numericFields(previewLoadTestCashRegisters),
    remove: () => numericFields(deleteLoadTestCashRegisters),
  },
  {
    key: 'tse',
    titleKey: 'users.dev.hubTseTitle',
    descriptionKey: 'users.dev.hubTseDescription',
    warningKey: 'users.dev.hubTseWarning',
    previewPath: '/api/dev/cleanup/orphaned-tse-devices',
    deletePath: '/api/dev/cleanup/orphaned-tse-devices',
    deletedField: 'deletedDevices',
    preview: () => numericFields(previewOrphanedTseDevices),
    remove: () => numericFields(deleteOrphanedTseDevices),
  },
  {
    key: 'tenants',
    titleKey: 'users.dev.hubTenantsTitle',
    descriptionKey: 'users.dev.hubTenantsDescription',
    warningKey: 'users.dev.hubTenantsWarning',
    previewPath: '/api/dev/cleanup/load-test-tenants',
    deletePath: '/api/dev/cleanup/load-test-tenants',
    deletedField: 'deletedTenants',
    preview: () => numericFields(previewLoadTestTenants),
    remove: () => numericFields(deleteLoadTestTenants),
  },
];

function countEntries(value: CountMap): Array<[string, number]> {
  return Object.entries(value).filter((entry): entry is [string, number] => typeof entry[1] === 'number');
}

async function numericFields(load: () => Promise<object>): Promise<CountMap> {
  const value = await load();
  const counts: CountMap = {};
  for (const [key, item] of Object.entries(value)) {
    if (typeof item === 'number') counts[key] = item;
  }
  return counts;
}

export function CleanupHub() {
  const { t } = useI18n();
  const { message, modal } = useAntdApp();
  const { isSuperAdmin } = usePermissions();
  const [previews, setPreviews] = useState<Record<string, CountMap>>({});
  const [busyKey, setBusyKey] = useState<string | null>(null);

  if (!isDevelopment() || !isSuperAdmin) {
    return <NotFoundAccessView compact />;
  }

  const runPreview = async (card: CleanupCardModel) => {
    setBusyKey(card.key);
    try {
      const preview = await card.preview();
      setPreviews((current) => ({ ...current, [card.key]: preview }));
    } catch (error) {
      technicalConsole.error(`Dev cleanup preview failed: ${card.previewPath}`, error);
      message.error(t('users.dev.hubError'));
    } finally {
      setBusyKey(null);
    }
  };

  const runDelete = (card: CleanupCardModel) => {
    modal.confirm({
      title: t(card.titleKey),
      content: t(card.warningKey),
      okText: t('users.dev.hubDelete'),
      cancelText: t('users.dev.loadTestCleanupConfirmCancel'),
      okButtonProps: { danger: true },
      onOk: async () => {
        setBusyKey(card.key);
        try {
          const result = await card.remove();
          const deleted = result[card.deletedField] ?? 0;
          if (deleted > 0) {
            message.success(`${t(card.titleKey)}: ${deleted}`);
          } else {
            message.warning(t('users.dev.hubNoneDeleted'));
          }
          setPreviews((current) => {
            const next = { ...current };
            delete next[card.key];
            return next;
          });
        } catch (error) {
          technicalConsole.error(`Dev cleanup delete failed: ${card.deletePath}`, error);
          message.error(t('users.dev.hubError'));
        } finally {
          setBusyKey(null);
        }
      },
    });
  };

  return (
    <div style={{ padding: 24 }}>
      <Typography.Title level={3}>{t('users.dev.hubTitle')}</Typography.Title>
      <Alert type="warning" showIcon title={t('users.dev.hubIntro')} style={{ marginBottom: 16 }} />
      <Space orientation="vertical" size={16} style={{ width: '100%' }}>
        {cards.map((card) => {
          const preview = previews[card.key];
          return (
            <Card key={card.key} title={t(card.titleKey)}>
              <Typography.Paragraph>{t(card.descriptionKey)}</Typography.Paragraph>
              <Typography.Paragraph type="secondary">{t(card.warningKey)}</Typography.Paragraph>
              <Typography.Paragraph type="warning">{t('users.dev.hubProtected')}</Typography.Paragraph>
              {preview ? (
                <ul>
                  {countEntries(preview).map(([name, count]) => (
                    <li key={name}>
                      {name}: {count}
                    </li>
                  ))}
                </ul>
              ) : null}
              <Space>
                <Button
                  onClick={() => {
                    void runPreview(card);
                  }}
                  loading={busyKey === card.key}
                >
                  {t('users.dev.hubPreview')}
                </Button>
                <Button
                  danger
                  data-testid={`cleanup-delete-${card.key}`}
                  disabled={!preview || busyKey === card.key}
                  onClick={() => runDelete(card)}
                >
                  {t('users.dev.hubDelete')}
                </Button>
              </Space>
            </Card>
          );
        })}
      </Space>
    </div>
  );
}
