import { type Locator, type Page, expect, test } from '@playwright/test';

import { expectAuthenticatedShell, loginAsAdmin, preparePage } from './helpers/auth';

/**
 * Select mandant when the picker is shown (Super Admin, unscoped).
 * Skip when tenant is fixed (Manager ambient tenant / scoped tenant filter).
 */
async function selectRequiredMandant(dialog: Locator, page: Page) {
  const tenant = dialog.getByRole('combobox', { name: /Mandant/i });
  if (!(await tenant.isVisible().catch(() => false))) {
    return;
  }
  await tenant.click();
  const option = page
    .locator('.ant-select-dropdown:not(.ant-select-dropdown-hidden)')
    .getByText(/Dev Tenant/i)
    .first();
  await expect(option).toBeVisible({ timeout: 10_000 });
  await option.click();
  await expect(tenant).toContainText(/Dev Tenant/i);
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

    await expect(dialog.getByRole('button', { name: 'Benutzer erstellen' })).toBeEnabled();
    await dialog.getByRole('button', { name: 'Benutzer erstellen' }).click();
    await expectGeneratedCredentials(page);
  });

  test('quick create: switches tab and generates user', async ({ page }) => {
    await page.getByRole('button', { name: 'Benutzer anlegen' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible();

    await dialog.getByRole('tab', { name: /Schnell anlegen|Quick/i }).click();
    await selectRequiredMandant(dialog, page);
    await expect(dialog.getByRole('button', { name: /generieren|Generate/i })).toBeEnabled();
    await dialog.getByRole('button', { name: /generieren|Generate/i }).click();

    await expectGeneratedCredentials(page);
  });
});
