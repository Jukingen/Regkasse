import { expect, test } from '@playwright/test';

import { authHeaders, loginApi, openSaleSession, readApi, SUPERADMIN_PASSWORD, SUPERADMIN_USER, API } from '../../e2e/helpers/paymentApi';

test.describe('RKSV manual sale re-entry', () => {
  test.describe.configure({ timeout: 180_000 });

  test('signs one paper receipt without creating a Sammelbeleg', async ({ request }) => {
    const session = await openSaleSession(request);
    const paper = `PAPIER-${Date.now()}`;
    const created = await readApi(
      await request.post(`${API}/api/pos/manual-sale`, {
        headers: authHeaders(session.token, session.tenant),
        data: {
          cashRegisterId: session.registerId,
          paymentMethod: 'cash',
          manualReceiptNumber: paper,
          saleDate: '2026-03-02',
          notes: 'Nacherfassung',
          items: [{ productId: session.product.id, quantity: 1 }],
        },
      })
    );

    expect(created.status, created.text).toBe(200);
    const data = created.json?.data as Record<string, unknown> | undefined;
    expect(data?.signed).toBe(true);
    expect(data?.manualReceiptNumber).toBe(paper);
    const receiptNumber = String(data?.receiptNumber ?? '');
    expect(receiptNumber.length).toBeGreaterThan(0);
    expect(String(data?.rksvSpecialReceiptKind ?? '')).not.toBe('Sammelbeleg');

    const adminToken = await loginApi(request, SUPERADMIN_USER, 'admin', session.tenant, SUPERADMIN_PASSWORD);
    const listed = await readApi(
      await request.get(`${API}/api/Receipts/list?manualOnly=true&receiptNumber=${encodeURIComponent(receiptNumber)}`, {
        headers: authHeaders(adminToken, session.tenant),
      })
    );
    expect(listed.status, listed.text).toBe(200);
    const page = (listed.json ?? {}) as Record<string, unknown>;
    const items = Array.isArray(page.items) ? (page.items as Record<string, unknown>[]) : [];
    const row = items.find((item) => item.receiptNumber === receiptNumber);
    expect(row?.isManualReentry).toBe(true);
    expect(row?.manualReceiptNumber).toBe(paper);
    expect(String(row?.manualSaleDate ?? '')).toContain('2026-03-02');
    expect(row?.rksvSpecialReceiptKind ?? null).not.toBe('Sammelbeleg');
  });
});
