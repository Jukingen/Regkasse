import '@testing-library/jest-dom';
import { render, screen } from '@testing-library/react';
import React from 'react';
import { describe, expect, it, vi } from 'vitest';

import { TenantFiskalyCredentialBadge } from '@/features/super-admin/components/TenantFiskalyCredentialBadge';
import { I18nProvider } from '@/i18n';

vi.mock('next/link', () => ({
  default: ({ children, href }: { children: React.ReactNode; href: string }) => (
    <a href={href}>{children}</a>
  ),
}));

const tenantId = '11111111-1111-1111-1111-111111111111';

function renderBadge(
  props: Partial<React.ComponentProps<typeof TenantFiskalyCredentialBadge>> & {
    status?: string | null;
  }
) {
  return render(
    <I18nProvider>
      <TenantFiskalyCredentialBadge
        tenantId={tenantId}
        canOpenCredentialPage={false}
        {...props}
      />
    </I18nProvider>
  );
}

describe('TenantFiskalyCredentialBadge', () => {
  it('shows the missing label and onboarding link when credentials are missing and the page can be opened', () => {
    renderBadge({ status: 'missing', canOpenCredentialPage: true });

    expect(screen.getByText('Fiskaly-Zugangsdaten fehlen')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Zugangsdaten eintragen' })).toHaveAttribute(
      'href',
      `/admin/tenants/${tenantId}/onboarding`
    );
  });

  it('shows the missing label without a link when the credential page cannot be opened', () => {
    renderBadge({ status: 'missing', canOpenCredentialPage: false });

    expect(screen.getByText('Fiskaly-Zugangsdaten fehlen')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Zugangsdaten eintragen' })).not.toBeInTheDocument();
  });

  it('shows the present label when status is present and showPresent is true', () => {
    renderBadge({ status: 'present', showPresent: true });

    expect(screen.getByText('Fiskaly-Zugangsdaten vorhanden')).toBeInTheDocument();
  });

  it('renders nothing when status is present and showPresent is false', () => {
    const { container } = renderBadge({ status: 'present' });

    expect(container).toBeEmptyDOMElement();
    expect(screen.queryByText('Fiskaly-Zugangsdaten vorhanden')).not.toBeInTheDocument();
  });

  it('renders nothing when status is null', () => {
    const { container } = renderBadge({ status: null });

    expect(container).toBeEmptyDOMElement();
  });
});
