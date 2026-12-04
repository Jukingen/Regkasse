import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin pins favorite products for the register', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = {
    storno: true,
    voucher: true,
    cartPosition: 'left',
    hiddenCategories: [] as string[],
    quickCashButtons: [10, 20, 50],
    favoriteProductIds: [] as string[],
  };
  const puts: Array<typeof config> = [];

  await page.route('**/*', async (route) => {
    const url = route.request().url();
    if (url.includes('/api/admin/products') && route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          items: [
            { id: 'cola', name: 'Cola', isActive: true },
            { id: 'water', name: 'Wasser', isActive: true },
          ],
          pagination: { pageNumber: 1, pageSize: 200, totalCount: 2, totalPages: 1 },
        }),
      });
      return;
    }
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
        favoriteProductIds: body.favoriteProductIds ?? [],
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
  const favorites = page.getByRole('combobox', { name: 'Favoriten' });
  await favorites.scrollIntoViewIfNeeded();
  await favorites.click();
  await favorites.fill('Cola');
  await page.keyboard.press('Enter');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]?.favoriteProductIds).toEqual(['cola']);

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.locator('.ant-select-selection-item')).toHaveText('Cola');
});
