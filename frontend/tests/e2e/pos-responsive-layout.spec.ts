import { expect, test, type Page } from '@playwright/test';

import { openCashRegister, login, openLogin } from '../../e2e/helpers/login';

const CASHIER_USER = 'cashier1';
const CASHIER_PASSWORD = 'DevCashier1!';

type ProfilePatch = {
  cartPosition?: 'left' | 'right';
  tableCount?: number;
  tables?: boolean;
};

async function stubVerticalProfile(page: Page, patch: ProfilePatch): Promise<void> {
  await page.route('**/*vertical-profile*', async (route) => {
    const response = await route.fetch();
    const body = (await response.json()) as Record<string, unknown>;
    const features = { ...(asRecord(body.posFeatures) ?? asRecord(body.PosFeatures)) };
    const chrome = { ...(asRecord(body.posChrome) ?? asRecord(body.PosChrome)) };
    if (patch.tables !== undefined) features.tables = patch.tables;
    if (patch.cartPosition) chrome.cartPosition = patch.cartPosition;
    if (patch.tableCount !== undefined) chrome.tableCount = patch.tableCount;
    body.posFeatures = features;
    body.posChrome = chrome;
    await route.fulfill({ response, json: body });
  });
}

async function openPos(page: Page): Promise<void> {
  await openLogin(page, 'dev');
  await login(page, CASHIER_USER, CASHIER_PASSWORD);
  await openCashRegister(page);
}

function asRecord(value: unknown): Record<string, unknown> | null {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}

test.describe('POS responsive layout', () => {
  test.describe.configure({ timeout: 180_000 });

  test('phone portrait stays stacked', async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 740 });
    await stubVerticalProfile(page, { cartPosition: 'right', tables: true, tableCount: 10 });
    await openPos(page);

    await expect(page.getByTestId('pos-stack-layout')).toBeVisible();
    await expect(page.getByTestId('pos-split-layout')).toHaveCount(0);
    await expect(page.getByTestId('pos-split-layout-cart-right')).toHaveCount(0);
  });

  test('phone landscape stays stacked when height is short', async ({ page }) => {
    await page.setViewportSize({ width: 844, height: 390 });
    await stubVerticalProfile(page, { cartPosition: 'left', tables: true, tableCount: 10 });
    await openPos(page);

    await expect(page.getByTestId('pos-stack-layout')).toBeVisible();
    await expect(page.getByTestId('pos-split-layout')).toHaveCount(0);
  });

  test('tablet shows a left-cart split by default', async ({ page }) => {
    await page.setViewportSize({ width: 768, height: 1024 });
    await stubVerticalProfile(page, { cartPosition: 'left', tables: true, tableCount: 8 });
    await openPos(page);

    await expect(page.getByTestId('pos-split-layout')).toBeVisible();
    await expect(page.getByTestId('pos-split-cart-narrow')).toBeVisible();
    await expect(page.getByTestId('pos-stack-layout')).toHaveCount(0);
  });

  test('tablet honors cart position right', async ({ page }) => {
    await page.setViewportSize({ width: 768, height: 1024 });
    await stubVerticalProfile(page, { cartPosition: 'right', tables: true, tableCount: 8 });
    await openPos(page);

    await expect(page.getByTestId('pos-split-layout-cart-right')).toBeVisible();
  });

  test('tablet with 50 tables uses the strip and range counter', async ({ page }) => {
    await page.setViewportSize({ width: 768, height: 1024 });
    await stubVerticalProfile(page, { cartPosition: 'left', tables: true, tableCount: 50 });
    await openPos(page);

    await expect(page.getByTestId('pos-split-layout')).toBeVisible();
    await expect(page.getByTestId('pos-table-strip')).toBeVisible();
    await expect(page.getByTestId('pos-table-range')).toBeVisible();
    await expect(page.getByTestId('pos-table-range')).toHaveText(/\d+\s*[–-]\s*\d+\s*\/\s*50/);
  });
});
