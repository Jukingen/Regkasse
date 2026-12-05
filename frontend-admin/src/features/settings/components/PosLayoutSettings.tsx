'use client';

import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, InputNumber, Radio, Select, Switch, Tag, Typography } from 'antd';
import { useEffect, useMemo } from 'react';

import { useAdminCategoriesList } from '@/api/admin/categories';
import { useAdminProductsList } from '@/api/admin/products';
import {
  fetchPosUiConfig,
  formatTableNames,
  parseQuickCashText,
  parseTableNamesText,
  parseTipOptionsText,
  updatePosUiConfig,
  type PosUiConfig,
} from '@/features/settings/api/posLayoutApi';
import { useNotify } from '@/hooks/useNotify';
import { usePermissions } from '@/hooks/usePermissions';
import { useI18n } from '@/i18n';
import { PERMISSIONS } from '@/shared/auth/permissions';

const liveRegionStyle = {
  position: 'absolute' as const,
  width: 1,
  height: 1,
  padding: 0,
  margin: -1,
  overflow: 'hidden' as const,
  clip: 'rect(0, 0, 0, 0)',
  whiteSpace: 'nowrap' as const,
  border: 0,
};

export function PosLayoutSettings() {
  const { t } = useI18n();
  const notify = useNotify();
  const { hasPermission } = usePermissions();
  const canManage = hasPermission(PERMISSIONS.POS_UI_MANAGE);
  const queryClient = useQueryClient();
  const [form] = Form.useForm<
    PosUiConfig & { quickCashText: string; tipOptionsText: string; tableNamesText: string }
  >();
  const categories = useAdminCategoriesList();
  const products = useAdminProductsList({ pageNumber: 1, pageSize: 200, isActive: 'true' });
  const categoryOptions = useMemo(
    () =>
      (categories.data ?? [])
        .filter((category) => category.isActive !== false)
        .map((category) => ({ value: category.id, label: category.name }))
        .sort((left, right) => left.label.localeCompare(right.label)),
    [categories.data]
  );
  const productOptions = useMemo(
    () =>
      (products.data?.items ?? [])
        .filter((product) => product.isActive !== false && typeof product.id === 'string' && product.id.length > 0)
        .map((product) => ({ value: product.id as string, label: product.name ?? product.id ?? '' }))
        .sort((left, right) => left.label.localeCompare(right.label)),
    [products.data]
  );
  const orderableCategories = useMemo(
    () =>
      (categories.data ?? [])
        .filter((category) => category.isActive !== false)
        .map((category) => ({
          token: category.key?.trim() || category.id,
          name: category.name,
        })),
    [categories.data]
  );
  const storno = Form.useWatch('storno', form);
  const voucher = Form.useWatch('voucher', form);
  const cartPosition = Form.useWatch('cartPosition', form);
  const stornoOn = storno !== false;
  const voucherOn = voucher !== false;
  const cartOnRight = cartPosition === 'right';

  const query = useQuery({
    queryKey: ['admin', 'pos-ui'],
    queryFn: fetchPosUiConfig,
  });

  useEffect(() => {
    if (query.data) {
      form.setFieldsValue({
        ...query.data,
        quickCashText: query.data.quickCashButtons.join(', '),
        tipOptionsText: query.data.tipOptions.join(', '),
        tableNamesText: formatTableNames(query.data.tableNames),
      });
    }
  }, [query.data, form]);

  const save = useMutation({
    mutationFn: updatePosUiConfig,
    onSuccess: async (saved) => {
      form.setFieldsValue({
        ...saved,
        quickCashText: saved.quickCashButtons.join(', '),
        tipOptionsText: saved.tipOptions.join(', '),
        tableNamesText: formatTableNames(saved.tableNames),
      });
      await queryClient.invalidateQueries({ queryKey: ['admin', 'pos-ui'] });
      notify.successKey('settings.posLayout.saveSuccess');
    },
    onError: () => {
      notify.errorKey('settings.posLayout.saveFailed');
    },
  });

  const formLocked = !canManage || query.isLoading || query.isError || save.isPending;

  return (
    <Card title={t('settings.posLayout.cardTitle')} loading={query.isLoading}>
      <span style={liveRegionStyle} aria-live="polite">
        {save.isPending ? t('settings.posLayout.saving') : ''}
      </span>
      {query.isError ? (
        <Alert type="error" showIcon title={t('settings.posLayout.loadFailed')} />
      ) : null}
      {!canManage ? (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 16 }}
          title={t('settings.posLayout.readOnly')}
        />
      ) : null}
      <Typography.Paragraph type="secondary">{t('settings.posLayout.description')}</Typography.Paragraph>
      <Form
        form={form}
        layout="vertical"
        disabled={formLocked}
        aria-busy={save.isPending}
        initialValues={{
          storno: true,
          voucher: true,
          cartPosition: 'left',
          hiddenCategories: [],
          quickCashText: '10, 20, 50',
          categoryOrder: [],
          tableCount: 10,
          tableNamesText: '',
          favoriteProductIds: [],
          tips: false,
          tipOptionsText: '5, 10, 15',
        }}
        onFinish={(values) => {
          const parsed = parseQuickCashText(values.quickCashText ?? '');
          const tipPercents = parseTipOptionsText(values.tipOptionsText ?? '');
          if (!parsed.ok || !tipPercents.ok) {
            form.setFields([
              ...(!parsed.ok
                ? [{ name: 'quickCashText' as const, errors: [t('settings.posLayout.quickCashInvalid')] }]
                : []),
              ...(!tipPercents.ok
                ? [{ name: 'tipOptionsText' as const, errors: [t('settings.posLayout.tipOptionsInvalid')] }]
                : []),
            ]);
            return;
          }
          const tableCount = values.tableCount;
          if (!Number.isInteger(tableCount) || tableCount < 1 || tableCount > 50) {
            form.setFields([{ name: 'tableCount', errors: [t('settings.posLayout.tableCountInvalid')] }]);
            return;
          }
          const names = parseTableNamesText(values.tableNamesText ?? '', tableCount);
          if (!names.ok) {
            form.setFields([{ name: 'tableNamesText', errors: [t('settings.posLayout.tableNamesInvalid')] }]);
            return;
          }
          const favoriteProductIds = values.favoriteProductIds ?? [];
          if (favoriteProductIds.length > 5) {
            form.setFields([
              { name: 'favoriteProductIds', errors: [t('settings.posLayout.favoriteProductsInvalid')] },
            ]);
            return;
          }
          save.mutate({
            storno: values.storno,
            voucher: values.voucher,
            cartPosition: values.cartPosition,
            hiddenCategories: values.hiddenCategories ?? [],
            quickCashButtons: parsed.values,
            categoryOrder: values.categoryOrder ?? [],
            tableCount,
            tableNames: names.values,
            favoriteProductIds,
            tips: values.tips === true,
            tipOptions: tipPercents.values,
          });
        }}
      >
        <Form.Item
          name="storno"
          label={t('settings.posLayout.storno')}
          extra={<span id="pos-layout-storno-help">{t('settings.posLayout.stornoHelp')}</span>}
          valuePropName="checked"
        >
          <SwitchField
            testId="pos-layout-storno"
            label={t('settings.posLayout.storno')}
            describedBy="pos-layout-storno-help"
          />
        </Form.Item>
        <Form.Item
          name="voucher"
          label={t('settings.posLayout.voucher')}
          extra={<span id="pos-layout-voucher-help">{t('settings.posLayout.voucherHelp')}</span>}
          valuePropName="checked"
        >
          <SwitchField
            testId="pos-layout-voucher"
            label={t('settings.posLayout.voucher')}
            describedBy="pos-layout-voucher-help"
          />
        </Form.Item>
        <Form.Item
          name="cartPosition"
          label={t('settings.posLayout.cartPosition')}
          extra={<span id="pos-layout-cart-help">{t('settings.posLayout.cartHelp')}</span>}
        >
          <Radio.Group aria-label={t('settings.posLayout.cartPosition')} aria-describedby="pos-layout-cart-help">
            <Radio.Button value="left" data-testid="pos-layout-cart-left">
              {t('settings.posLayout.cartLeft')}
            </Radio.Button>
            <Radio.Button value="right" data-testid="pos-layout-cart-right">
              {t('settings.posLayout.cartRight')}
            </Radio.Button>
          </Radio.Group>
        </Form.Item>
        <Form.Item
          name="hiddenCategories"
          label={t('settings.posLayout.hiddenCategories')}
          extra={<span id="pos-layout-hidden-categories-help">{t('settings.posLayout.hiddenCategoriesHelp')}</span>}
        >
          <Select
            mode="multiple"
            allowClear
            optionFilterProp="label"
            optionLabelProp="label"
            options={categoryOptions}
            aria-label={t('settings.posLayout.hiddenCategories')}
            aria-describedby="pos-layout-hidden-categories-help"
            data-testid="pos-layout-hidden-categories"
          />
        </Form.Item>
        <Form.Item
          name="quickCashText"
          label={t('settings.posLayout.quickCashButtons')}
          extra={<span id="pos-layout-quick-cash-help">{t('settings.posLayout.quickCashHelp')}</span>}
          rules={[
            {
              validator: async (_, value: string) => {
                if (!parseQuickCashText(value ?? '').ok) {
                  throw new Error(t('settings.posLayout.quickCashInvalid'));
                }
              },
            },
          ]}
        >
          <Input
            aria-label={t('settings.posLayout.quickCashButtons')}
            aria-describedby="pos-layout-quick-cash-help"
            data-testid="pos-layout-quick-cash"
          />
        </Form.Item>
        <Form.Item
          name="categoryOrder"
          label={t('settings.posLayout.categoryOrder')}
          extra={<span id="pos-layout-category-order-help">{t('settings.posLayout.categoryOrderHelp')}</span>}
        >
          <CategoryOrderList
            categories={orderableCategories}
            disabled={formLocked}
            label={t('settings.posLayout.categoryOrder')}
            emptyLabel={t('settings.posLayout.categoryOrderEmpty')}
            upLabel={(name) => t('settings.posLayout.categoryOrderUp', { name })}
            downLabel={(name) => t('settings.posLayout.categoryOrderDown', { name })}
          />
        </Form.Item>
        <Form.Item
          name="tableCount"
          label={t('settings.posLayout.tableCount')}
          extra={<span id="pos-layout-table-count-help">{t('settings.posLayout.tableCountHelp')}</span>}
        >
          <InputNumber
            min={1}
            max={50}
            precision={0}
            style={{ width: '100%' }}
            aria-label={t('settings.posLayout.tableCount')}
            aria-describedby="pos-layout-table-count-help"
            data-testid="pos-layout-table-count"
          />
        </Form.Item>
        <Form.Item
          name="tableNamesText"
          label={t('settings.posLayout.tableNames')}
          extra={<span id="pos-layout-table-names-help">{t('settings.posLayout.tableNamesHelp')}</span>}
        >
          <Input.TextArea
            rows={3}
            aria-label={t('settings.posLayout.tableNames')}
            aria-describedby="pos-layout-table-names-help"
            data-testid="pos-layout-table-names"
          />
        </Form.Item>
        <Form.Item
          name="favoriteProductIds"
          label={t('settings.posLayout.favoriteProducts')}
          extra={<span id="pos-layout-favorites-help">{t('settings.posLayout.favoriteProductsHelp')}</span>}
        >
          <Select
            mode="multiple"
            maxCount={5}
            allowClear
            optionFilterProp="label"
            optionLabelProp="label"
            options={productOptions}
            aria-label={t('settings.posLayout.favoriteProducts')}
            aria-describedby="pos-layout-favorites-help"
            data-testid="pos-layout-favorites"
          />
        </Form.Item>
        <Form.Item
          name="tips"
          label={t('settings.posLayout.tips')}
          extra={<span id="pos-layout-tips-help">{t('settings.posLayout.tipsHelp')}</span>}
          valuePropName="checked"
        >
          <SwitchField
            testId="pos-layout-tips"
            label={t('settings.posLayout.tips')}
            describedBy="pos-layout-tips-help"
          />
        </Form.Item>
        <Form.Item
          name="tipOptionsText"
          label={t('settings.posLayout.tipOptions')}
          extra={<span id="pos-layout-tip-options-help">{t('settings.posLayout.tipOptionsHelp')}</span>}
          rules={[
            {
              validator: async (_, value: string) => {
                if (!parseTipOptionsText(value ?? '').ok) {
                  throw new Error(t('settings.posLayout.tipOptionsInvalid'));
                }
              },
            },
          ]}
        >
          <Input
            aria-label={t('settings.posLayout.tipOptions')}
            aria-describedby="pos-layout-tip-options-help"
            data-testid="pos-layout-tip-options"
          />
        </Form.Item>
        <PosLayoutPreview
          title={t('settings.posLayout.previewTitle')}
          hint={t('settings.posLayout.previewHint')}
          cartLabel={t('settings.posLayout.previewCart')}
          productsLabel={t('settings.posLayout.previewProducts')}
          stornoLabel={stornoOn ? t('settings.posLayout.previewStornoOn') : t('settings.posLayout.previewStornoOff')}
          voucherLabel={
            voucherOn ? t('settings.posLayout.previewVoucherOn') : t('settings.posLayout.previewVoucherOff')
          }
          stornoOn={stornoOn}
          voucherOn={voucherOn}
          cartOnRight={cartOnRight}
        />
        <Button
          type="primary"
          htmlType="submit"
          data-testid="pos-layout-save"
          loading={save.isPending}
          disabled={!canManage || query.isError}
          aria-label={save.isPending ? t('settings.posLayout.saving') : t('settings.posLayout.save')}
        >
          {save.isPending ? t('settings.posLayout.saving') : t('settings.posLayout.save')}
        </Button>
      </Form>
    </Card>
  );
}

function SwitchField({
  testId,
  label,
  describedBy,
  checked,
  onChange,
  disabled,
}: {
  testId: string;
  label: string;
  describedBy: string;
  checked?: boolean;
  onChange?: (next: boolean) => void;
  disabled?: boolean;
}) {
  return (
    <Switch
      data-testid={testId}
      aria-label={label}
      aria-describedby={describedBy}
      checked={checked}
      disabled={disabled}
      onChange={onChange}
    />
  );
}

function CategoryOrderList({
  categories,
  value,
  onChange,
  disabled,
  label,
  emptyLabel,
  upLabel,
  downLabel,
}: {
  categories: { token: string; name: string }[];
  value?: string[];
  onChange?: (next: string[]) => void;
  disabled?: boolean;
  label: string;
  emptyLabel: string;
  upLabel: (name: string) => string;
  downLabel: (name: string) => string;
}) {
  const saved = value ?? [];
  const ordered = categories
    .map((category, index) => {
      const byToken = saved.indexOf(category.token);
      const byName =
        byToken >= 0
          ? byToken
          : saved.findIndex((item) => item.localeCompare(category.name, undefined, { sensitivity: 'accent' }) === 0);
      return { category, index, rank: byName >= 0 ? byName : Number.POSITIVE_INFINITY };
    })
    .sort((left, right) => left.rank - right.rank || left.index - right.index)
    .map((entry) => entry.category);

  const move = (index: number, direction: -1 | 1) => {
    const next = [...ordered];
    const target = index + direction;
    if (target < 0 || target >= next.length) return;
    const [item] = next.splice(index, 1);
    if (!item) return;
    next.splice(target, 0, item);
    onChange?.(next.map((category) => category.token));
  };

  if (ordered.length === 0) {
    return <Typography.Text type="secondary">{emptyLabel}</Typography.Text>;
  }

  return (
    <ul
      aria-label={label}
      data-testid="pos-layout-category-order"
      style={{ listStyle: 'none', margin: 0, padding: 0 }}
    >
      {ordered.map((category, index) => (
        <li key={category.token} style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 8 }}>
          <span style={{ flex: 1 }}>{category.name}</span>
          <Button
            htmlType="button"
            aria-label={upLabel(category.name)}
            disabled={disabled || index === 0}
            onClick={() => move(index, -1)}
          >
            ↑
          </Button>
          <Button
            htmlType="button"
            aria-label={downLabel(category.name)}
            disabled={disabled || index === ordered.length - 1}
            onClick={() => move(index, 1)}
          >
            ↓
          </Button>
        </li>
      ))}
    </ul>
  );
}

function PosLayoutPreview({
  title,
  hint,
  cartLabel,
  productsLabel,
  stornoLabel,
  voucherLabel,
  stornoOn,
  voucherOn,
  cartOnRight,
}: {
  title: string;
  hint: string;
  cartLabel: string;
  productsLabel: string;
  stornoLabel: string;
  voucherLabel: string;
  stornoOn: boolean;
  voucherOn: boolean;
  cartOnRight: boolean;
}) {
  return (
    <section
      aria-label={title}
      data-testid="pos-layout-preview"
      data-cart={cartOnRight ? 'right' : 'left'}
      style={{ marginBottom: 24 }}
    >
      <Typography.Title level={5} style={{ marginTop: 0 }}>
        {title}
      </Typography.Title>
      <Typography.Paragraph type="secondary">{hint}</Typography.Paragraph>
      <div
        style={{
          display: 'flex',
          flexDirection: cartOnRight ? 'row-reverse' : 'row',
          gap: 8,
          minHeight: 112,
        }}
      >
        <div
          style={{
            flex: '0 0 38%',
            border: '1px solid var(--ant-color-border, #d9d9d9)',
            borderRadius: 8,
            padding: 12,
            background: 'var(--ant-color-fill-quaternary, #fafafa)',
          }}
        >
          <Typography.Text strong>{cartLabel}</Typography.Text>
        </div>
        <div
          style={{
            flex: 1,
            border: '1px solid var(--ant-color-border, #d9d9d9)',
            borderRadius: 8,
            padding: 12,
          }}
        >
          <Typography.Text type="secondary">{productsLabel}</Typography.Text>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginTop: 12 }}>
            <Tag color={stornoOn ? 'blue' : 'default'} data-testid="pos-layout-preview-storno">
              {stornoLabel}
            </Tag>
            <Tag color={voucherOn ? 'green' : 'default'} data-testid="pos-layout-preview-voucher">
              {voucherLabel}
            </Tag>
          </div>
        </div>
      </div>
    </section>
  );
}
