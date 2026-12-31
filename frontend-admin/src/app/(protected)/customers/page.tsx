'use client';

import { DownloadOutlined, PlusOutlined, SearchOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Button, Flex, Input, Space } from 'antd';
import { useRouter } from 'next/navigation';
import React, { useEffect, useState } from 'react';

import { useAdminBenefitAssignmentsList } from '@/api/admin/benefit-assignments';
import { Customer } from '@/api/generated/model';
import { AdminDataList } from '@/components/admin-layout/AdminDataList';
import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { DownloadPreviewModal } from '@/components/ui/DownloadPreviewModal';
import { isSuperAdmin } from '@/features/auth/constants/roles';
import { useAuth } from '@/features/auth/hooks/useAuth';
import { getEffectiveTenantSlug } from '@/features/auth/services/devTenant';
import { TenantDataExportButton } from '@/features/data-export/TenantDataExportButton';
import { downloadCustomerExport } from '@/features/customers/api/downloadCustomerExport';
import CustomerForm from '@/features/customers/components/CustomerForm';
import CustomerList from '@/features/customers/components/CustomerList';
import { useCustomerFilters, useCustomers } from '@/features/customers/hooks/useCustomers';
import { buildCustomerExportFileName } from '@/features/customers/utils/customerExportFileName';
import { TenantFilter } from '@/features/users/components/TenantFilter';
import { TENANT_FILTER_ALL_UI } from '@/features/users/utils/adminUsersPageUrl';
import { useAntdApp } from '@/hooks/useAntdApp';
import { useDownloadPreview } from '@/hooks/useDownloadPreview';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { customInstance } from '@/lib/axios';
import { estimateTabularExportBytes } from '@/lib/download/downloadPreview';
import { ADMIN_NAV_LABEL_KEYS, buildAdminBreadcrumbs } from '@/shared/adminShellLabels';
import { PERMISSIONS } from '@/shared/auth/permissions';

/** Admin-only: fetches assignment count for display (assignment visibility). Same API as POS preview but distinct intent. */
async function getAdminCustomerAssignmentCount(customerId: string): Promise<number | null> {
  try {
    const body = await customInstance<{ data?: { assignedBenefitCount?: number } }>({
      url: `/api/Customer/${customerId}/benefit-summary`,
      method: 'GET',
    });
    const count = body?.data?.assignedBenefitCount;
    return typeof count === 'number' ? count : null;
  } catch (e: unknown) {
    const status = (e as { response?: { status?: number } })?.response?.status;
    if (status === 404) return null;
    throw e;
  }
}

export default function CustomersPage() {
  const { message } = useAntdApp();

  const { t } = useI18n();
  const router = useRouter();
  const { user } = useAuth();
  const { hasPermission } = usePermissions();
  const superAdmin = isSuperAdmin(user?.role);
  // Benefits (Kunden & Vorteile) are gated by benefit.view. Roles without it (e.g. Manager)
  // must not trigger the /api/admin/benefit-assignments 403 that surfaces a global "no permission" toast.
  const canViewBenefits = hasPermission(PERMISSIONS.BENEFIT_VIEW);
  const canViewCustomers = hasPermission(PERMISSIONS.CUSTOMER_VIEW);
  const canManageCustomers = hasPermission(PERMISSIONS.CUSTOMER_MANAGE);
  const { filters, setParam, setParams } = useCustomerFilters();
  const [isFormVisible, setIsFormVisible] = useState(false);
  const [editingCustomer, setEditingCustomer] = useState<Customer | null>(null);
  const [searchInput, setSearchInput] = useState('');
  const [exporting, setExporting] = useState<'csv' | 'json' | null>(null);
  const downloadPreview = useDownloadPreview();
  const tenantFilterValue = filters.tenantId?.trim() || TENANT_FILTER_ALL_UI;
  useEffect(() => {
    setSearchInput(filters.search ?? '');
  }, [filters.search]);

  const { useList, useCreate, useUpdate, useDelete, invalidateList } = useCustomers();

  const {
    data: customers,
    isLoading,
    error,
  } = useList({
    page: Number(filters.page) || 1,
    pageSize: Number(filters.pageSize) || 10,
    search: filters.search,
    tenantId:
      superAdmin && tenantFilterValue !== TENANT_FILTER_ALL_UI ? tenantFilterValue : undefined,
  });

  const { data: benefitAssignments } = useAdminBenefitAssignmentsList({ enabled: canViewBenefits });

  const { data: assignmentCountForAdmin } = useQuery({
    queryKey: ['customer', editingCustomer?.id, 'admin-assignment-count'],
    queryFn: async () => {
      const id = editingCustomer?.id;
      if (!id) return 0;
      return getAdminCustomerAssignmentCount(id);
    },
    enabled: !!editingCustomer?.id,
  });

  // Mutations
  const createMutation = useCreate();
  const updateMutation = useUpdate();
  const deleteMutation = useDelete();

  const handleExport = (format: 'csv' | 'json') => {
    const rowCount = Array.isArray(customers) ? customers.length : 0;
    downloadPreview.requestPreview({
      fileName: buildCustomerExportFileName(getEffectiveTenantSlug(), format),
      fileType: format.toUpperCase(),
      sizeBytes: estimateTabularExportBytes(rowCount, format),
      isSizeEstimate: true,
      contentSummary: t('common.exportDownload.contentRows', { count: rowCount }),
      execute: async () => {
        setExporting(format);
        try {
          await downloadCustomerExport(format);
          message.success(t('customers.messages.exportSuccess'));
        } catch {
          message.error(t('customers.messages.exportFailed'));
          throw new Error('export failed');
        } finally {
          setExporting(null);
        }
      },
    });
  };

  const handleCreate = async (values: Customer) => {
    try {
      await createMutation.mutateAsync({ data: values });
      message.success(t('customers.messages.created'));
      setIsFormVisible(false);
      invalidateList();
    } catch (err) {
      message.error(t('customers.messages.createFailed'));
    }
  };

  const handleUpdate = async (values: Customer) => {
    if (!editingCustomer?.id) return;
    try {
      await updateMutation.mutateAsync({ id: editingCustomer.id, data: values });
      message.success(t('customers.messages.updated'));
      setIsFormVisible(false);
      setEditingCustomer(null);
      invalidateList();
    } catch (err) {
      message.error(t('customers.messages.updateFailed'));
    }
  };

  const handleDelete = async (id: string) => {
    try {
      await deleteMutation.mutateAsync({ id });
      message.success(t('customers.messages.deleted'));
      invalidateList();
    } catch (err) {
      message.error(t('customers.messages.deleteFailed'));
    }
  };

  const openCreateModal = () => {
    setEditingCustomer(null);
    setIsFormVisible(true);
  };

  const openEditModal = (customer: Customer) => {
    setEditingCustomer(customer);
    setIsFormVisible(true);
  };

  return (
    <Space orientation="vertical" size="large" style={{ width: '100%' }}>
      <AdminPageHeader
        title={t(ADMIN_NAV_LABEL_KEYS.customers)}
        breadcrumbs={buildAdminBreadcrumbs(t, [{ title: t(ADMIN_NAV_LABEL_KEYS.customers) }])}
        actions={
          <Flex wrap="wrap" gap="middle" align="center" justify="flex-end">
            {canViewCustomers ? <TenantDataExportButton type="customers" /> : null}
            {canViewCustomers ? (
              <>
                <Button
                  icon={<DownloadOutlined />}
                  loading={exporting === 'csv'}
                  disabled={!!exporting}
                  onClick={() => void handleExport('csv')}
                >
                  {t('customers.page.exportCsv')}
                </Button>
                <Button
                  icon={<DownloadOutlined />}
                  loading={exporting === 'json'}
                  disabled={!!exporting}
                  onClick={() => void handleExport('json')}
                >
                  {t('customers.page.exportJson')}
                </Button>
              </>
            ) : null}
            {canManageCustomers ? (
              <Button type="primary" icon={<PlusOutlined />} onClick={openCreateModal}>
                {t('customers.page.newCustomer')}
              </Button>
            ) : null}
          </Flex>
        }
      >
        <Flex wrap="wrap" gap="middle" align="center">
          <Input.Search
            placeholder={t('customers.page.searchPlaceholder')}
            value={searchInput}
            onChange={(e) => {
              const v = e.target.value;
              setSearchInput(v);
              if (!v) setParam('search', undefined);
            }}
            onSearch={(val) => setParam('search', val || undefined)}
            style={{ width: 300 }}
            allowClear
            enterButton={<SearchOutlined />}
          />
          {superAdmin ? (
            <TenantFilter
              value={tenantFilterValue}
              onChange={(value) => {
                setParams({
                  tenantId: value === TENANT_FILTER_ALL_UI ? undefined : value,
                  page: undefined,
                });
              }}
              style={{ width: 220 }}
            />
          ) : null}
        </Flex>
      </AdminPageHeader>

      <AdminDataList
        isLoading={isLoading}
        isError={!!error}
        error={error as Error}
        isEmpty={(customers ?? []).length === 0}
      >
        <CustomerList
          data={customers ?? []}
          loading={isLoading}
          onEdit={openEditModal}
          onDelete={handleDelete}
          onManageBenefits={
            canViewBenefits
              ? (customer) => {
                  if (customer.id) router.push(`/benefit-assignments?customerId=${customer.id}`);
                }
              : undefined
          }
          benefitAssignments={benefitAssignments ?? undefined}
        />
      </AdminDataList>

      <CustomerForm
        visible={isFormVisible}
        initialValues={editingCustomer}
        onCancel={() => setIsFormVisible(false)}
        onSubmit={editingCustomer ? handleUpdate : handleCreate}
        loading={createMutation.isPending || updateMutation.isPending}
        assignedBenefitCount={assignmentCountForAdmin ?? undefined}
      />
      <DownloadPreviewModal {...downloadPreview.modalProps} />
    </Space>
  );
}
