import { expect, test } from '@playwright/test';

import { expectAuthenticatedShell, loginAsAdmin, preparePage } from './helpers/auth';
import { E2E_TENANT_ADMIN_LOGIN } from './helpers/apiMocks';

function reportBody(name: string) {
  return {
    fromUtc: '2026-05-01T00:00:00.000Z',
    toUtc: '2026-06-01T00:00:00.000Z',
    groupBy: 'product',
    rows: [{ name, quantity: 10, gross: 75, net: 62.5, vat: 12.5, vatRate: 20 }],
    totals: { receiptCount: 1, quantity: 10, gross: 75, net: 62.5, vat: 12.5 },
  };
}

test('tenant admin filters detailed sales by date range', async ({ page }) => {
  await preparePage(page);

  let calls = 0;
  await page.route('**/api/admin/reports/sales-detailed**', async (route) => {
    const url = new URL(route.request().url());
    if (url.pathname.endsWith('/export')) {
      await route.fulfill({ status: 200, contentType: 'text/csv', body: 'Datum;Produkt\n' });
      return;
    }
    calls += 1;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(reportBody(calls === 1 ? 'Kaffee' : 'Baguette')),
    });
  });

  await loginAsAdmin(page, { loginIdentifier: E2E_TENANT_ADMIN_LOGIN });
  await expectAuthenticatedShell(page);
  await page.goto('/reporting/sales-detailed', { waitUntil: 'domcontentloaded' });

  await expect(page.getByRole('heading', { name: 'Detaillierter Umsatz' })).toBeVisible();
  await expect(page.getByTestId('sales-detailed-table').getByText('Kaffee')).toBeVisible();

  const inputs = page.getByTestId('sales-detailed-range').locator('input');
  await inputs.nth(0).click();
  await inputs.nth(0).fill('01.06.2026');
  await inputs.nth(0).press('Tab');
  await inputs.nth(1).fill('15.06.2026');
  await inputs.nth(1).press('Enter');

  await expect(page.getByTestId('sales-detailed-table').getByText('Baguette')).toBeVisible();
  await expect(page.getByTestId('sales-detailed-table').getByText('Kaffee')).toHaveCount(0);
  await expect(page.getByText('Gesamt')).toBeVisible();
});
