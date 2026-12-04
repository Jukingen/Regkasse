import { expect, test } from '@playwright/test';

import { injectAdminSession, preparePage } from './helpers/auth';

test('tenant admin saves storno, voucher, and cart side', async ({ page }) => {
  test.setTimeout(90_000);
  await preparePage(page);

  let config = { storno: true, voucher: true, cartPosition: 'left' };
  const puts: Array<{ storno?: boolean; voucher?: boolean; cartPosition?: string }> = [];

  await page.route('**/*', async (route) => {
    const url = route.request().url();
    if (!url.includes('/api/admin/pos-ui')) {
      await route.fallback();
      return;
    }
    if (route.request().method() === 'PUT') {
      const body = route.request().postDataJSON() as {
        storno?: boolean;
        voucher?: boolean;
        cartPosition?: string;
      };
      puts.push(body);
      config = {
        storno: body.storno ?? config.storno,
        voucher: body.voucher ?? config.voucher,
        cartPosition: body.cartPosition === 'right' ? 'right' : 'left',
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
  await expect(page.getByText('Blendet Storno und Teilrückerstattung an der Kasse aus.')).toBeVisible();
  await expect(page.getByRole('region', { name: 'Vorschau' })).toBeVisible();
  await expect(page.getByTestId('pos-layout-preview')).toHaveAttribute('data-cart', 'left');
  await expect(page.getByRole('switch', { name: 'Storno' })).toBeChecked();
  await expect(page.getByRole('switch', { name: 'Gutschein' })).toBeChecked();

  const stornoSwitch = page.getByRole('switch', { name: 'Storno' });
  await stornoSwitch.focus();
  await page.keyboard.press('Space');
  await expect(stornoSwitch).not.toBeChecked();
  await page.keyboard.press('Space');
  await expect(stornoSwitch).toBeChecked();

  await stornoSwitch.click();
  await page.getByRole('switch', { name: 'Gutschein' }).click();
  await expect(page.getByTestId('pos-layout-preview-storno')).toHaveText('Storno ausgeblendet');
  await expect(page.getByTestId('pos-layout-preview-voucher')).toHaveText('Gutschein ausgeblendet');
  // Ant Design hides the native radio input; the visible control is the label.
  await page.locator('label.ant-radio-button-wrapper', { hasText: 'Rechts' }).click();
  await expect(page.getByTestId('pos-layout-preview')).toHaveAttribute('data-cart', 'right');
  await page.getByRole('button', { name: 'Speichern' }).click();

  await expect.poll(() => puts.length).toBe(1);
  expect(puts[0]).toMatchObject({ storno: false, voucher: false, cartPosition: 'right' });

  await page.reload({ waitUntil: 'domcontentloaded' });
  await expect(page.getByRole('switch', { name: 'Storno' })).not.toBeChecked();
  await expect(page.getByRole('switch', { name: 'Gutschein' })).not.toBeChecked();
  await expect(page.getByTestId('pos-layout-preview')).toHaveAttribute('data-cart', 'right');
});
