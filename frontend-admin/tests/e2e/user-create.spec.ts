import { type Locator, type Page, expect, test } from '@playwright/test';

import { expectAuthenticatedShell, loginAsAdmin, preparePage } from './helpers/auth';

/**
 * Select mandant when the picker is shown (Super Admin, unscoped).
 * Skip when tenant is fixed (Manager ambient tenant / scoped tenant filter).
 *
 * Do not match form-items via /Mandant/ — that also hits Rolle "Mandanten-Admin".
 * Ant Design puts role=combobox on the empty search input; assert `.ant-select-selection-item`.
 */
async function selectRequiredMandant(dialog: Locator, page: Page) {
  const combobox = dialog.getByRole('combobox', { name: /^\*? ?Mandant$/i });
  const visible = await combobox
    .waitFor({ state: 'visible', timeout: 3_000 })
    .then(() => true)
    .catch(() => false);
  if (!visible) {
    return;
  }

  const selectRoot = dialog.locator('.ant-select').filter({ has: combobox });
  const selected = selectRoot.locator('.ant-select-selection-item');
  // Sole-tenant auto-select may already have filled the field.
  if (await selected.isVisible().catch(() => false)) {
    const text = (await selected.textContent()) ?? '';
    if (/Dev Tenant/i.test(text)) {
      return;
    }
  }

  await selectRoot.click();
  const listId = await combobox.getAttribute('aria-controls');
  const dropdown = listId
    ? page.locator('.ant-select-dropdown').filter({ has: page.locator(`[id="${listId}"]`) })
    : page.locator('.ant-select-dropdown:visible').last();
  await expect(dropdown).toBeVisible({ timeout: 10_000 });
  await dropdown
    .locator('.ant-select-item-option')
    .filter({ hasText: /Dev Tenant/i })
    .first()
    .click();
  await expect(selected).toContainText(/Dev Tenant/i, { timeout: 10_000 });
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
