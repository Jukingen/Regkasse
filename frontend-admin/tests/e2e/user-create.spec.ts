import { type Locator, type Page, expect, test } from '@playwright/test';

import { expectAuthenticatedShell, loginAsAdmin, preparePage } from './helpers/auth';

/**
 * Select mandant when the picker is shown (Super Admin, unscoped).
 * Skip when tenant is fixed (Manager ambient tenant / scoped tenant filter).
 *
 * Ant Design Select exposes role=combobox on the inner search input (empty value),
 * so assert selection via `.ant-select-selection-item`, not the combobox text.
 */
async function selectRequiredMandant(dialog: Locator, page: Page) {
  const selectRoot = dialog
    .locator('.ant-form-item')
    .filter({ hasText: /Mandant/ })
    .locator('.ant-select:visible')
    .first();

  const visible = await selectRoot
    .waitFor({ state: 'visible', timeout: 3_000 })
    .then(() => true)
    .catch(() => false);
  if (!visible) {
    return;
  }

  await selectRoot.click();
  const dropdown = page.locator('.ant-select-dropdown:visible').last();
  await expect(dropdown).toBeVisible({ timeout: 10_000 });
  await dropdown
    .locator('.ant-select-item-option')
    .filter({ hasText: /Dev Tenant/i })
    .first()
    .click();
  await expect(selectRoot.locator('.ant-select-selection-item')).toContainText(/Dev Tenant/i, {
    timeout: 10_000,
  });
}

async function expectGeneratedCredentials(page: Page) {
  const success = page.getByRole('dialog').filter({
    hasText: /Benutzer erfolgreich erstellt|Benutzer wurde generiert/,
  });
  await expect(success).toBeVisible({ timeout: 15_000 });
  await expect(success.getByText(/Passwort/i).first()).toBeVisible();
}

test.describe('User creation', () => {
  test.beforeEach(async ({ page }) => {
    await preparePage(page);
    await loginAsAdmin(page);
    await expectAuthenticatedShell(page);
    await page.goto('/admin/users');
    await expect(page.getByTestId('unified-admin-users-view')).toBeVisible({ timeout: 20_000 });
  });

  test('manual create: opens modal and submits normal form', async ({ page }) => {
    await page.getByRole('button', { name: 'Benutzer anlegen' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();
    await expect(dialog.getByText('Neuen Benutzer anlegen')).toBeVisible();

    await selectRequiredMandant(dialog, page);
    await dialog.getByLabel('E-Mail').fill(`manual-${Date.now()}@example.com`);
    await dialog.getByLabel('Vorname').fill('E2E');
    await dialog.getByLabel('Nachname').fill('User');

    const submit = dialog.getByRole('button', { name: 'Benutzer erstellen' });
    await expect(submit).toBeEnabled({ timeout: 5_000 });
    await submit.click();
    await expectGeneratedCredentials(page);
  });

  test('quick create: switches tab and generates user', async ({ page }) => {
    await page.getByRole('button', { name: 'Benutzer anlegen' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();

    await dialog.getByRole('tab', { name: /Schnell anlegen|Quick/i }).click();
    await selectRequiredMandant(dialog, page);

    const generate = dialog.getByRole('button', { name: /generieren|Generate/i });
    await expect(generate).toBeEnabled({ timeout: 5_000 });
    await generate.click();

    await expectGeneratedCredentials(page);
  });
});
