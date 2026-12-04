import { expect, test } from '@playwright/test';

import { openCashRegister, login, openLogin } from '../../e2e/helpers/login';
import { addNamedProduct, emptyCart, payButton } from '../../e2e/helpers/sale';

const CASHIER_USER = 'cashier1';
const CASHIER_PASSWORD = 'DevCashier1!';
const STORNO_ENTRY = 'Storno / Rückerstattung';

test.describe('Tenant POS UI config', () => {
  test.describe.configure({ timeout: 180_000 });

  test('cashier1 hides storno and keeps the cart on the right', async ({ page }) => {
    await page.route('**/*vertical-profile*', async (route) => {
      const response = await route.fetch();
      const body = (await response.json()) as Record<string, unknown>;
      const features = { ...(asRecord(body.posFeatures) ?? asRecord(body.PosFeatures)) };
      features.storno = false;
      features.voucher = false;
      const chrome = { ...(asRecord(body.posChrome) ?? asRecord(body.PosChrome)) };
      chrome.cartPosition = 'right';
      body.posFeatures = features;
      body.posChrome = chrome;
      await route.fulfill({ response, json: body });
    });

    await openLogin(page, 'dev');
    await login(page, CASHIER_USER, CASHIER_PASSWORD);
    await openCashRegister(page);

    await expect(page.getByTestId('pos-split-layout-cart-right')).toBeVisible();

    await emptyCart(page);
    await addNamedProduct(page, 'Suppe');
    await expect(payButton(page)).toBeEnabled({ timeout: 20_000 });
    await payButton(page).click();

    await expect(page.getByRole('button', { name: /^Bar\b/ })).toBeVisible();
    await expect(page.getByRole('button', { name: STORNO_ENTRY })).toHaveCount(0);
  });
});

function asRecord(value: unknown): Record<string, unknown> | null {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : null;
}
