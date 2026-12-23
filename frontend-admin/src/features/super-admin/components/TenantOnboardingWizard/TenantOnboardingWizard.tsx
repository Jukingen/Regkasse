'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Form, Space, Spin, Steps } from 'antd';
import type { FormInstance } from 'antd/es/form';
import { useRouter } from 'next/navigation';
import React, { useCallback, useEffect, useMemo, useState } from 'react';

import { putApiAdminTenantsTenantIdVerticalProfile } from '@/api/generated/admin/admin';
import {
  type AdminTenantDetail,
  type CreateAdminTenantRequest,
  createAdminTenant,
  getAdminTenantById,
} from '@/features/super-admin/api/adminTenants';
import type { CreateTenantFormValues } from '@/features/super-admin/components/createTenantFormTypes';
import {
  assignTenantOnboardingRegister,
  createTenantOnboardingStartbeleg,
  getTenantOnboardingCompanySettings,
  getTenantOnboardingSetupStatus,
  openTenantOnboardingRegister,
  putTenantOnboardingFiskalyCredentials,
  updateTenantOnboardingCompanySettings,
  updateTenantOnboardingPosUi,
} from '@/features/super-admin/api/tenantOnboardingSetup';
import { createTenantUser } from '@/features/super-admin/api/tenantUsers';
import { CreateTenantCountryStep } from '@/features/super-admin/components/CreateTenantCountryStep';
import { TenantFormFields } from '@/features/super-admin/components/TenantFormFields';
import { useTenantCreateFormFields } from '@/features/super-admin/hooks/useTenantCreateFormFields';
import { normalizeTenantSlugInput } from '@/features/super-admin/lib/tenantSlug';
import { VERTICAL_PROFILE_CATALOG } from '@/features/vertical-profiles/verticalProfileCatalog';
import { useCountries } from '@/features/tenancy/hooks/useCountries';
import { useNotify } from '@/hooks/useNotify';
import { useI18n } from '@/i18n';

import { CashierStep } from './steps/CashierStep';
import { CompanyStep } from './steps/CompanyStep';
import { OptionalStep } from './steps/OptionalStep';
import { StartbelegStep } from './steps/StartbelegStep';
import { SummaryStep } from './steps/SummaryStep';
import { VerticalStep } from './steps/VerticalStep';
import {
  TENANT_ONBOARDING_DRAFT_DEFAULTS,
  TENANT_ONBOARDING_WIZARD_STEPS,
  apiErrorMessage,
  type TenantOnboardingWizardDraft,
  type TenantOnboardingWizardStepId,
} from './wizardTypes';

export type TenantOnboardingWizardProps = {
  tenantId?: string;
};

export function TenantOnboardingWizard({ tenantId: initialTenantId }: TenantOnboardingWizardProps) {
  const { t } = useI18n();
  const notify = useNotify();
  const router = useRouter();
  const queryClient = useQueryClient();
  const countriesQuery = useCountries();
  const countries = countriesQuery.data ?? [];
  const [form] = Form.useForm<TenantOnboardingWizardDraft>();
  const [step, setStep] = useState<TenantOnboardingWizardStepId>(
    initialTenantId ? 'company' : 'country'
  );
  const [tenantId, setTenantId] = useState(initialTenantId ?? '');
  const [created, setCreated] = useState<AdminTenantDetail | null>(null);
  const [cashierPassword, setCashierPassword] = useState<string | null>(null);
  const [adminPassword, setAdminPassword] = useState<string | null>(null);
  const [cashierUserId, setCashierUserId] = useState<string | null>(null);
  const [stepError, setStepError] = useState<string | null>(null);
  const [optionalSkipped, setOptionalSkipped] = useState(false);

  const formFields = useTenantCreateFormFields(
    form as unknown as FormInstance<CreateTenantFormValues & { formError?: string }>,
    step === 'tenant' && !tenantId
  );
  const stepIndex = TENANT_ONBOARDING_WIZARD_STEPS.indexOf(step);

  const tenantQuery = useQuery({
    queryKey: ['admin', 'tenants', tenantId, 'onboarding-setup'],
    queryFn: () => getTenantOnboardingSetupStatus(tenantId),
    enabled: Boolean(tenantId),
  });

  const tenantDetailQuery = useQuery({
    queryKey: ['admin', 'tenants', tenantId],
    queryFn: () => getAdminTenantById(tenantId),
    enabled: Boolean(tenantId) && !created,
  });

  useEffect(() => {
    if (form.getFieldValue('countryCode')) return;
    const preferred =
      countries.find((country) => country.code === 'AT') ?? countries.find((country) => country.code);
    if (!preferred?.code) return;
    const regime = preferred.allowedVatRegimes?.find((value) => Boolean(value));
    form.setFieldsValue({ countryCode: preferred.code, vatRegime: regime });
  }, [countries, form]);

  useEffect(() => {
    if (!tenantId || typeof window === 'undefined') return;
    const storedAdmin = window.sessionStorage.getItem(`pos-onboarding-admin-pw:${tenantId}`);
    const storedCashier = window.sessionStorage.getItem(`pos-onboarding-cashier-pw:${tenantId}`);
    if (storedAdmin) setAdminPassword(storedAdmin);
    if (storedCashier) setCashierPassword(storedCashier);
  }, [tenantId]);

  useEffect(() => {
    const status = tenantQuery.data;
    const detail = created ?? tenantDetailQuery.data;
    if (!status && !detail) return;
    form.setFieldsValue({
      countryCode: status?.country ?? detail?.country ?? form.getFieldValue('countryCode'),
      name: status?.name ?? detail?.name ?? '',
      slug: status?.slug ?? detail?.slug ?? '',
      email: detail?.email ?? '',
      companyName: status?.companyName || detail?.name || '',
      companyAddress: status?.companyAddress || detail?.address || '',
      companyTaxNumber: status?.companyTaxNumber ?? '',
      companyVatNumber: status?.companyVatNumber ?? undefined,
      thankYouMessage: status?.thankYouMessage ?? undefined,
      profileId: status?.verticalProfileId || 'gastronomy',
    });
    if (status?.cashiers[0]) {
      setCashierUserId(status.cashiers[0].userId);
      form.setFieldsValue({ cashierEmail: status.cashiers[0].email });
    }
  }, [created, form, tenantDetailQuery.data, tenantQuery.data]);

  const createMutation = useMutation({
    mutationFn: (body: CreateAdminTenantRequest) => createAdminTenant(body),
  });
  const companyMutation = useMutation({
    mutationFn: () => {
      const values = form.getFieldsValue(true);
      return updateTenantOnboardingCompanySettings(tenantId, {
        companyName: values.companyName,
        companyAddress: values.companyAddress,
        companyTaxNumber: values.companyTaxNumber,
        companyVatNumber: values.companyVatNumber,
        thankYouMessage: values.thankYouMessage,
        finanzOnlineUsername: values.finanzOnlineUsername,
        finanzOnlinePassword: values.finanzOnlinePassword,
      });
    },
  });
  const verticalMutation = useMutation({
    mutationFn: (profileId: string) =>
      putApiAdminTenantsTenantIdVerticalProfile(tenantId, { profileId, overrides: {} }),
  });
  const cashierMutation = useMutation({
    mutationFn: async () => {
      const values = form.getFieldsValue(true);
      const status = tenantQuery.data ?? (await getTenantOnboardingSetupStatus(tenantId));
      let userId = cashierUserId ?? status.cashiers[0]?.userId ?? null;
      let password: string | null = cashierPassword;
      if (!userId) {
        const createdUser = await createTenantUser(tenantId, {
          email: values.cashierEmail,
          userName: values.cashierUserName,
          role: 'Cashier',
        });
        userId = createdUser.userId;
        password = createdUser.generatedPassword;
      }
      if (!status.cashRegisterId) {
        throw new Error(t('tenants.posOnboarding.errors.registerMissing'));
      }
      await assignTenantOnboardingRegister(tenantId, status.cashRegisterId, userId);
      return { userId, password };
    },
  });
  const startbelegMutation = useMutation({
    mutationFn: async () => {
      const values = form.getFieldsValue(true);
      const status = tenantQuery.data ?? (await getTenantOnboardingSetupStatus(tenantId));
      if (!status.cashRegisterId) {
        throw new Error(t('tenants.posOnboarding.errors.registerMissing'));
      }
      if (status.rksvRequired && !status.startbelegCreatedAt) {
        await createTenantOnboardingStartbeleg(
          tenantId,
          status.cashRegisterId,
          values.startbelegReason || 'Onboarding Startbeleg'
        );
      }
      if (status.registerStatus !== 'Open') {
        await openTenantOnboardingRegister(
          tenantId,
          status.cashRegisterId,
          values.openingBalance ?? 0
        );
      }
    },
  });
  const optionalMutation = useMutation({
    mutationFn: async () => {
      const values = form.getFieldsValue(true);
      await updateTenantOnboardingPosUi(tenantId, {
        storno: values.posStorno,
        voucher: values.posVoucher,
        cartPosition: values.cartPosition,
      });
      if (values.fiskalyApiKey || values.fiskalyApiSecret || values.fiskalyScuId) {
        await putTenantOnboardingFiskalyCredentials(tenantId, {
          apiKey: values.fiskalyApiKey,
          apiSecret: values.fiskalyApiSecret,
          scuId: values.fiskalyScuId,
        });
      }
      if (values.finanzOnlineUsername || values.finanzOnlinePassword) {
        const current = await getTenantOnboardingCompanySettings(tenantId);
        await updateTenantOnboardingCompanySettings(tenantId, {
          companyName: current.companyName,
          companyAddress: current.companyAddress,
          companyTaxNumber: current.companyTaxNumber,
          finanzOnlineUsername: values.finanzOnlineUsername,
          finanzOnlinePassword: values.finanzOnlinePassword,
        });
      }
    },
  });

  const busy =
    createMutation.isPending ||
    companyMutation.isPending ||
    verticalMutation.isPending ||
    cashierMutation.isPending ||
    startbelegMutation.isPending ||
    optionalMutation.isPending;

  const goTo = useCallback((next: TenantOnboardingWizardStepId) => {
    setStepError(null);
    setStep(next);
  }, []);

  const handleBack = () => {
    const previous = TENANT_ONBOARDING_WIZARD_STEPS[stepIndex - 1];
    if (!previous) return;
    if (tenantId && (previous === 'country' || previous === 'tenant')) {
      goTo('company');
      return;
    }
    goTo(previous);
  };

  const handleNext = async () => {
    setStepError(null);
    try {
      if (step === 'country') {
        await form.validateFields(['countryCode', 'vatRegime']);
        goTo('tenant');
        return;
      }
      if (step === 'tenant') {
        if (tenantId) {
          goTo('company');
          return;
        }
        await form.validateFields(['name', 'slug', 'email']);
        const values = form.getFieldsValue(true);
        const slug = normalizeTenantSlugInput(values.slug);
        const createdTenant = await createMutation.mutateAsync({
          name: values.name.trim(),
          slug,
          countryCode: values.countryCode,
          vatRegime: values.vatRegime,
          email: values.email.trim(),
          adminEmail: values.email.trim(),
          phone: values.phone?.trim() || undefined,
          address: values.address?.trim() || undefined,
          grantTrialLicense: values.grantTrialLicense ?? true,
          trialDurationDays: values.grantTrialLicense ? (values.trialDurationDays ?? 14) : undefined,
          importDemoMenu: values.importDemoProducts ?? true,
          seedDemo: false,
        });
        setCreated(createdTenant);
        setTenantId(createdTenant.id);
        if (createdTenant.provisioning?.generatedPassword) {
          setAdminPassword(createdTenant.provisioning.generatedPassword);
          if (typeof window !== 'undefined') {
            window.sessionStorage.setItem(
              `pos-onboarding-admin-pw:${createdTenant.id}`,
              createdTenant.provisioning.generatedPassword
            );
          }
        }
        form.setFieldsValue({
          companyName: createdTenant.name,
          companyAddress: createdTenant.address ?? values.address ?? '',
        });
        router.replace(`/admin/tenants/${createdTenant.id}/onboarding`);
        goTo('company');
        return;
      }
      if (step === 'company') {
        await form.validateFields(['companyName', 'companyAddress', 'companyTaxNumber']);
        await companyMutation.mutateAsync();
        goTo('vertical');
        return;
      }
      if (step === 'vertical') {
        await form.validateFields(['profileId']);
        await verticalMutation.mutateAsync(form.getFieldValue('profileId'));
        goTo('cashier');
        return;
      }
      if (step === 'cashier') {
        await form.validateFields(['cashierEmail']);
        const result = await cashierMutation.mutateAsync();
        setCashierUserId(result.userId);
        if (result.password) {
          setCashierPassword(result.password);
          if (typeof window !== 'undefined') {
            window.sessionStorage.setItem(`pos-onboarding-cashier-pw:${tenantId}`, result.password);
          }
        }
        await queryClient.invalidateQueries({
          queryKey: ['admin', 'tenants', tenantId, 'onboarding-setup'],
        });
        goTo('startbeleg');
        return;
      }
      if (step === 'startbeleg') {
        await form.validateFields(['openingBalance']);
        await startbelegMutation.mutateAsync();
        await queryClient.invalidateQueries({
          queryKey: ['admin', 'tenants', tenantId, 'onboarding-setup'],
        });
        goTo('optional');
        return;
      }
      if (step === 'optional') {
        await optionalMutation.mutateAsync();
        setOptionalSkipped(false);
        goTo('summary');
      }
    } catch (error) {
      if (error && typeof error === 'object' && 'errorFields' in error) {
        return;
      }
      setStepError(apiErrorMessage(error, t('tenants.posOnboarding.errors.generic')));
    }
  };

  const handleSkipOptional = () => {
    setOptionalSkipped(true);
    goTo('summary');
  };

  const handleFinish = () => {
    if (typeof window !== 'undefined' && tenantId) {
      window.sessionStorage.removeItem(`pos-onboarding-admin-pw:${tenantId}`);
      window.sessionStorage.removeItem(`pos-onboarding-cashier-pw:${tenantId}`);
    }
    notify.success(t('tenants.posOnboarding.success'));
    router.push(`/admin/tenants/${tenantId}`);
  };

  const stepItems = useMemo(
    () => [
      { title: t('tenants.posOnboarding.steps.country') },
      { title: t('tenants.posOnboarding.steps.tenant') },
      { title: t('tenants.posOnboarding.steps.company') },
      { title: t('tenants.posOnboarding.steps.vertical') },
      { title: t('tenants.posOnboarding.steps.cashier') },
      { title: t('tenants.posOnboarding.steps.startbeleg') },
      { title: t('tenants.posOnboarding.steps.optional') },
      { title: t('tenants.posOnboarding.steps.summary') },
    ],
    [t]
  );

  const rksvRequired = tenantQuery.data?.rksvRequired ?? form.getFieldValue('countryCode') === 'AT';

  return (
    <div data-testid="tenant-onboarding-wizard">
      <Steps current={stepIndex} items={stepItems} style={{ marginBottom: 24 }} />
      {stepError ? (
        <Alert type="error" showIcon title={stepError} style={{ marginBottom: 16 }} />
      ) : null}
      <Spin spinning={Boolean(tenantId) && tenantQuery.isLoading}>
        <Form
          form={form}
          layout="vertical"
          initialValues={TENANT_ONBOARDING_DRAFT_DEFAULTS}
          requiredMark="optional"
        >
          {step === 'country' ? (
            <div data-testid="onboarding-step-country">
              <CreateTenantCountryStep
                countries={countries}
                loading={Boolean(countriesQuery.isLoading)}
              />
            </div>
          ) : null}
          {step === 'tenant' ? (
            <div data-testid="onboarding-step-tenant">
              {tenantId ? (
                <Alert
                  type="info"
                  showIcon
                  title={t('tenants.posOnboarding.tenantAlreadyCreated')}
                />
              ) : (
                <TenantFormFields
                  form={form as unknown as FormInstance<CreateTenantFormValues & { formError?: string }>}
                  open
                  fieldState={formFields}
                />
              )}
            </div>
          ) : null}
          {step === 'company' ? (
            <div data-testid="onboarding-step-company">
              <CompanyStep country={form.getFieldValue('countryCode')} />
            </div>
          ) : null}
          {step === 'vertical' ? (
            <div data-testid="onboarding-step-vertical">
              <VerticalStep />
            </div>
          ) : null}
          {step === 'cashier' ? (
            <div data-testid="onboarding-step-cashier">
              <CashierStep
                registerNumber={tenantQuery.data?.cashRegisterNumber ?? 'KASSE-001'}
                existingCashier={tenantQuery.data?.cashiers[0]?.email}
              />
            </div>
          ) : null}
          {step === 'startbeleg' ? (
            <div data-testid="onboarding-step-startbeleg">
              <StartbelegStep
                rksvRequired={rksvRequired}
                registerNumber={tenantQuery.data?.cashRegisterNumber ?? 'KASSE-001'}
              />
            </div>
          ) : null}
          {step === 'optional' ? (
            <div data-testid="onboarding-step-optional">
              <OptionalStep tenantId={tenantId} />
            </div>
          ) : null}
          {step === 'summary' ? (
            <div data-testid="onboarding-step-summary">
              <SummaryStep
                draft={form.getFieldsValue(true)}
                tenantId={tenantId}
                adminPassword={adminPassword ?? created?.provisioning?.generatedPassword}
                cashierPassword={cashierPassword}
                optionalSkipped={optionalSkipped}
                profileLabel={
                  VERTICAL_PROFILE_CATALOG.find((entry) => entry.id === form.getFieldValue('profileId'))
                    ?.labelKey
                }
              />
            </div>
          ) : null}
        </Form>
      </Spin>
      <Space style={{ marginTop: 24 }} wrap>
        {stepIndex > 0 && step !== 'summary' ? (
          <Button onClick={handleBack} disabled={busy}>
            {t('tenants.posOnboarding.back')}
          </Button>
        ) : null}
        {step === 'optional' ? (
          <Button onClick={handleSkipOptional} disabled={busy} data-testid="onboarding-skip">
            {t('tenants.posOnboarding.skip')}
          </Button>
        ) : null}
        {step !== 'summary' ? (
          <Button type="primary" onClick={() => void handleNext()} loading={busy} data-testid="onboarding-next">
            {t('tenants.posOnboarding.next')}
          </Button>
        ) : (
          <Button type="primary" onClick={handleFinish} data-testid="onboarding-finish">
            {t('tenants.posOnboarding.finish')}
          </Button>
        )}
      </Space>
    </div>
  );
}
