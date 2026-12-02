import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { IssuedLicenseListItemDto } from '@/api/manual/adminLicense';
import type { LicenseSaleResponse } from '@/api/generated/model';
import {
  mapIssuedLicenseToUnifiedRow,
  mapLicenseSaleToUnifiedRow,
  mergeUnifiedLicenseRows,
  parseUnifiedLicenseSlug,
  isLicenseSlugMismatch,
  resolveLicenseUnlockTarget,
  resolveUnifiedLicenseRowStatus,
} from '@/features/license/utils/unifiedLicenseRows';

function issued(overrides: Partial<IssuedLicenseListItemDto> = {}): IssuedLicenseListItemDto {
  return {
    id: 'iss-1',
    licenseKey: 'REGK-20990101-system-ABCDEF12',
    customerName: 'Acme GmbH',
    expiryAtUtc: '2099-01-01T23:59:59Z',
    requireFingerprint: false,
    machineHashHex: null,
    issuedAtUtc: '2026-01-01T00:00:00Z',
    issuedByUserId: null,
    isRevoked: false,
    revokedAtUtc: null,
    revocationReason: null,
    isCancelled: false,
    ...overrides,
  };
}

function sale(overrides: Partial<LicenseSaleResponse> = {}): LicenseSaleResponse {
  return {
    id: 'sale-1',
    // Far-future expiry so mapLicenseSaleToUnifiedRow stays "active" regardless of wall-clock CI date.
    licenseKey: 'REGK-20990101-cafe-A7F3K2D9',
    tenantName: 'Cafe Linz',
    tenantSlug: 'cafe',
    validUntilUtc: '2099-01-01T00:00:00Z',
    status: 'active',
    ...overrides,
  };
}

// mapLicenseSaleToUnifiedRow reads the real clock (it has no nowMs parameter), and the status flips
// to expiringSoon once a sale is within 30 days of its valid-until date. Pin "now" so the fixture
// stays active no matter which day the suite runs.
const FIXED_NOW = new Date('2026-08-17T00:00:00.000Z');

describe('unifiedLicenseRows', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(FIXED_NOW);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('parses unified REGK slugs', () => {
    expect(parseUnifiedLicenseSlug('REGK-20990101-system-ABCDEF12')).toBe('system');
    expect(parseUnifiedLicenseSlug('REGK-20270101-cafe-A7F3K2D9')).toBe('cafe');
    expect(parseUnifiedLicenseSlug('not-a-key')).toBeNull();
  });

  it('detects unlock target and slug mismatch', () => {
    expect(resolveLicenseUnlockTarget('REGK-20260819-system-ISNAQ8MG')).toBe('system');
    expect(resolveLicenseUnlockTarget('REGK-20260819-dev-ABCD1234')).toBe('tenant');
    expect(resolveLicenseUnlockTarget('legacy')).toBe('unknown');
    expect(isLicenseSlugMismatch('REGK-20260819-system-ISNAQ8MG', 'dev')).toBe(false);
    expect(isLicenseSlugMismatch('REGK-20260819-cafe-ABCD1234', 'dev')).toBe(true);
    expect(isLicenseSlugMismatch('REGK-20260819-dev-ABCD1234', 'dev')).toBe(false);
    expect(isLicenseSlugMismatch('REGK-20260819-cafe-ABCD1234', null)).toBe(false);
  });

  it('maps issued licenses as system', () => {
    expect(mapIssuedLicenseToUnifiedRow(issued({ isRevoked: true }))).toMatchObject({
      kind: 'system',
      status: 'locked',
      slug: 'system',
      displayName: 'Acme GmbH',
    });
  });

  it('maps tenant sales and drops rows without a key', () => {
    expect(mapLicenseSaleToUnifiedRow(sale())).toMatchObject({
      kind: 'tenant',
      displayName: 'Cafe Linz',
      slug: 'cafe',
      tenantSlug: 'cafe',
      status: 'active',
    });
    expect(mapLicenseSaleToUnifiedRow(sale({ licenseKey: null }))).toBeNull();
  });

  it('classifies grace vs expired from valid-until', () => {
    const now = Date.parse('2026-08-17T00:00:00Z');
    expect(
      resolveUnifiedLicenseRowStatus({
        validUntilUtc: '2026-08-14T00:00:00Z',
        nowMs: now,
      })
    ).toBe('grace');
    expect(
      resolveUnifiedLicenseRowStatus({
        validUntilUtc: '2026-07-01T00:00:00Z',
        nowMs: now,
      })
    ).toBe('expired');
  });

  it('classifies expiring soon, locked (cancelled), and active', () => {
    const now = Date.parse('2026-08-17T00:00:00Z');
    expect(
      resolveUnifiedLicenseRowStatus({
        validUntilUtc: '2026-09-01T00:00:00Z',
        nowMs: now,
      })
    ).toBe('expiringSoon');
    expect(
      resolveUnifiedLicenseRowStatus({
        validUntilUtc: '2027-01-01T00:00:00Z',
        nowMs: now,
      })
    ).toBe('active');
    expect(
      resolveUnifiedLicenseRowStatus({
        validUntilUtc: '2027-01-01T00:00:00Z',
        saleStatus: 'cancelled',
        nowMs: now,
      })
    ).toBe('locked');
  });

  it('merges, dedupes by key, filters by kind, and searches', () => {
    const rows = mergeUnifiedLicenseRows({
      issued: [issued()],
      sales: [sale()],
      kindFilter: 'tenant',
      search: 'cafe',
    });
    expect(rows).toHaveLength(1);
    expect(rows[0]?.kind).toBe('tenant');
  });

  it('shows system and tenant licenses together for the management hub', () => {
    const rows = mergeUnifiedLicenseRows({
      issued: [
        issued({
          id: 'iss-system',
          licenseKey: 'REGK-20261231-system-C8YEM41L',
          customerName: 'Server',
          expiryAtUtc: '2026-12-31T23:59:59Z',
        }),
      ],
      sales: [
        sale({
          id: 'sale-dev',
          licenseKey: 'REGK-20261231-dev-A4WCG52H',
          tenantName: 'Dev Mandant',
          tenantSlug: 'dev',
          validUntilUtc: '2026-12-31T23:59:59Z',
        }),
      ],
      kindFilter: 'all',
    });

    expect(rows.map((row) => row.kind).sort()).toEqual(['system', 'tenant']);
    expect(rows.some((row) => row.licenseKey === 'REGK-20261231-system-C8YEM41L')).toBe(true);
    expect(rows.some((row) => row.licenseKey === 'REGK-20261231-dev-A4WCG52H' && row.slug === 'dev')).toBe(
      true
    );
  });
});
