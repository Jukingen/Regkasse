import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin reorders categories for the register', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = {
    storno: true,
    voucher: true,
    cartPosition: 'left',
    hiddenCategories: [] as string[],
    quickCashButtons: [10, 20, 50],
    categoryOrder: [] as string[],
  };
  const puts: Array<typeof config> = [];

  await page.route('**/*', async (route) => {
    const url = route.request().url();
    if (url.includes('/api/admin/categories') && route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          { id: 'id-drinks', key: 'drinks', name: 'Getränke', isActive: true, sortOrder: 1 },
          { id: 'id-food', key: 'food', name: 'Speisen', isActive: true, sortOrder: 2 },
        ]),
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
        categoryOrder: body.categoryOrder ?? [],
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
  const order = page.getByTestId('pos-layout-category-order');
  await expect(order.locator('li').first()).toContainText('Getränke');

  await page.getByRole('button', { name: 'Speisen nach oben' }).click();
  await expect(order.locator('li').first()).toContainText('Speisen');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]?.categoryOrder).toEqual(['food', 'drinks']);

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.getByTestId('pos-layout-category-order').locator('li').first()).toContainText('Speisen');
});
