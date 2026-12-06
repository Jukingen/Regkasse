import { expect, test } from '@playwright/test';

import {
  authHeaders,
  cashSaleBody,
  createPayment,
  loginApi,
  openSaleSession,
  paymentIdOf,
  readApi,
  SUPERADMIN_PASSWORD,
  SUPERADMIN_USER,
  API,
} from '../../e2e/helpers/paymentApi';

const OUTAGE_NOTICE = 'Sicherheitseinrichtung ausgefallen';

test.describe('RKSV outage receipt', () => {
  test.describe.configure({ timeout: 180_000 });

  test('stores an unsigned fiscal receipt while an Ausfall episode is active', async ({ request }) => {
    const session = await openSaleSession(request);
    const adminToken = await loginApi(request, SUPERADMIN_USER, 'admin', session.tenant, SUPERADMIN_PASSWORD);
    const adminHeaders = authHeaders(adminToken, session.tenant);
    const cashierHeaders = authHeaders(session.token, session.tenant);

    const opened = await readApi(
      await request.post(`${API}/api/admin/tse/ausfall/trigger`, {
        headers: adminHeaders,
        data: {
          episodeType: 'Kasse',
          operationKind: 'Ausfall',
          begruendung: 'NETZWERK_AUSFALL',
          cashRegisterId: session.registerId,
          kassenId: session.registerId,
          enqueueImmediately: false,
        },
      })
    );
    expect(opened.status, opened.text).toBe(200);
    const episode = (opened.json?.episode ?? opened.json?.Episode) as Record<string, unknown> | undefined;
    const episodeId = String(episode?.id ?? episode?.Id ?? '');
    expect(episodeId, opened.text).not.toBe('');

    try {
      const paid = await createPayment(
        request,
        cashierHeaders,
        cashSaleBody(session, 81, `e2e-outage-${Date.now()}`)
      );
      expect(paid.status, paid.text).toBe(201);
      expect(String(paid.json?.diagnosticCode ?? paid.json?.DiagnosticCode ?? ''), paid.text).toBe(
        'OUTAGE_RECEIPT'
      );
      const paymentId = paymentIdOf(paid.json);
      expect(paymentId, paid.text).toBeTruthy();

      const receipt = await readApi(
        await request.get(`${API}/api/pos/payment/${paymentId}/receipt`, { headers: cashierHeaders })
      );
      expect(receipt.status, receipt.text).toBe(200);
      const body = receipt.json ?? {};
      const nested = (body.data ?? body.Data ?? body) as Record<string, unknown>;
      const flag = nested.isOutageReceipt ?? nested.IsOutageReceipt;
      const notice = nested.outageNotice ?? nested.OutageNotice;
      expect(flag, receipt.text).toBe(true);
      expect(notice, receipt.text).toBe(OUTAGE_NOTICE);
      const signature = (nested.signature ?? nested.Signature) as Record<string, unknown> | undefined;
      const signatureValue = String(signature?.signatureValue ?? signature?.SignatureValue ?? '');
      const prev = String(signature?.prevSignatureValue ?? signature?.PrevSignatureValue ?? '');
      expect(signatureValue, receipt.text).toBe('');
      expect(prev, receipt.text).toBe('');
    } finally {
      await request.post(`${API}/api/admin/tse/ausfall/trigger`, {
        headers: adminHeaders,
        data: {
          episodeType: 'Kasse',
          operationKind: 'Wiederinbetriebnahme',
          begruendung: 'NETZWERK_AUSFALL',
          cashRegisterId: session.registerId,
          kassenId: session.registerId,
          relatedAusfallEpisodeId: episodeId,
          enqueueImmediately: false,
        },
      });
    }
  });
});
