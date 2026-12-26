'use client';

import { Button, Result } from 'antd';
import Link from 'next/link';
import { useEffect } from 'react';

import { useI18n } from '@/i18n';
import { captureException } from '@/lib/monitoring/reportToSentry';

export default function ProtectedRouteError({
  error,
  reset,
}: {
  error: Error & { digest?: string };
  reset: () => void;
}) {
  const { t } = useI18n();

  useEffect(() => {
    captureException(error, {
      tags: {
        source: 'route-error',
        boundary: 'protected',
        ...(error.digest ? { digest: error.digest } : {}),
      },
    });
  }, [error]);

  return (
    <Result
      status="error"
      title={t('common.routeError.title')}
      subTitle={t('common.routeError.description')}
      extra={[
        <Button key="retry" type="primary" onClick={() => reset()}>
          {t('common.buttons.retry')}
        </Button>,
        <Link key="home" href="/dashboard">
          <Button>{t('common.routeError.backHome')}</Button>
        </Link>,
      ]}
    />
  );
}
