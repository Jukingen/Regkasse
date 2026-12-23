'use client';

import {
  CheckCircleFilled,
  CopyOutlined,
  EyeInvisibleOutlined,
  EyeOutlined,
  LoginOutlined,
  MailOutlined,
  PlusOutlined,
} from '@ant-design/icons';
import { Alert, Button, Input, Modal, Space, Typography } from 'antd';
import Link from 'next/link';
/**
 * Post-create success: one-time credentials, first steps, and primary actions.
 */
import React, { useCallback, useMemo, useState } from 'react';

import {
  type TenantProvisioning,
  buildTenantPortalUrl,
  formatTenantProvisioningHandoff,
} from '@/features/super-admin/api/adminTenants';
import { CopyIconButton } from '@/features/super-admin/components/CopyIconButton';
import { useAntdApp } from '@/hooks/useAntdApp';
import { useI18n } from '@/i18n';
import { getTenantAppBaseDomain } from '@/lib/auth/impersonationHandoff';
import styles from '@/styles/tenant-form.module.css';

export type TenantOnboardingSuccessState = {
  tenantId: string;
  tenantName: string;
  slug: string;
  contactEmail: string;
  provisioning: TenantProvisioning | null;
  demoSeeded?: boolean;
};

export type OnboardingSuccessModalProps = {
  success: TenantOnboardingSuccessState | null;
  onClose: () => void;
  onCreateAnother?: () => void;
  onSwitchToTenant?: (tenantId: string) => void;
  switchToTenantLoading?: boolean;
};

function resolveAdminLoginUrl(): string {
  if (typeof window !== 'undefined' && window.location?.origin) {
    return `${window.location.origin}/login`;
  }
  return `https://admin.${getTenantAppBaseDomain()}/login`;
}

export function OnboardingSuccessModal({
  success,
  onClose,
  onCreateAnother,
  onSwitchToTenant,
  switchToTenantLoading = false,
}: OnboardingSuccessModalProps) {
  const { message } = useAntdApp();

  const { t } = useI18n();
  const [passwordVisible, setPasswordVisible] = useState(false);

  const portalUrl = useMemo(() => (success ? buildTenantPortalUrl(success.slug) : ''), [success]);
  const adminLoginUrl = useMemo(() => resolveAdminLoginUrl(), []);

  const handoffText = useMemo(() => {
    if (!success?.provisioning) {
      return '';
    }
    return formatTenantProvisioningHandoff(
      success.tenantName,
      success.slug,
      success.provisioning,
      success.contactEmail
    );
  }, [success]);

  const compactCopyText = useMemo(() => {
    if (!success?.provisioning) {
      return '';
    }
    return [
      success.provisioning.adminEmail,
      success.provisioning.generatedPassword,
      adminLoginUrl,
    ].join('\n');
  }, [success, adminLoginUrl]);

  const handleClose = useCallback(() => {
    setPasswordVisible(false);
    onClose();
  }, [onClose]);

  const handleCreateAnother = useCallback(() => {
    setPasswordVisible(false);
    onClose();
    onCreateAnother?.();
  }, [onClose, onCreateAnother]);

  const handleSwitchToTenant = useCallback(() => {
    if (!success?.tenantId) {
      return;
    }
    onSwitchToTenant?.(success.tenantId);
  }, [success?.tenantId, onSwitchToTenant]);

  const copyHandoff = useCallback(async () => {
    const text = compactCopyText || handoffText;
    if (!text) {
      return;
    }
    try {
      await navigator.clipboard.writeText(text);
      message.success(t('tenants.provisioning.copySuccess'));
    } catch {
      message.error(t('tenants.provisioning.copyFailed'));
    }
  }, [compactCopyText, handoffText, message, t]);

  const notifyEmail = success?.contactEmail?.trim() || success?.provisioning?.adminEmail;
  const welcomeEmailSent = success?.provisioning?.welcomeEmailSent === true;
  const demoProductCount = success?.provisioning?.productIds?.length ?? 0;
  const demoMenuImported = demoProductCount > 3;

  return (
    <Modal
      title={null}
      open={!!success}
      onCancel={handleClose}
      width={640}
      destroyOnHidden
      footer={
        success
          ? [
              <Button key="another" icon={<PlusOutlined />} onClick={handleCreateAnother}>
                {t('tenants.provisioning.createAnother')}
              </Button>,
              <Link key="onboarding" href={`/admin/tenants/${success.tenantId}/onboarding`}>
                <Button>{t('tenants.posOnboarding.continueAfterCreate')}</Button>
              </Link>,
              <Button
                key="switch"
                type="primary"
                icon={<LoginOutlined />}
                loading={switchToTenantLoading}
                disabled={!success.tenantId || !onSwitchToTenant}
                onClick={handleSwitchToTenant}
              >
                {t('tenants.provisioning.switchToTenant')}
              </Button>,
            ]
          : null
      }
    >
      {success ? (
        <Space orientation="vertical" size="large" style={{ width: '100%' }}>
          <Alert
            type="success"
            showIcon
            icon={<CheckCircleFilled />}
            title={t('tenants.provisioning.successHeadline', { name: success.tenantName })}
          />

          {success.demoSeeded ? (
            <Alert type="success" showIcon title={t('tenants.provisioning.demoReady')} />
          ) : null}

          {demoMenuImported ? (
            <Alert
              type="info"
              showIcon
              title={t('tenants.provisioning.demoMenuImported', { count: demoProductCount })}
            />
          ) : null}

          {!success.provisioning ? (
            <Alert type="warning" showIcon title={t('tenants.provisioning.missingWarning')} />
          ) : (
            <>
              <div>
                <Typography.Title level={5} className={styles.successSectionTitle}>
                  {t('tenants.provisioning.credentialsTitle')}
                </Typography.Title>
                <div className={styles.successPanel}>
                  <div className={styles.successCredentialRow}>
                    <Typography.Text strong>
                      {t('tenants.provisioning.usernameLabel')}:
                    </Typography.Text>
                    <Typography.Text>{success.provisioning.adminEmail}</Typography.Text>
                    <CopyIconButton
                      text={success.provisioning.adminEmail}
                      ariaLabel={t('tenants.provisioning.copyEmail')}
                    />
                  </div>
                  <div className={styles.successCredentialRow}>
                    <Typography.Text strong>{t('tenants.provisioning.password')}:</Typography.Text>
                    <Space.Compact style={{ flex: 1, minWidth: 0 }}>
                      <Input
                        readOnly
                        size="small"
                        type={passwordVisible ? 'text' : 'password'}
                        value={success.provisioning.generatedPassword}
                        aria-label={t('tenants.provisioning.password')}
                      />
                      <Button
                        size="small"
                        icon={passwordVisible ? <EyeInvisibleOutlined /> : <EyeOutlined />}
                        onClick={() => setPasswordVisible((v) => !v)}
                        aria-label={
                          passwordVisible
                            ? t('tenants.provisioning.hidePassword')
                            : t('tenants.provisioning.showPassword')
                        }
                      />
                      <CopyIconButton
                        text={success.provisioning.generatedPassword}
                        ariaLabel={t('tenants.provisioning.copyPassword')}
                      />
                    </Space.Compact>
                  </div>
                  <div className={styles.successCredentialRow}>
                    <Typography.Text strong>
                      {t('tenants.provisioning.loginUrlLabel')}:
                    </Typography.Text>
                    <Typography.Link
                      href={adminLoginUrl}
                      target="_blank"
                      rel="noopener noreferrer"
                      copyable={{ text: adminLoginUrl }}
                    >
                      {adminLoginUrl}
                    </Typography.Link>
                  </div>
                  {portalUrl ? (
                    <div className={styles.successCredentialRow}>
                      <Typography.Text strong>
                        {t('tenants.provisioning.tenantPortalLabel')}:
                      </Typography.Text>
                      <Typography.Link
                        href={portalUrl}
                        target="_blank"
                        rel="noopener noreferrer"
                        copyable={{ text: portalUrl }}
                      >
                        {portalUrl}
                      </Typography.Link>
                    </div>
                  ) : null}
                </div>
                <Alert
                  type="warning"
                  showIcon
                  style={{ marginTop: 12 }}
                  title={t('tenants.provisioning.passwordWarning')}
                />
                {success.provisioning.forcePasswordChangeOnNextLogin ? (
                  <Typography.Paragraph type="secondary" style={{ marginTop: 8, marginBottom: 0 }}>
                    {t('tenants.provisioning.forcePasswordChange')}
                  </Typography.Paragraph>
                ) : null}
              </div>

              <div>
                <Typography.Title level={5} className={styles.successSectionTitle}>
                  {t('tenants.provisioning.firstStepsTitle')}
                </Typography.Title>
                <ol className={styles.successStepsList}>
                  <li>{t('tenants.provisioning.firstStepLoginAdmin')}</li>
                  <li>{t('tenants.provisioning.firstStepCompanySettings')}</li>
                  <li>{t('tenants.provisioning.firstStepCashRegister')}</li>
                  <li>{t('tenants.provisioning.firstStepStartPos')}</li>
                </ol>
              </div>

              {notifyEmail ? (
                <Typography.Paragraph
                  className={styles.successEmailNote}
                  style={{ marginBottom: 0 }}
                >
                  {welcomeEmailSent
                    ? t('tenants.provisioning.emailSent', { email: notifyEmail })
                    : t('tenants.provisioning.emailNotSent', { email: notifyEmail })}
                </Typography.Paragraph>
              ) : null}

              <Space wrap>
                <Button type="link" icon={<CopyOutlined />} onClick={() => void copyHandoff()} style={{ padding: 0 }}>
                  {t('tenants.provisioning.copyAll')}
                </Button>
                <Button
                  type="link"
                  icon={<MailOutlined />}
                  disabled
                  title={t('tenants.provisioning.emailCredentialsDisabled')}
                  style={{ padding: 0 }}
                >
                  {t('tenants.provisioning.emailCredentials')}
                </Button>
              </Space>
            </>
          )}
        </Space>
      ) : null}
    </Modal>
  );
}
