'use client';

import {
  AppstoreOutlined,
  BarsOutlined,
  CheckCircleOutlined,
  ExportOutlined,
  LockOutlined,
  PlusOutlined,
  ReloadOutlined,
  ShopOutlined,
  StopOutlined,
  ToolOutlined,
} from '@ant-design/icons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Button,
  Card,
  Col,
  Empty,
  Input,
  Pagination,
  Row,
  Segmented,
  Select,
  Space,
  Statistic,
  Switch,
  Typography,
} from 'antd';
import Link from 'next/link';
import { useRouter, useSearchParams } from 'next/navigation';
import React, { useCallback, useEffect, useMemo, useState } from 'react';

import type { CashRegister } from '@/api/generated/model';
import styles from '@/app/(protected)/kassenverwaltung/kassenverwaltung.module.css';
import { AdminPageHeader } from '@/components/admin-layout/AdminPageHeader';
import { AdminPageScopeSummary, AdminPageShell } from '@/components/admin-layout/AdminPageShell';
import { isSuperAdmin } from '@/features/auth/constants/roles';
import { useAuth } from '@/features/auth/hooks/useAuth';
import {
  cashRegisterListQueryKey,
  decommissionCashRegister,
  getCashRegisterCapabilities,
  hardDeleteCashRegister,
} from '@/features/cash-registers/api/cashRegisters';
import {
  cancelGracePeriod,
  getGracePeriodsConfig,
  scheduleGracePeriod,
  type GracePeriodPending,
} from '@/features/cash-registers/api/gracePeriods';
import { BulkDecommissionBar } from '@/features/cash-registers/components/BulkDecommissionBar';
import { BulkDecommissionModal } from '@/features/cash-registers/components/BulkDecommissionModal';
import { CashRegisterGrid } from '@/features/cash-registers/components/CashRegisterGrid';
import { CashRegisterHardDeleteModal } from '@/features/cash-registers/components/CashRegisterHardDeleteModal';
import { CashRegisterSelector } from '@/features/cash-registers/components/CashRegisterSelector';
import { CashRegisterOpenRequestsPanel } from '@/features/cash-registers/components/CashRegisterOpenRequestsPanel';
import { CashRegisterShiftRksvGuide } from '@/features/cash-registers/components/CashRegisterShiftRksvGuide';
import { CashRegisterTable } from '@/features/cash-registers/components/CashRegisterTable';
import { CreateCashRegisterModal } from '@/features/cash-registers/components/CreateCashRegisterModal';
import { DecommissionModal } from '@/features/cash-registers/components/DecommissionModal';
import { RegisterDetailModal } from '@/features/cash-registers/components/RegisterDetailModal';
import { useAdminCashRegisterList } from '@/features/cash-registers/hooks/useAdminCashRegisterList';
import { useCashRegisterActionHandler } from '@/features/cash-registers/hooks/useCashRegisterActionHandler';
import type { TseHealthStatus } from '@/features/cash-registers/types/enhancedCashRegister';
import { filterCashRegisters } from '@/features/cash-registers/utils/filterRegisters';
import {
  REGISTER_STATUS,
  canDecommissionRegister,
  isDecommissionedRegister,
  rawRegisterStatus,
} from '@/features/cash-registers/utils/registerStatus';
import { useTenantList } from '@/features/tenancy/hooks/useTenantList';
import { useAntdApp } from '@/hooks/useAntdApp';
import { useCanAccessPath } from '@/hooks/useCanAccessPath';
import { useI18n } from '@/i18n';
import { ADMIN_NAV_LABEL_KEYS, adminOverviewCrumb } from '@/shared/adminShellLabels';
import { PERMISSIONS } from '@/shared/auth/permissions';
import { RKSV_SONDERBELEGE_PATH } from '@/shared/auth/rksvRoutePaths';
import { usePermissions } from '@/shared/auth/usePermissions';
import { getUserFacingApiErrorMessage } from '@/shared/errors/userFacingApiError';

import pageStyles from './cash-registers.module.css';

const CAPABILITIES_QUERY_KEY = ['admin', 'cash-registers', 'capabilities'] as const;
const REGISTER_LIST_PAGE_SIZE = 100;

const STATS_CARD_BASE_STYLE: React.CSSProperties = {
  height: '100%',
  textAlign: 'center',
};

function statsAccentCardStyle(color?: string): React.CSSProperties {
  if (!color) {
    return STATS_CARD_BASE_STYLE;
  }

  return {
    ...STATS_CARD_BASE_STYLE,
    borderInlineStart: `4px solid ${color}`,
  };
}

function toCsvCell(value: string): string {
  return `"${value.replace(/"/g, '""')}"`;
}

function downloadCsv(filename: string, content: string): void {
  if (typeof globalThis.window === 'undefined') {
    return;
  }

  const blob = new globalThis.Blob([`\uFEFF${content}`], {
    type: 'text/csv;charset=utf-8;',
  });
  const url = globalThis.URL.createObjectURL(blob);
  const link = globalThis.document.createElement('a');
  link.href = url;
  link.download = filename;
  globalThis.document.body.appendChild(link);
  link.click();
  link.remove();
  globalThis.URL.revokeObjectURL(url);
}

export default function AdminCashRegistersPage() {
  const { message } = useAntdApp();

  const { t } = useI18n();
  const searchParams = useSearchParams();
  const router = useRouter();
  const queryClient = useQueryClient();
  const { user } = useAuth();
  const isSuperAdminUser = isSuperAdmin(user?.role);

  const {
    canViewCashRegisters,
    canManageCashRegisters,
    canDecommissionCashRegisters,
    hasPermission,
  } = usePermissions();

  const canView = canViewCashRegisters;
  const canCreate = canManageCashRegisters;
  const canDecommission = canDecommissionCashRegisters;
  const canHardDelete = hasPermission(PERMISSIONS.SYSTEM_CRITICAL);
  const canOpenSonderbelege = useCanAccessPath(RKSV_SONDERBELEGE_PATH);

  const tenantIdFromQuery = searchParams.get('tenantId')?.trim() || undefined;
  const [selectedTenantId, setSelectedTenantId] = useState<string | undefined>(tenantIdFromQuery);
  const [page, setPage] = useState(1);
  const [showLoadTest, setShowLoadTest] = useState(false);
  const [viewMode, setViewMode] = useState<'table' | 'grid'>('table');
  const [searchTerm, setSearchTerm] = useState('');
  const [statusFilter, setStatusFilter] = useState<number | undefined>();
  const [tseHealthFilter, setTseHealthFilter] = useState<TseHealthStatus | undefined>();
  const [showDecommissioned, setShowDecommissioned] = useState(false);
  const [selectedRowKeys, setSelectedRowKeys] = useState<React.Key[]>([]);
  const [selectedRows, setSelectedRows] = useState<CashRegister[]>([]);
  const [bulkDecommissionOpen, setBulkDecommissionOpen] = useState(false);
  const [detailRegister, setDetailRegister] = useState<CashRegister | null>(null);
  const [decommissionRegister, setDecommissionRegister] = useState<CashRegister | null>(null);
  const [hardDeleteRegister, setHardDeleteRegister] = useState<CashRegister | null>(null);
  const [decommissionReason, setDecommissionReason] = useState('');
  const [hardDeleteConfirm, setHardDeleteConfirm] = useState('');
  const [createOpen, setCreateOpen] = useState(false);
  const [pendingGracePeriod, setPendingGracePeriod] = useState<GracePeriodPending | null>(null);

  const { tenants, isLoading: tenantsLoading } = useTenantList({
    enabled: isSuperAdminUser && canView,
  });

  const tenantOptions = useMemo(
    () =>
      tenants.map((row) => ({
        value: row.id,
        label: t('cashRegisters.create.tenantOption', { name: row.name, slug: row.slug }),
      })),
    [tenants, t]
  );

  useEffect(() => {
    if (selectedTenantId || tenants.length === 0) {
      return;
    }
    const fromSession = user?.tenantId?.trim();
    if (fromSession && tenants.some((row) => row.id === fromSession)) {
      setSelectedTenantId(fromSession);
    }
  }, [selectedTenantId, tenants, user?.tenantId]);

  const selectedTenant = useMemo(
    () => tenants.find((row) => row.id === selectedTenantId) ?? null,
    [selectedTenantId, tenants]
  );

  const {
    registers: tenantRegisters,
    totalCount: registerTotalCount,
    isLoading: registersLoading,
    isFetching: registersFetching,
    error: registersError,
    refetch: refetchRegisters,
  } = useAdminCashRegisterList({
    tenantId: selectedTenantId,
    allowAllTenants: isSuperAdminUser && !selectedTenantId,
    enabled: isSuperAdminUser && canView,
    pollIntervalMs: 30_000,
    page,
    pageSize: REGISTER_LIST_PAGE_SIZE,
    excludeDecommissioned: !showDecommissioned,
    excludeLoadTest: !showLoadTest,
  });

  const showRegisterInventory = isSuperAdminUser && canView;

  const allRegisters = useMemo(() => tenantRegisters, [tenantRegisters]);

  const visibleRegisters = useMemo(
    () =>
      filterCashRegisters(allRegisters, {
        search: searchTerm,
        status: statusFilter,
        tseHealth: tseHealthFilter,
        showDecommissioned,
        showLoadTest,
      }),
    [allRegisters, searchTerm, showDecommissioned, showLoadTest, statusFilter, tseHealthFilter]
  );

  const hiddenDecommissionedCount = useMemo(
    () =>
      filterCashRegisters(allRegisters, {
        search: searchTerm,
        status: statusFilter,
        showDecommissioned: true,
        showLoadTest,
      }).filter((r) => isDecommissionedRegister(rawRegisterStatus(r))).length,
    [allRegisters, searchTerm, showLoadTest, statusFilter]
  );

  const registerSummary = useMemo(() => {
    return allRegisters.reduce(
      (acc, register) => {
        const status = rawRegisterStatus(register);
        if (status === 2) {
          acc.open += 1;
        } else if (status === 1) {
          acc.closed += 1;
        } else if (status === 5) {
          acc.decommissioned += 1;
        }

        if (
          typeof register.currentBalance === 'number' &&
          Number.isFinite(register.currentBalance)
        ) {
          acc.totalBalance += register.currentBalance;
          acc.hasBalanceData = true;
        }

        return acc;
      },
      {
        open: 0,
        closed: 0,
        decommissioned: 0,
        totalBalance: 0,
        hasBalanceData: false,
      }
    );
  }, [allRegisters]);

  const statusLabel = useCallback(
    (status: number | undefined) => {
      switch (status) {
        case 1:
          return t('cashRegisters.status.closed');
        case 2:
          return t('cashRegisters.status.open');
        case 3:
          return t('cashRegisters.status.maintenance');
        case 4:
          return t('cashRegisters.status.disabled');
        case 5:
          return t('cashRegisters.status.decommissioned');
        default:
          return status != null
            ? t('cashRegisters.status.unknown', { status: String(status) })
            : '—';
      }
    },
    [t]
  );

  const invalidateRegisterQueries = useCallback(async () => {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['admin', 'cash-registers', 'list'] }),
      queryClient.invalidateQueries({ queryKey: cashRegisterListQueryKey }),
    ]);
  }, [queryClient]);

  const decommissionMutation = useMutation({
    mutationFn: async ({ id, reason }: { id: string; reason: string }) => {
      try {
        const config = await getGracePeriodsConfig();
        if (config.enabled) {
          const scheduled = await scheduleGracePeriod({
            actionKind: 'Schlussbeleg',
            entityType: 'CashRegister',
            entityId: id,
            reason: reason || undefined,
          });
          if (!scheduled.success || !scheduled.pending) {
            throw new Error(scheduled.message || t('common.gracePeriod.scheduleFailed'));
          }
          return { mode: 'grace' as const, pending: scheduled.pending };
        }
      } catch (err) {
        // If config endpoint fails, fall through to immediate decommission.
        if (err instanceof Error && err.message.includes('schedule')) {
          throw err;
        }
      }

      await decommissionCashRegister(id, { reason: reason || null });
      return { mode: 'immediate' as const, pending: null };
    },
    onSuccess: async (result) => {
      if (result.mode === 'grace' && result.pending) {
        setPendingGracePeriod(result.pending);
        message.success(t('common.gracePeriod.scheduledSuccess'));
        return;
      }
      message.success(t('cashRegisters.decommission.success'));
      setDecommissionRegister(null);
      setDecommissionReason('');
      setPendingGracePeriod(null);
      await invalidateRegisterQueries();
    },
    onError: (err) => {
      message.error(
        getUserFacingApiErrorMessage(t, err, {
          logContext: 'AdminCashRegisters.decommission',
          fallbackKey: 'common.messages.unknownError',
        })
      );
    },
  });

  const undoGraceMutation = useMutation({
    mutationFn: async (id: string) => cancelGracePeriod(id),
    onSuccess: async (res) => {
      if (!res.success) {
        message.error(res.message || t('common.gracePeriod.undoFailed'));
        return;
      }
      message.success(t('common.gracePeriod.undoSuccess'));
      setPendingGracePeriod(null);
      setDecommissionRegister(null);
      setDecommissionReason('');
    },
    onError: (err) => {
      message.error(
        getUserFacingApiErrorMessage(t, err, {
          logContext: 'AdminCashRegisters.undoGrace',
          fallbackKey: 'common.gracePeriod.undoFailed',
        })
      );
    },
  });

  const hardDeleteMutation = useMutation({
    mutationFn: ({ id, confirmPhrase }: { id: string; confirmPhrase: string }) =>
      hardDeleteCashRegister(id, { confirmPhrase }),
    onSuccess: async () => {
      message.success(t('cashRegisters.hardDelete.success'));
      setHardDeleteRegister(null);
      setHardDeleteConfirm('');
      setDetailRegister(null);
      await invalidateRegisterQueries();
    },
    onError: (err) => {
      message.error(
        getUserFacingApiErrorMessage(t, err, {
          logContext: 'AdminCashRegisters.hardDelete',
          fallbackKey: 'common.messages.unknownError',
        })
      );
    },
  });

  const capabilitiesQuery = useQuery({
    queryKey: CAPABILITIES_QUERY_KEY,
    queryFn: getCashRegisterCapabilities,
    enabled: canView && isSuperAdminUser,
    staleTime: 60_000,
  });

  const allowHardDeleteUi = canHardDelete && (capabilitiesQuery.data?.allowHardDelete ?? false);

  const submitDecommission = useCallback(
    (nextReason?: string) => {
      const reg = decommissionRegister;
      const id = reg?.id?.trim();
      if (!id) {
        return;
      }
      if (!canDecommissionRegister(rawRegisterStatus(reg!))) {
        message.error(t('cashRegisters.decommission.mustCloseFirst'));
        return;
      }
      decommissionMutation.mutate({
        id,
        reason:
          nextReason?.trim() ||
          decommissionReason.trim() ||
          'Admin tenant cash register decommission',
      });
    },
    [decommissionRegister, decommissionReason, decommissionMutation, t]
  );

  const bulkDecommissionMutation = useMutation({
    mutationFn: async ({ registers, reason }: { registers: CashRegister[]; reason: string }) => {
      const eligible = registers.filter((r) => canDecommissionRegister(rawRegisterStatus(r)));
      const results = await Promise.allSettled(
        eligible.map((r) =>
          decommissionCashRegister(r.id!, {
            reason: reason || 'Bulk admin decommission',
          })
        )
      );
      const success = results.filter((r) => r.status === 'fulfilled').length;
      const failed = results.length - success;
      return { success, failed, total: eligible.length };
    },
    onSuccess: async ({ success, failed }) => {
      if (failed === 0) {
        message.success(t('cashRegisters.bulk.success', { count: success }));
      } else {
        message.warning(t('cashRegisters.bulk.partialSuccess', { success, failed }));
      }
      setBulkDecommissionOpen(false);
      setSelectedRowKeys([]);
      setSelectedRows([]);
      await invalidateRegisterQueries();
    },
    onError: (err) => {
      message.error(
        getUserFacingApiErrorMessage(t, err, {
          logContext: 'AdminCashRegisters.bulkDecommission',
          fallbackKey: 'common.messages.unknownError',
        })
      );
    },
  });

  const submitHardDelete = useCallback(() => {
    const id = hardDeleteRegister?.id?.trim();
    if (!id) {
      return;
    }
    hardDeleteMutation.mutate({ id, confirmPhrase: hardDeleteConfirm.trim() });
  }, [hardDeleteRegister, hardDeleteConfirm, hardDeleteMutation]);

  const { handleRegisterAction } = useCashRegisterActionHandler({
    onEdit: setDetailRegister,
    onDecommission: (register) => {
      setDecommissionReason('');
      setDecommissionRegister(register);
    },
    onHardDelete: (register) => {
      setHardDeleteConfirm('');
      setHardDeleteRegister(register);
    },
  });

  const exportRegisters = useCallback(() => {
    if (visibleRegisters.length === 0) {
      return;
    }

    const header = [
      t('cashRegisters.columns.name'),
      t('cashRegisters.columns.status'),
      t('cashRegisters.detail.currentBalance'),
      t('cashRegisters.detail.lastBalanceUpdate'),
      t('cashRegisters.detail.currentUser'),
    ];

    const lines = visibleRegisters.map((register) =>
      [
        register.registerNumber?.trim() || '',
        statusLabel(rawRegisterStatus(register)),
        typeof register.currentBalance === 'number' ? String(register.currentBalance) : '',
        register.lastBalanceUpdate ?? '',
        register.currentUser?.userName?.trim() || register.currentUserId?.trim() || '',
      ]
        .map((value) => toCsvCell(value))
        .join(';')
    );

    downloadCsv(
      `cash-registers_${new Date().toISOString().slice(0, 10)}.csv`,
      [header.map((value) => toCsvCell(value)).join(';'), ...lines].join('\n')
    );
    message.success(t('cashRegisters.export.success'));
  }, [statusLabel, t, visibleRegisters]);

  if (!canView) {
    return (
      <AdminPageShell>
        <Alert type="warning" showIcon title={t('errors.forbidden.FORBIDDEN')} />
      </AdminPageShell>
    );
  }

  if (!isSuperAdminUser) {
    return (
      <AdminPageShell>
        <AdminPageHeader
          title={t('cashRegisters.pageTitle')}
          breadcrumbs={[
            adminOverviewCrumb(t),
            { title: t('cashRegisters.pageTitle'), href: '/kassenverwaltung' },
          ]}
        />
        <Card title={t('cashRegisters.pageTitle')}>
          <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
            <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
              {t('cashRegisters.adminPage.managerIntro')}
            </Typography.Paragraph>
            <CashRegisterSelector
              showTenantPicker={false}
              onChange={() => {
                router.push('/kassenverwaltung');
              }}
            />
            <Link href="/kassenverwaltung">
              {t('cashRegisters.adminPage.openKassenverwaltung')}
            </Link>
          </Space>
        </Card>
      </AdminPageShell>
    );
  }

  return (
    <AdminPageShell>
      <AdminPageHeader
        title={t('cashRegisters.adminPage.title')}
        breadcrumbs={[
          adminOverviewCrumb(t),
          { title: t(ADMIN_NAV_LABEL_KEYS.superAdminCashRegisters) },
        ]}
      />
      <AdminPageScopeSummary label={t('cashRegisters.adminPage.title')}>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>
          {t('cashRegisters.adminPage.intro')}
        </Typography.Paragraph>
      </AdminPageScopeSummary>

      <CashRegisterShiftRksvGuide />

      {canManageCashRegisters ? (
        <CashRegisterOpenRequestsPanel tenantId={selectedTenantId} />
      ) : null}

      <Card>
        <Space orientation="vertical" size="middle" style={{ width: '100%', marginBottom: 16 }}>
          <Space wrap align="center">
            <Typography.Text>{t('cashRegisters.adminPage.selectTenant')}:</Typography.Text>
            <Select
              style={{ minWidth: 280 }}
              placeholder={t('cashRegisters.create.tenantPlaceholder')}
              value={selectedTenantId}
              onChange={(value) => {
                setSelectedTenantId(value);
                setPage(1);
              }}
              options={tenantOptions}
              showSearch
              optionFilterProp="label"
              loading={tenantsLoading}
              allowClear
            />
            <Typography.Text>{t('cashRegisters.filter.showLoadTest')}</Typography.Text>
            <Switch
              checked={showLoadTest}
              aria-label={t('cashRegisters.filter.showLoadTest')}
              onChange={(checked) => {
                setShowLoadTest(checked);
                setPage(1);
              }}
            />
            {showRegisterInventory ? (
              <Segmented<'table' | 'grid'>
                value={viewMode}
                onChange={(value) => setViewMode(value)}
                options={[
                  {
                    label: t('cashRegisters.actions.tableView'),
                    value: 'table',
                    icon: <BarsOutlined />,
                  },
                  {
                    label: t('cashRegisters.actions.gridView'),
                    value: 'grid',
                    icon: <AppstoreOutlined />,
                  },
                ]}
              />
            ) : null}
          </Space>

          {selectedTenant ? (
            <Alert
              type="info"
              showIcon
              title={t('cashRegisters.create.tenantOption', {
                name: selectedTenant.name,
                slug: selectedTenant.slug,
              })}
              description={
                <Space wrap>
                  <Button size="small" href="/rksv/status">
                    {t('adminShell.hospitalityHub.linkRksvStatus')}
                  </Button>
                  {canDecommission && canOpenSonderbelege ? (
                    <Button size="small" href="/rksv/sonderbelege?focus=schlussbeleg">
                      {t('nav.rksvLeafSonderbelege')}
                    </Button>
                  ) : null}
                </Space>
              }
            />
          ) : null}

          {showRegisterInventory ? (
            <Row gutter={[16, 16]}>
              <Col xs={24} sm={12} lg={6}>
                <Card size="small" loading={registersLoading} style={statsAccentCardStyle()}>
                  <Statistic
                    title={t('cashRegisters.adminPage.statsTotal')}
                    value={allRegisters.length}
                    prefix={<ShopOutlined />}
                  />
                </Card>
              </Col>
              <Col xs={24} sm={12} lg={6}>
                <Card
                  size="small"
                  loading={registersLoading}
                  style={statsAccentCardStyle('#52c41a')}
                >
                  <Statistic
                    title={t('cashRegisters.status.open')}
                    value={registerSummary.open}
                    prefix={<CheckCircleOutlined />}
                    styles={{ content: { color: '#389e0d' } }}
                  />
                </Card>
              </Col>
              <Col xs={24} sm={12} lg={6}>
                <Card
                  size="small"
                  loading={registersLoading}
                  style={statsAccentCardStyle('#1677ff')}
                >
                  <Statistic
                    title={t('cashRegisters.status.closed')}
                    value={registerSummary.closed}
                    prefix={<LockOutlined />}
                    styles={{ content: { color: '#1677ff' } }}
                  />
                </Card>
              </Col>
              <Col xs={24} sm={12} lg={6}>
                <Card
                  size="small"
                  loading={registersLoading}
                  style={statsAccentCardStyle('#ff4d4f')}
                >
                  <Statistic
                    title={t('cashRegisters.status.decommissioned')}
                    value={registerSummary.decommissioned}
                    prefix={<StopOutlined />}
                    styles={{ content: { color: '#cf1322' } }}
                  />
                </Card>
              </Col>
              {registerSummary.hasBalanceData ? (
                <Col xs={24}>
                  <Card size="small" loading={registersLoading}>
                    <Statistic
                      title={t('cashRegisters.detail.currentBalance')}
                      value={registerSummary.totalBalance}
                      precision={2}
                      suffix="EUR"
                    />
                  </Card>
                </Col>
              ) : null}
            </Row>
          ) : null}

          {showRegisterInventory ? (
            <Space wrap align="center" style={{ width: '100%' }} className={pageStyles.filtersBar}>
              <Input.Search
                placeholder={t('cashRegisters.filter.searchPlaceholder')}
                style={{ width: 250 }}
                value={searchTerm}
                onChange={(event) => setSearchTerm(event.target.value)}
                onSearch={(value) => setSearchTerm(value)}
                allowClear
              />
              <Select<TseHealthStatus>
                placeholder={t('cashRegisters.tseHealthFilter.placeholder')}
                style={{ width: 190 }}
                value={tseHealthFilter}
                onChange={setTseHealthFilter}
                allowClear
                options={[
                  { label: t('cashRegisters.tseHealthFilter.healthy'), value: 'healthy' },
                  { label: t('cashRegisters.tseHealthFilter.degraded'), value: 'degraded' },
                  { label: t('cashRegisters.tseHealthFilter.offline'), value: 'offline' },
                  {
                    label: t('cashRegisters.tseHealthFilter.notConfigured'),
                    value: 'notConfigured',
                  },
                ]}
              />
              <Select<number>
                placeholder={t('cashRegisters.filter.statusPlaceholder')}
                style={{ width: 170 }}
                value={statusFilter}
                onChange={setStatusFilter}
                allowClear
                options={[
                  {
                    label: (
                      <>
                        <CheckCircleOutlined /> {t('cashRegisters.status.open')}
                      </>
                    ),
                    value: REGISTER_STATUS.open,
                  },
                  {
                    label: (
                      <>
                        <LockOutlined /> {t('cashRegisters.status.closed')}
                      </>
                    ),
                    value: REGISTER_STATUS.closed,
                  },
                  {
                    label: (
                      <>
                        <StopOutlined /> {t('cashRegisters.status.decommissioned')}
                      </>
                    ),
                    value: REGISTER_STATUS.decommissioned,
                  },
                  {
                    label: (
                      <>
                        <ToolOutlined /> {t('cashRegisters.status.maintenance')}
                      </>
                    ),
                    value: REGISTER_STATUS.maintenance,
                  },
                ]}
              />
              <Switch
                checkedChildren={t('cashRegisters.filter.showDecommissionedOn')}
                unCheckedChildren={t('cashRegisters.filter.showDecommissionedOff')}
                checked={showDecommissioned}
                onChange={(checked) => {
                  setShowDecommissioned(checked);
                  setPage(1);
                }}
              />
              {canCreate ? (
                <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreateOpen(true)}>
                  {t('cashRegisters.actions.create')}
                </Button>
              ) : null}
              <Button
                icon={<ReloadOutlined />}
                onClick={() => void refetchRegisters()}
                loading={registersFetching}
                disabled={!showRegisterInventory}
              >
                {t('cashRegisters.actions.refresh')}
              </Button>
              <Button
                icon={<ExportOutlined />}
                onClick={exportRegisters}
                disabled={visibleRegisters.length === 0}
              >
                {t('cashRegisters.actions.export')}
              </Button>
            </Space>
          ) : null}
        </Space>

        {!showRegisterInventory ? (
          <Empty description={t('cashRegisters.adminPage.selectTenantHint')} />
        ) : registersError ? (
          <Alert
            type="error"
            showIcon
            title={t('cashRegisters.errors.loadFailed')}
            style={{ marginBottom: 16 }}
            action={
              <Button size="small" onClick={() => void refetchRegisters()}>
                {t('cashRegisters.actions.refresh')}
              </Button>
            }
          />
        ) : (
          <>
            {!showDecommissioned && hiddenDecommissionedCount > 0 ? (
              <Typography.Text type="secondary" style={{ display: 'block', marginBottom: 12 }}>
                {t('cashRegisters.filter.hiddenCount', {
                  count: hiddenDecommissionedCount,
                })}
              </Typography.Text>
            ) : null}
            {viewMode === 'grid' ? (
              <CashRegisterGrid
                registers={visibleRegisters}
                loading={registersLoading}
                canCreate={canCreate}
                canManage={canCreate}
                totalRegisterCount={allRegisters.length}
                canDecommission={canDecommission}
                statusLabel={statusLabel}
                onEdit={setDetailRegister}
                onDecommission={(record) => {
                  setDecommissionReason('');
                  setDecommissionRegister(record);
                }}
              />
            ) : (
              <>
                {canDecommission ? (
                  <BulkDecommissionBar
                    selectedCount={selectedRows.length}
                    disabled={bulkDecommissionMutation.isPending}
                    onDecommission={() => setBulkDecommissionOpen(true)}
                  />
                ) : null}
                <CashRegisterTable
                  registers={visibleRegisters}
                  loading={registersLoading}
                  canCreate={canCreate}
                  canManage={canCreate}
                  totalRegisterCount={allRegisters.length}
                  canDecommission={canDecommission}
                  statusLabel={statusLabel}
                  selectedRowKeys={canDecommission ? selectedRowKeys : undefined}
                  onSelectionChange={
                    canDecommission
                      ? (keys, rows) => {
                          setSelectedRowKeys(keys);
                          setSelectedRows(rows);
                        }
                      : undefined
                  }
                  rowClassName={(record) =>
                    isDecommissionedRegister(rawRegisterStatus(record))
                      ? styles.decommissionedRow
                      : ''
                  }
                  onEdit={setDetailRegister}
                  onDecommission={(record) => {
                    setDecommissionReason('');
                    setDecommissionRegister(record);
                  }}
                  onRegisterAction={handleRegisterAction}
                />
              </>
            )}
            <div style={{ display: 'flex', justifyContent: 'flex-end', marginTop: 16 }}>
              <Pagination
                current={page}
                pageSize={REGISTER_LIST_PAGE_SIZE}
                total={registerTotalCount}
                showSizeChanger={false}
                onChange={(nextPage) => setPage(nextPage)}
                showTotal={(total) => t('cashRegisters.filter.totalCount', { count: total })}
              />
            </div>
          </>
        )}
      </Card>

      <RegisterDetailModal
        open={detailRegister != null}
        register={detailRegister}
        onClose={() => setDetailRegister(null)}
        statusLabel={statusLabel}
        showHardDelete={allowHardDeleteUi}
        onHardDelete={
          allowHardDeleteUi && detailRegister
            ? () => {
                setHardDeleteConfirm('');
                setHardDeleteRegister(detailRegister);
              }
            : undefined
        }
      />

      <BulkDecommissionModal
        open={bulkDecommissionOpen}
        registers={selectedRows}
        onCancel={() => setBulkDecommissionOpen(false)}
        onConfirm={(reason) => bulkDecommissionMutation.mutate({ registers: selectedRows, reason })}
        confirmLoading={bulkDecommissionMutation.isPending}
      />

      <CreateCashRegisterModal
        visible={createOpen}
        tenantId={selectedTenantId}
        onClose={() => setCreateOpen(false)}
        onSuccess={() => {
          void invalidateRegisterQueries();
        }}
      />

      <DecommissionModal
        open={decommissionRegister != null}
        register={decommissionRegister}
        reason={decommissionReason}
        onReasonChange={setDecommissionReason}
        onCancel={() => {
          setDecommissionRegister(null);
          setDecommissionReason('');
          setPendingGracePeriod(null);
        }}
        onConfirm={submitDecommission}
        confirmLoading={decommissionMutation.isPending}
        gracePeriod={pendingGracePeriod}
        onUndoGracePeriod={() => {
          if (pendingGracePeriod?.id) {
            undoGraceMutation.mutate(pendingGracePeriod.id);
          }
        }}
        undoLoading={undoGraceMutation.isPending}
      />

      <CashRegisterHardDeleteModal
        open={hardDeleteRegister != null}
        register={hardDeleteRegister}
        confirmText={hardDeleteConfirm}
        onConfirmTextChange={setHardDeleteConfirm}
        onCancel={() => {
          setHardDeleteRegister(null);
          setHardDeleteConfirm('');
        }}
        onConfirm={submitHardDelete}
        confirmLoading={hardDeleteMutation.isPending}
      />
    </AdminPageShell>
  );
}
