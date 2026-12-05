import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin turns tips on and saves tip percentages', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = {
    storno: true,
    voucher: true,
    cartPosition: 'left',
    hiddenCategories: [] as string[],
    quickCashButtons: [10, 20, 50],
    categoryOrder: [] as string[],
    tableCount: 10,
    tableNames: [] as string[],
    favoriteProductIds: [] as string[],
    tips: false,
    tipOptions: [5, 10, 15],
  };
  const puts: Array<typeof config> = [];

  await page.route('**/*', async (route) => {
    const url = route.request().url();
    if (!url.includes('/api/admin/pos-ui')) {
      await route.fallback();
      return;
    }
    if (route.request().method() === 'PUT') {
      const body = route.request().postDataJSON() as typeof config;
      puts.push(body);
      config = { ...config, ...body };
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(config),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(config),
    });
  });

  await injectAdminSession(page);
  await page.goto('/settings/pos-layout', { waitUntil: 'domcontentloaded' });

  const tips = page.getByRole('switch', { name: 'Trinkgeld' });
  await expect(page.getByRole('heading', { name: 'Kassenlayout' })).toBeVisible();
  await expect(tips).not.toBeChecked();
  const tipOptions = page.getByTestId('pos-layout-tip-options');
  await expect(tipOptions).toHaveValue('5, 10, 15');

  await tips.click();
  await expect(tips).toBeChecked();
  await tipOptions.fill('5, 10, 20');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]?.tips).toBe(true);
  expect(puts[0]?.tipOptions).toEqual([5, 10, 20]);

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('switch', { name: 'Trinkgeld' })).toBeChecked();
  await expect(page.getByTestId('pos-layout-tip-options')).toHaveValue('5, 10, 20');
});
