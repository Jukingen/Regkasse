import { expect, test } from '@playwright/test';

import { expectAuthenticatedShell, injectAdminSession, preparePage } from './helpers/auth';

const REGISTER_ID = '11111111-1111-4111-8111-111111111111';
const EPISODE_ID = '22222222-2222-4222-8222-222222222222';

test('shows the Sammelbeleg section and creates the signed collective receipt', async ({ page }) => {
  let posted = false;

  await preparePage(page);
  await page.route('**/api/rksv/special-receipts/sammelbeleg**', async (route) => {
    if (route.request().method() === 'GET') {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          {
            episodeId: EPISODE_ID,
            cashRegisterId: REGISTER_ID,
            beginnUtc: '2026-12-06T10:00:00Z',
            isActiveOutage: false,
            outageReceiptCount: 3,
            grossTotal: 30,
            taxTotal: 6,
            sammelbelegPaymentId: null,
            sammelbelegReceiptNumber: null,
            canCreate: true,
          },
        ]),
      });
      return;
    }

    posted = true;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({
        created: true,
        episodeId: EPISODE_ID,
        cashRegisterId: REGISTER_ID,
        paymentId: '33333333-3333-4333-8333-333333333333',
        receiptNumber: 'AT-KASSE-01-SAMMEL-1',
        grossTotal: 30,
        taxTotal: 6,
        outageReceiptCount: 3,
      }),
    });
  });

  await injectAdminSession(page);
  await page.goto(`/rksv/sonderbelege?registerId=${REGISTER_ID}`, { waitUntil: 'domcontentloaded' });
  await expectAuthenticatedShell(page);

  const section = page.getByTestId('sammelbeleg-section');
  await expect(section).toBeVisible();
  await expect(section.getByTestId('sammelbeleg-count')).toHaveText('3');
  await expect(section.getByTestId('sammelbeleg-gross')).toContainText('30');
  await section.getByTestId('sammelbeleg-create').click();
  await expect.poll(() => posted).toBe(true);
});
