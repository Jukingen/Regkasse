import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin hides a category and saves quick cash amounts', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = {
    storno: true,
    voucher: true,
    cartPosition: 'left',
    hiddenCategories: [] as string[],
    quickCashButtons: [10, 20, 50],
  };
  const puts: Array<typeof config> = [];

  await page.route('**/*', async (route) => {
    const url = route.request().url();
    if (url.includes('/api/admin/categories') && route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          { id: 'drinks', name: 'Getränke', isActive: true },
          { id: 'food', name: 'Speisen', isActive: true },
          { id: 'old', name: 'Archiv', isActive: false },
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
        hiddenCategories: body.hiddenCategories ?? [],
        quickCashButtons: body.quickCashButtons ?? config.quickCashButtons,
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
  const quickCash = page.getByTestId('pos-layout-quick-cash');
  await expect(quickCash).toHaveValue('10, 20, 50');

  const categories = page.getByRole('combobox', { name: 'Ausgeblendete Kategorien' });
  await categories.scrollIntoViewIfNeeded();
  await categories.click();
  await categories.fill('Getränke');
  await page.keyboard.press('Enter');
  await quickCash.fill('5, 10, 20');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]?.hiddenCategories).toEqual(['drinks']);
  expect(puts[0]?.quickCashButtons).toEqual([5, 10, 20]);

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.getByTestId('pos-layout-quick-cash')).toHaveValue('5, 10, 20');
  await expect(page.locator('.ant-select-selection-item')).toHaveText('Getränke');
});
