import '@testing-library/jest-dom';
import { render, screen } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import CustomerList from '@/features/customers/components/CustomerList';
import { I18nProvider } from '@/i18n';

const authState = vi.hoisted(() => ({
  role: 'SuperAdmin' as string,
}));

vi.mock('@/features/auth/hooks/useAuth', () => ({
  useAuth: () => ({
    user: { role: authState.role, permissions: ['customer.view'] },
  }),
}));

vi.mock('@/hooks/usePermissions', () => ({
  usePermissions: () => ({
    hasPermission: () => true,
  }),
}));

const sampleCustomer = {
  id: 'cust-1',
  name: 'Lena Mobil',
  tenantId: 'tenant-1',
  tenantName: 'Cafe Central',
  tenantSlug: 'cafe-central',
  email: 'lena@example.test',
  createdAt: '2026-01-01T00:00:00Z',
};

describe('CustomerList tenant column', () => {
  beforeEach(() => {
    authState.role = 'SuperAdmin';
  });

  it('renders the Tenant column for SuperAdmin', () => {
    render(
      <I18nProvider>
        <CustomerList
          loading={false}
          onEdit={() => undefined}
          onDelete={() => undefined}
          data={[sampleCustomer]}
        />
      </I18nProvider>
    );

    expect(screen.getByText('Mandant')).toBeInTheDocument();
    expect(screen.getByText('Cafe Central (cafe-central)')).toBeInTheDocument();
  });

  it('hides the Tenant column for Manager', () => {
    authState.role = 'Manager';

    render(
      <I18nProvider>
        <CustomerList
          loading={false}
          onEdit={() => undefined}
          onDelete={() => undefined}
          data={[sampleCustomer]}
        />
      </I18nProvider>
    );

    expect(screen.queryByText('Mandant')).not.toBeInTheDocument();
    expect(screen.queryByText('Cafe Central (cafe-central)')).not.toBeInTheDocument();
    expect(screen.queryByText('Cafe Central')).not.toBeInTheDocument();
  });
});
