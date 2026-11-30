# BMF TEST end-to-end checklist (Startbeleg + Jahresbeleg)

> **Legal notice:** Operational guidance only. It is not legal advice and does not state that the system is RKSV, BMF, or FinanzOnline compliant. Binding rules come from the BMF and from Compliance. A passed run here is **evidence for the BMF TEST step** of the cutover, nothing more.

**Purpose:** Prove, with a live BMF **TEST** run, that a **Startbeleg** and a **Jahresbeleg** created in this system are accepted by the BMF `rkdb` **`belegpruefung`** webservice through the RKSV special-receipt outbox path, and record who confirmed it.

**Closes these open items:** [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) §3 and the "BMF TEST cutover complete" box in its §7, and the open E2E items in [`FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md`](FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md) §5.4.

**Last updated:** 2026-11-24

---

## 1. What this covers

| Cutover checklist §3 item | Where it is handled here |
|---------------------------|--------------------------|
| Webservice user (tid/benid/pin), **TEST** first | §4 P1, §4 P4 |
| Cash register + SCU registered in FinanzOnline; AES / Benutzerschlüssel correct | §4 P2 |
| `FinanzOnline:UseSimulation=false` for the target environment | §4 P4 |
| `RksvSubmission` **ClientKind=Real** | §4 P4 |
| Outbox mode follows the environment (no hardcoded TEST) | §5 A4 (row `Mode` = `TEST`) |
| Startbeleg + Jahresbeleg **belegpruefung** E2E, TEST first | §5 Part A and Part B |
| Sign-off (Ops + Compliance) | §8 |

**Not covered:** PROD (`art_uebermittlung=P`) is a separate gate. Monatsbeleg is "NotRequired" by product decision ([`MONATSBELEG_FINANZONLINE_DECISION.md`](MONATSBELEG_FINANZONLINE_DECISION.md)). Nullbeleg and Schlussbeleg have no automatic submission ([`RKSV_BMF_BELEGCHECK_WORKFLOW.md`](RKSV_BMF_BELEGCHECK_WORKFLOW.md) §2.1).

**Different path from the invoice pilot docs.** [`finanzonline-bmf-test-validation-runbook.md`](finanzonline-bmf-test-validation-runbook.md) and the `finanzonline-pilot-*` docs cover **invoice** (`RegistrierkassenSubmission`) submissions. Startbeleg and Jahresbeleg use `FinanzOnline:RksvSubmission` and the message types `RksvStartbelegSubmission` / `RksvJahresbelegSubmission`. The invoice-side "legacy reconciliation retry" does **not** update this path.

---

## 2. Safety rules (read first)

- [ ] Use a **dedicated TEST cash register** on a staging or test host. Never a production register.
- [ ] A Startbeleg is allowed **once per register** and a Jahresbeleg **once per register per year**; duplicates are rejected. A signed receipt joins the register's signature chain and cannot be undone. A failed run cannot be "re-done" on the same register for that receipt kind.
- [ ] Use the **TEST** webservice user only. Do not put PROD credentials on this host.
- [ ] Never write the PIN, session ids, tokens, or screenshots showing them into tickets, chat, or this file.
- [ ] `FinanzOnline:CutoverGuard` stays closed for the whole run: `AllowProdMode=false`, or no `ProdApprovalToken` configured. Nothing in this run may reach PROD.
- [ ] Run on a **Staging/test host** (`ASPNETCORE_ENVIRONMENT=Staging`). With `Production` the effective `EnableRealTestSubmission` is always false: `FinanzOnlineRegistrierkassenOptions.WithRuntime` forces it off and the FA runtime setting refuses to enable it. `docker-compose.prod.yml` hardcodes `Production`. Quick path: [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md).

---

## 3. Roles and access

| Role | Does | Needs |
|------|------|-------|
| **Ops** (executor) | Config, create receipts, collect evidence | Host/secret-store access; FA permission `rksv.startbeleg.create` and `rksv.jahresbeleg.create`; `finanzonline.view` (and `finanzonline.submit` for retry) |
| **Compliance** (reviewer) | Reviews evidence, signs off | Read access to FA receipt detail and the outbox screen |
| **Backend support** (on call) | Reads logs, assists on failures | Log access |

Permission keys come from `RolePermissionMatrix`; confirm the executing user actually holds them before starting. `mark-resolved` on an outbox row is Super Admin only (`system.critical`) and is **not** a way to pass this run.

---

## 4. Preconditions

| # | Check | Done |
|---|-------|------|
| **P1** | TEST webservice user issued by FinanzOnline: **tid** (Telematik-ID), **benid** (user id) and **pin**, stored in the secret store, not in git. Plus the **software manufacturer's UID** (`HerstellerId`), supplied by Compliance; it is not issued with the webservice user ([`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md) §2). | ☐ |
| **P2** | The TEST register and its SCU/certificate are **registered in FinanzOnline TEST**, with the correct AES key (Benutzerschlüssel). Register number and date noted. The signing certificate used by the app is the registered one. This repo does not automate the registration. | ☐ |
| **P3** | A dedicated TEST register exists in the app with **no Startbeleg yet** (FA `/rksv/sonderbelege` shows none) and a ready SCU. | ☐ |
| **P4** | Configuration applied (table below) and the API restarted. | ☐ |
| **P5** | Startup and health verified (steps below). | ☐ |

### P4 configuration

Use env nesting with `__` (see `backend/CONFIGURATION.md`). Secrets only via env or the secret store.

| Key | Required value for this run |
|-----|-----------------------------|
| `FinanzOnline:Mode` | **`Test`**. `Production` without cutover approval makes the submit fail with `RKS_MODE_RESOLVE_FAILED`. |
| `FinanzOnline:Session:UseSimulation` | `false` |
| `FinanzOnline:Session:BaseUrl` | Session endpoint, for example `https://finanzonline.bmf.gv.at/fonws/ws/session` (confirm against the BMF WSDL) |
| `FinanzOnline:Session:DefaultCredential:TelematikId` / `Username` / `Password` / `HerstellerId` | tid / benid / pin from FinanzOnline (secrets); `HerstellerId` is the software manufacturer's UID from Compliance |
| `FinanzOnline:Registrierkassen:UseSimulation` | `false` |
| `FinanzOnline:Registrierkassen:EnableRealTestSubmission` | **`true`** (default is `false`; without it the submit fails with `TEST_REAL_SUBMISSION_DISABLED`) |
| `FinanzOnline:Registrierkassen:BaseUrl` | rkdb endpoint, for example `https://finanzonline.bmf.gv.at/fonws/ws/rkdb`. TEST vs PROD is the `art_uebermittlung` flag (`T`/`P`), not a different URL ([`FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md`](FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md) §2; confirm against the WSDL). |
| `FinanzOnline:TransmissionQuery:UseSimulation` / `EnableRealTestQuery` | `false` / `true` |
| `FinanzOnline:RksvSubmission:ClientKind` / `Enabled` / `AllowOutboundNetworkCalls` | `Real` / `true` / `true` |
| `FinanzOnline:RksvSubmission:EndpointUrl` | absolute **HTTPS** URL, required and validated at startup, and its host appears in the submit log line. Keep it identical to `Registrierkassen:BaseUrl`; the SOAP call itself goes through the Registrierkassen transport. |
| `FinanzOnline:RksvSubmission:ParticipantCredentialsConfigurationKey` | non-empty reference name (it is a name, never a secret) |
| `FinanzOnline:RksvSubmission:TimeoutSeconds` | 1 to 600 (default 120) |
| `FinanzOnlineOutbox:Enabled` | `true`. If a Super Admin saved worker settings in FA, that snapshot overrides the file; check FA as well. |

Notes:

- The current `appsettings.Staging.example.json` sets `Mode=Test`, both real-TEST flags, and the `RksvSubmission` `EndpointUrl` and credentials key. A host whose `appsettings.Staging.json` was copied from an older example (`Mode=Production`, no flags) must be updated to match. The Docker image does not bake the Staging example; it is a template copied to the host.
- On Staging and Production, startup **fails closed** if `RksvSubmission` is incomplete, not Real, disabled, or has outbound calls off. A startup failure here means fix the config, not bypass it.

### P5 startup and health

- [ ] The API starts without an `RksvSubmission` validation error.
- [ ] The startup log line `FinanzOnline startup snapshot:` (logger `FinanzOnline.TransportStartup`) shows `Mode=` Test, `SessionUseSimulation=False`, `RegistrierkassenUseSimulation=False`, `TransmissionQueryUseSimulation=False`, `RegistrierkassenEnableRealTestSubmission=True`, `TransmissionQueryEnableRealTestQuery=True`, `OutboxEnabled=True`, and no PROD approval configured. The exact label for `Mode` is produced by `FinanzOnlineModeResolver.ToConfigEnvironmentLabel`; if it is not a TEST label, stop.
- [ ] `GET /health/finanzonline` reports the expected non-simulated state and `GET /health/ready` returns 200.

**Expected:** all three boxes ticked. If any fails, stop and fix before creating receipts.

---

## 5. Execution

Record every value in the evidence table (§7) as you go. FA shows friendly labels for outbox statuses ("Queued" = `Pending`, "Protocol success" = `ProtocolSuccess`); the admin API returns the raw names used below.

### Part A: Startbeleg

| Step | Action | Expected |
|------|--------|----------|
| **A1** | In FA open `/rksv/sonderbelege`, select the TEST register. Confirm no Startbeleg exists. | No Startbeleg listed. |
| **A2** | Create the Startbeleg in FA, or `POST /api/rksv/special-receipts/startbeleg` with `{ "cashRegisterId": "<guid>", "correlationId": "<optional, max 100>", "reason": "<max 450>" }` (permission `rksv.startbeleg.create`). | Success response with a receipt number. The receipt is a signed zero receipt. A second attempt is rejected as a duplicate. |
| **A3** | Open the receipt detail (FA `/receipts`, or from the Sonderbelege table). Note the receipt number and that the QR is present. | QR present. A FinanzOnline RKSV submission card is shown. |
| **A4** | Open FA `/rksv/finanz-online-outbox` (or `GET /api/admin/finanzonline-outbox`) and find the row with message type `RksvStartbelegSubmission` for this receipt. Wait one or two poll cycles. | Row goes `Pending` to `Processing` to **`ProtocolSuccess`**. `Mode` is **`TEST`**. No `LastErrorCode`. |
| **A5** | Re-open the receipt detail card. | Status **`Verified`**, verified-at time set, attempt count 1 or more, no last error. |
| **A6** | Check the API log. | A line `RKSV FinanzOnline belegpruefung submit receiptKind=Startbeleg mode=TEST endpointHost=finanzonline.bmf.gv.at …`, then the outbox "processed" line. No PIN, token, or full SOAP body. |
| **A7** | Read-only DB evidence (optional, below). | One row, `status = Verified`. |
| **A8** | Recommended cross-check: scan the printed QR with the **BMF Belegcheck** app ([`RKSV_BMF_BELEGCHECK_WORKFLOW.md`](RKSV_BMF_BELEGCHECK_WORKFLOW.md) §3) and record the result. | App reports the code as valid. |

**PASS (Part A):** A4 `ProtocolSuccess` with `Mode=TEST` **and** A5 `Verified`.

```sql
-- Read-only. Replace the register id.
SELECT kind, status, attempt_count, last_error_code, verified_at_utc, external_reference
FROM rksv_special_receipt_finanz_online_submissions
WHERE cash_register_id = '<guid>' AND kind IN ('Startbeleg', 'Jahresbeleg')
ORDER BY last_attempt_at_utc;
```

### Part B: Jahresbeleg

Run Part A first; it is the recommended order, not a code requirement.

| Step | Action | Expected |
|------|--------|----------|
| **B1** | In FA open `/rksv/jahresbeleg` (or `/rksv/sonderbelege`) for the same TEST register. Confirm no Jahresbeleg exists for the chosen year. | None listed for that year. |
| **B2** | Create the Jahresbeleg for the current or previous Vienna year, or `POST /api/rksv/special-receipts/jahresbeleg` with `{ "cashRegisterId": "<guid>", "year": <yyyy>, "reason": "<optional>", "earlyReason": "<optional>" }` (permission `rksv.jahresbeleg.create`). Other years are rejected. Creating it before year end is allowed; record the reason in `earlyReason`. | Success response with a receipt number. A second Jahresbeleg for the same register and year is rejected as a duplicate. |
| **B3** to **B8** | Repeat A3 to A8 with message type **`RksvJahresbelegSubmission`** and `kind = Jahresbeleg`. | Same results as Part A. |

**PASS (Part B):** the Jahresbeleg row reaches `ProtocolSuccess` with `Mode=TEST` **and** the receipt card shows `Verified`.

---

## 6. What counts, and what does not

| Result | Meaning |
|--------|---------|
| Outbox `ProtocolSuccess` + receipt card **`Verified`** + `Mode=TEST` | **PASS** |
| Receipt card `Submitted` (not `Verified`) | **Not a pass.** BMF answered but the result was not recorded as verified, for example a rejected status. Ask Backend support and Compliance. |
| `ManualVerificationRequired` | **Not a pass.** The submission was disabled or blocked (`RKS_SUBMISSION_DISABLED`, `RKS_OUTBOUND_DISABLED`). Fix the config. |
| External reference starting `FAKE-RKS-` | **Invalid.** The Fake client ran, so there is no BMF evidence. Fix `ClientKind`. |
| `POST /api/FinanzOnline/test-connection` or the FinanzOnline status view is green | Diagnostic only. Not proof of rkdb success. |
| Invoice-side `FinanzOnlineStatus`, or the legacy reconciliation retry | A different path; says nothing about Startbeleg or Jahresbeleg. |

### Known signals

| Code or signal | Likely cause | Action |
|----------------|--------------|--------|
| `RKS_MODE_RESOLVE_FAILED` | `FinanzOnline:Mode=Production` without cutover approval | Set `Mode=Test` |
| `TEST_REAL_SUBMISSION_DISABLED` | `EnableRealTestSubmission=false` | Set it to `true`, restart |
| `RKS_SUBMISSION_CONFIG_INCOMPLETE` | `EndpointUrl`, credentials key, or timeout missing or invalid | Complete `RksvSubmission` (startup should already have refused this) |
| `RKS_BELEG_INVALID` | The receipt QR could not be turned into a valid `belegpruefung` beleg | Capture the receipt number; escalate to Backend support |
| Session or credential errors | Wrong tid/benid/pin, wrong `BaseUrl`, user not enabled for the webservice | Fix credentials; test with the TEST user only |
| `TRANSIENT_NETWORK_FAILURE`, row `RetryableFailure` | Egress, TLS, allowlist, or BMF unavailable | Check network from the host; the worker retries with backoff |
| `PermanentFailure` or `DeadLetter` | Validation rejection or max attempts | Read the row's last error; fix the cause; then retry (below) |

**Retry:** `POST /api/admin/finanzonline-outbox/{id}/retry` (permission `finanzonline.submit`) resets a failed row to `Pending`. It does not change SOAP, claim, or backoff behavior. A row already `ProtocolSuccess` or `AwaitingProtocol` is refused. Details: [`finanzonline-bmf-test-validation-runbook.md`](finanzonline-bmf-test-validation-runbook.md) §5a.

---

## 7. Evidence to collect and rollback

Attach to the run record. Redact PIN, tokens, session ids, and full SOAP bodies.

| Evidence | Source |
|----------|--------|
| Redacted config list (keys and non-secret values from P4) | Host / FA |
| Build or commit id of the deployed API | Release record |
| Startbeleg and Jahresbeleg receipt numbers, register number, dates | FA receipt detail |
| Outbox row for each (status, `Mode`, attempt count, no error) | FA `/rksv/finanz-online-outbox` or admin API response |
| Receipt card showing `Verified` | FA screenshot (no credentials visible) |
| Log lines from A6 | API log excerpt |
| Optional: Belegcheck app result | App output per [`RKSV_BMF_BELEGCHECK_WORKFLOW.md`](RKSV_BMF_BELEGCHECK_WORKFLOW.md) §3.5 and §3.6 |
| Optional: SQL result from A7 | DB |

**Rollback / stop the run.** To stop BMF traffic without breaking startup:

- Set `FinanzOnlineOutbox:Enabled=false` (rows stay `Pending`) and check any FA worker-settings override, **and/or**
- Set `FinanzOnline:Registrierkassen:EnableRealTestSubmission=false`.

Do **not** set `RksvSubmission:Enabled=false` or `ClientKind=Fake` on Staging or Production: startup then fails closed by design.

---

## 8. Sign-off

Fill one block per run. Do not tick a box on someone else's behalf.

| Field | Value |
|-------|-------|
| Environment / host | |
| API build or commit id | |
| TEST register number | |
| TEST webservice user confirmed (name of user id only, no PIN) | ☐ |
| Register + SCU registered in FinanzOnline TEST (P2) | ☐ |

| Result | PASS | FAIL | Receipt number | Date |
|--------|------|------|----------------|------|
| Part A: Startbeleg `Verified` | ☐ | ☐ | | |
| Part B: Jahresbeleg `Verified` | ☐ | ☐ | | |

Open issues / deviations:

&nbsp;

| Role | Name | Date | Approval |
|------|------|------|----------|
| **Ops** (executed the run) | | | ☐ Steps done as written; evidence attached |
| **Compliance** (reviewed) | | | ☐ Evidence reviewed; TEST step accepted |

**Environment status:** ☐ BMF TEST E2E complete. Tick this here **and** in [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) §7 only after both rows above are PASS and both approvals are signed.
