import { describe, expect, it } from '@jest/globals';
import fs from 'node:fs';
import path from 'node:path';

const FRONTEND_ROOT = path.join(__dirname, '..');

const AUDITED_FILES = [
  'app/(screens)/kitchen-display.tsx',
  'app/(tabs)/kitchen-display.tsx',
  'components/PaymentModal.tsx',
  'components/ReceiptList.tsx',
  'app/(tabs)/settings.tsx',
  'app/(screens)/offline-queue.tsx',
  'components/OfflineQueuePanel.tsx',
  'components/OfflineQueueLimitBar.tsx',
  'app/(screens)/reports.tsx',
  'app/(screens)/SplitScreen.tsx',
  'app/(screens)/PaymentHistoryScreen.tsx',
  'app/(tabs)/cash-register.tsx',
  'components/CashRegisterHeader.tsx',
  'components/ProductList.tsx',
  'components/CartDisplay.tsx',
  'components/CartSummary.tsx',
  'components/TableSelector.tsx',
  'app/(screens)/taskmaster.tsx',
  'components/TaskMasterDashboard.tsx',
  'app/(screens)/simple-todo.tsx',
  'components/SimpleTodo.tsx',
  'app/(screens)/task-suggestions.tsx',
  'components/TaskSuggestionsDemo.tsx',
  'components/TurkishTaskDemo.tsx',
  'components/LanguageSwitcher.tsx',
  'app/order-tracker.tsx',
  'app/customer/dashboard.tsx',
  'app/customer/index.tsx',
  'components/customerApp/TenantApp.tsx',
  'components/customerApp/TenantSelector.tsx',
  'app/(screens)/admin-menu.tsx',
  'app/(tabs)/admin-menu.tsx',
] as const;

const HEX = /#[0-9a-fA-F]{3,8}\b/;

function readSource(relativePath: string): string {
  return fs.readFileSync(path.join(FRONTEND_ROOT, relativePath), 'utf8');
}

describe('POS theme consistency contract', () => {
  it('does not keep the removed Colors.ts palette', () => {
    expect(fs.existsSync(path.join(FRONTEND_ROOT, 'constants/Colors.ts'))).toBe(false);
  });

  it.each(AUDITED_FILES.filter((relativePath) => relativePath !== 'app/(tabs)/cash-register.tsx'))(
    'keeps %s free of hardcoded hex colors',
    (relativePath) => {
      const source = readSource(relativePath);
      expect(source).not.toMatch(HEX);
      expect(source).not.toMatch(/constants\/Colors/);
    }
  );

  it.each([
    'app/(screens)/kitchen-display.tsx',
    'components/PaymentModal.tsx',
    'components/ReceiptList.tsx',
    'app/(tabs)/settings.tsx',
    'app/(screens)/offline-queue.tsx',
    'app/(screens)/reports.tsx',
    'app/(screens)/SplitScreen.tsx',
    'app/(screens)/PaymentHistoryScreen.tsx',
    'app/(tabs)/cash-register.tsx',
    'components/CashRegisterHeader.tsx',
    'components/ProductList.tsx',
    'components/CartDisplay.tsx',
    'components/CartSummary.tsx',
    'components/TableSelector.tsx',
    'app/(screens)/taskmaster.tsx',
    'components/TaskMasterDashboard.tsx',
    'app/(screens)/simple-todo.tsx',
    'components/SimpleTodo.tsx',
    'app/(screens)/task-suggestions.tsx',
    'components/TaskSuggestionsDemo.tsx',
    'components/TurkishTaskDemo.tsx',
    'components/LanguageSwitcher.tsx',
    'app/order-tracker.tsx',
    'app/customer/dashboard.tsx',
    'app/customer/index.tsx',
    'components/customerApp/TenantApp.tsx',
    'components/customerApp/TenantSelector.tsx',
    'app/(screens)/admin-menu.tsx',
  ] as const)('lets %s read SoftTheme through useSoftTheme', (relativePath) => {
    expect(readSource(relativePath)).toContain('useSoftTheme');
  });

  it.each(['components/ProductGridCard.tsx', 'components/ProductRow.tsx'] as const)(
    'gives %s an accessible add-to-cart name',
    (relativePath) => {
      const source = readSource(relativePath);
      expect(source).toContain('accessibilityRole="button"');
      expect(source).toContain("t('checkout:addToCart')");
    }
  );
});
