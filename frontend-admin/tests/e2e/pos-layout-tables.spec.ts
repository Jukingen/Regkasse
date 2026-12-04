import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin saves table count and custom table names', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = {
    storno: true,
    voucher: true,
    cartPosition: 'left',
    hiddenCategories: [] as string[],
    quickCashButtons: [10, 20, 50],
    tableCount: 10,
    tableNames: [] as string[],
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
      config = {
        ...config,
        ...body,
        tableCount: body.tableCount ?? config.tableCount,
        tableNames: body.tableNames ?? [],
      };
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

  await expect(page.getByRole('heading', { name: 'Kassenlayout' })).toBeVisible();
  const tableCount = page.getByRole('spinbutton', { name: 'Anzahl Tische' });
  const tableNames = page.getByRole('textbox', { name: 'Tischnamen' });
  await expect(tableCount).toHaveValue('10');

  await tableCount.fill('12');
  await tableNames.fill('Terrasse, Bar');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]?.tableCount).toBe(12);
  expect(puts[0]?.tableNames).toEqual(['Terrasse', 'Bar']);

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('spinbutton', { name: 'Anzahl Tische' })).toHaveValue('12');
  await expect(page.getByRole('textbox', { name: 'Tischnamen' })).toHaveValue('Terrasse, Bar');
});
