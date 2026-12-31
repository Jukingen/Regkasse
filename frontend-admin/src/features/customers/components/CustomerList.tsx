import { DeleteOutlined, EditOutlined, GiftOutlined } from '@ant-design/icons';
import { Button, Popconfirm, Space, Table, Tag, Tooltip } from 'antd';
import React from 'react';

import type { BenefitAssignment } from '@/api/admin/benefit-assignments';
import { Customer } from '@/api/generated/model';
import { isSuperAdmin } from '@/features/auth/constants/roles';
import { useAuth } from '@/features/auth/hooks/useAuth';
import { isSystemCustomer } from '@/features/customers/constants/walkInCustomer';
import { usePermissions } from '@/hooks/usePermissions';
import { formatDate, useI18n } from '@/i18n';
import { PERMISSIONS } from '@/shared/auth/permissions';

type CustomerAddressData = {
  street?: string | null;
  postalCode?: string | null;
  city?: string | null;
};

/** List/search row: backend CustomerListItemDto may include tenant labels for Super Admin. */
type CustomerListRow = Customer & {
  addressData?: CustomerAddressData | null;
  tenantName?: string | null;
  tenantSlug?: string | null;
};

interface CustomerListProps {
  data: CustomerListRow[];
  loading: boolean;
  onEdit: (customer: Customer) => void;
  onDelete: (id: string) => void;
  /** Navigate to benefit-assignments filtered for this customer. */
  onManageBenefits?: (customer: Customer) => void;
  /** Optional: show benefit summary per customer. Fail-safe when undefined or empty. */
  benefitAssignments?: BenefitAssignment[] | null;
}

/** Active assignments for a customer; safe labels from benefit definition. */
function getBenefitSummaryForCustomer(
  customerId: string | undefined,
  assignments: BenefitAssignment[] | undefined | null,
  benefitFallback: string
): { label: string; code?: string }[] {
  if (!customerId || !Array.isArray(assignments)) return [];
  return assignments
    .filter((a) => a.customerId === customerId && a.isActive)
    .map((a) => ({
      label: a.benefitDefinition?.name ?? a.benefitDefinition?.code ?? benefitFallback,
      code: a.benefitDefinition?.code,
    }))
    .filter((x) => x.label);
}

export default function CustomerList({
  data,
  loading,
  onEdit,
  onDelete,
  onManageBenefits,
  benefitAssignments,
}: CustomerListProps) {
  const { t, formatLocale } = useI18n();
  const { user } = useAuth();
  const { hasPermission } = usePermissions();
  const superAdmin = isSuperAdmin(user?.role);
  const canViewBenefits = hasPermission(PERMISSIONS.BENEFIT_VIEW);
  const canManageCustomers = hasPermission(PERMISSIONS.CUSTOMER_MANAGE);
  const dataSource = Array.isArray(data) ? data : [];
  const columns = [
    {
      title: t('customers.list.columnName'),
      dataIndex: 'name',
      key: 'name',
      render: (text: string) => <span style={{ fontWeight: 500 }}>{text}</span>,
    },
    {
      title: t('customers.list.columnCustomerNumber'),
      dataIndex: 'customerNumber',
      key: 'customerNumber',
      render: (value: string | null | undefined) =>
        value?.trim() ? value : t('customers.list.tenantFallback'),
    },
    ...(superAdmin
      ? [
          {
            title: t('customers.list.columnTenant'),
            key: 'tenant',
            ellipsis: true,
            render: (_: unknown, record: CustomerListRow) => {
              const name = record.tenantName?.trim() || record.tenant?.name?.trim() || '';
              const slug = record.tenantSlug?.trim() || '';
              const label =
                name && slug
                  ? t('customers.list.tenantLabel', { name, slug })
                  : name || slug || t('customers.list.tenantFallback');
              const tag = (
                <Tag
                  variant="filled"
                  style={{
                    maxWidth: 220,
                    overflow: 'hidden',
                    textOverflow: 'ellipsis',
                    marginInlineEnd: 0,
                  }}
                >
                  {label}
                </Tag>
              );
              return record.tenantId ? <Tooltip title={record.tenantId}>{tag}</Tooltip> : tag;
            },
          },
        ]
      : []),
    {
      title: t('customers.list.columnContact'),
      key: 'contact',
      render: (_: unknown, record: Customer) => (
        <Space orientation="vertical" size={0}>
          {record.email && <span>{record.email}</span>}
          {record.phone && <span style={{ fontSize: 12, color: '#888' }}>{record.phone}</span>}
        </Space>
      ),
    },
    {
      title: t('customers.list.columnAddress'),
      key: 'address',
      render: (_: unknown, record: CustomerListRow) => {
        const structured = [record.addressData?.street, record.addressData?.postalCode, record.addressData?.city]
          .filter((part) => Boolean(part && String(part).trim()))
          .join(', ');
        return structured || record.address || '—';
      },
    },
    {
      title: t('customers.list.columnPoints'),
      dataIndex: 'loyaltyPoints',
      key: 'loyaltyPoints',
      render: (points: number) => points || 0,
    },
    {
      title: t('customers.list.columnTotalSpent'),
      dataIndex: 'totalSpent',
      key: 'totalSpent',
      render: (val: number) => `€${(val || 0).toFixed(2)}`,
    },
    {
      title: t('customers.list.columnVisits'),
      dataIndex: 'visitCount',
      key: 'visitCount',
      render: (val: number) => val || 0,
    },
    {
      title: t('customers.list.columnLastVisit'),
      dataIndex: 'lastVisit',
      key: 'lastVisit',
      render: (value: string | null | undefined) =>
        value ? formatDate(value, formatLocale) : t('customers.list.tenantFallback'),
    },
    {
      title: t('customers.list.columnBenefits'),
      key: 'benefits',
      render: (_: unknown, record: Customer) => {
        const items = getBenefitSummaryForCustomer(
          record.id,
          benefitAssignments,
          t('customers.list.benefitFallback')
        );
        if (items.length === 0) return <span style={{ color: '#999' }}>—</span>;
        const content = (
          <Space size={4} wrap>
            {items.slice(0, 3).map((item, i) => (
              <Tag key={i} icon={<GiftOutlined />}>
                {item.label}
              </Tag>
            ))}
            {items.length > 3 && <Tag>+{items.length - 3}</Tag>}
          </Space>
        );
        return items.length > 2 ? (
          <Tooltip title={items.map((x) => x.label).join(', ')}>{content}</Tooltip>
        ) : (
          content
        );
      },
    },
    {
      title: t('customers.list.columnStatus'),
      key: 'status',
      render: (_: unknown, record: Customer) => (
        <Space>
          {record.isActive ? (
            <Tag color="green">{t('customers.list.statusActive')}</Tag>
          ) : (
            <Tag color="red">{t('customers.list.statusInactive')}</Tag>
          )}
          {record.isVip && <Tag color="gold">{t('customers.list.tagVip')}</Tag>}
        </Space>
      ),
    },
    {
      title: t('customers.list.columnSystem'),
      dataIndex: 'isSystem',
      key: 'isSystem',
      render: (_: boolean, record: Customer) =>
        isSystemCustomer(record) ? <Tag color="blue">{t('customers.list.tagSystem')}</Tag> : null,
    },
    {
      title: t('customers.list.columnActions'),
      key: 'actions',
      render: (_: unknown, record: Customer) => {
        const systemCustomer = isSystemCustomer(record);
        const canMutate = superAdmin || !systemCustomer;

        if (!canMutate) {
          return (
            <Tooltip title={t('customers.list.systemCustomerProtected')}>
              <Tag color="default">{t('customers.list.tagProtected')}</Tag>
            </Tooltip>
          );
        }

        return (
          <Space>
            {canManageCustomers ? (
              <Button icon={<EditOutlined />} onClick={() => onEdit(record)} />
            ) : null}
            {onManageBenefits && (
              <Tooltip title={t('customers.list.manageBenefits')}>
                <Button icon={<GiftOutlined />} onClick={() => onManageBenefits(record)} />
              </Tooltip>
            )}
            {canManageCustomers ? (
              <Popconfirm
                title={t('customers.list.deleteConfirmTitle')}
                description={t('customers.list.deleteConfirmDescription')}
                onConfirm={() => record.id && onDelete(record.id)}
                okText={t('common.buttons.yes')}
                cancelText={t('common.buttons.no')}
              >
                <Button danger icon={<DeleteOutlined />} />
              </Popconfirm>
            ) : null}
          </Space>
        );
      },
    },
  ];

  const visibleColumns = columns.filter((col) => canViewBenefits || col.key !== 'benefits');

  return (
    <Table
      dataSource={dataSource}
      columns={visibleColumns}
      rowKey="id"
      loading={loading}
      pagination={{
        pageSize: 10,
        showSizeChanger: true,
      }}
    />
  );
}
