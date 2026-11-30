# BMF TEST run: how to run it (Ops quick guide)

> **Legal notice:** Operational guidance only, not legal advice, and no statement of RKSV or BMF compliance. This is the short path. The authoritative step list, pass rules, error table, and sign-off block are in [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md). If the two ever differ, follow the checklist and tell Backend support.

**What you are doing:** create one **Startbeleg** and one **Jahresbeleg** on a dedicated TEST register on **Staging**, and confirm the BMF TEST `belegpruefung` accepts both.

**Last updated:** 2026-11-29

---

## 0. Read this first

- These receipts are signed fiscal acts. Startbeleg is **once per register**; Jahresbeleg is **once per register per year**. A mistake cannot be re-done on the same register. Use a **dedicated TEST register** (not a demo register other people use, not a production register).
- Use the **TEST** webservice user only. Never put PROD credentials on Staging.
- Never paste the PIN into a ticket, chat, or screenshot.

---

## 1. Who to contact for the TEST webservice user

The repository does **not** record a named person or team for this, so fill the table in **before** handing this guide to Ops.

| Need | Contact (fill in) | Channel (fill in) |
|------|-------------------|-------------------|
| FinanzOnline account admin for the company (creates the webservice access) | | |
| Compliance owner (decides TEST scope, supplies the manufacturer UID for `HerstellerId`, signs off) | | |
| Backend support on call during the run | | |

What to ask for: a webservice user for the Registrierkassen webservice with **tid** (Telematik-ID), **benid** (user id) and **pin**. These three come from the FinanzOnline account admin.

**`HerstellerId` is not part of that request.** It is the **software manufacturer's UID** (the code describes it as the "manufacturer / participant UID per session schema"). It is **supplied by Compliance**, who decide which legal entity is the manufacturer of this software; it is not issued with the webservice user. The SOAP session login fails with `SOAP_PARTICIPANT_IDS_NOT_CONFIGURED` without it. Confirm the exact field definition in the BMF Webservice PDF; this repository does not quote it. Details: [`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md) §2.

Whether BMF issues a separate user for TEST or the same user is used with the TEST flag (`art_uebermittlung=T`) is **not settled in this repo**; confirm it with the FinanzOnline account admin or BMF. Reference documents (WSDL, BMF Webservice PDF, Handbuch Registrierkassen) are linked in [`FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md`](FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md) §2.

Also needed before you start: the TEST register and its signing unit (SCU/certificate) are **registered in FinanzOnline TEST**, and the register number is noted.

---

## 2. Set ClientKind=Real, EnableRealTestSubmission=true, Mode=TEST

### Use a Staging host, not Production

With `ASPNETCORE_ENVIRONMENT=Production` the effective `EnableRealTestSubmission` is **always false**: the code forces it off, and the Super Admin runtime setting refuses to turn it on. `docker-compose.prod.yml` also hardcodes `Production`, and it does not wire these flags. So use the **Staging** deployment (`ASPNETCORE_ENVIRONMENT=Staging`; see [`DEPLOYMENT.md`](../DEPLOYMENT.md) "Staging cloud" and [`STAGING_SETUP.md`](STAGING_SETUP.md)).

### What to set

Set these as environment variables on the Staging API host (or the same keys in `appsettings.Staging.json`). Nested keys use `__`.

```text
ASPNETCORE_ENVIRONMENT=Staging

FinanzOnline__Mode=Test
FinanzOnline__Session__UseSimulation=false
FinanzOnline__Session__DefaultCredential__TelematikId=<tid>        # secret store
FinanzOnline__Session__DefaultCredential__Username=<benid>         # secret store
FinanzOnline__Session__DefaultCredential__Password=<pin>           # secret store
FinanzOnline__Session__DefaultCredential__HerstellerId=<uid>       # software manufacturer's UID, from Compliance

FinanzOnline__Registrierkassen__UseSimulation=false
FinanzOnline__Registrierkassen__EnableRealTestSubmission=true      # the "real TEST" switch
FinanzOnline__TransmissionQuery__UseSimulation=false
FinanzOnline__TransmissionQuery__EnableRealTestQuery=true

FinanzOnline__RksvSubmission__ClientKind=Real
FinanzOnline__RksvSubmission__Enabled=true
FinanzOnline__RksvSubmission__AllowOutboundNetworkCalls=true
FinanzOnline__RksvSubmission__EndpointUrl=https://finanzonline.bmf.gv.at/fonws/ws/rkdb
FinanzOnline__RksvSubmission__ParticipantCredentialsConfigurationKey=FinanzOnline:Participant
FinanzOnline__RksvSubmission__TimeoutSeconds=120

FinanzOnlineOutbox__Enabled=true
```

Why each of these is needed:

- The current `appsettings.Staging.example.json` already sets these TEST values. A Staging host whose `appsettings.Staging.json` was copied from an **older** example still has the old values, which fail like this:
  - `FinanzOnline:Mode` = `Production` makes the submit fail with `RKS_MODE_RESOLVE_FAILED`. Use `Test`.
  - No `EnableRealTestSubmission` or `EnableRealTestQuery` (both default to `false`) means TEST submissions fail with `TEST_REAL_SUBMISSION_DISABLED`.
  - No `RksvSubmission:EndpointUrl` or `ParticipantCredentialsConfigurationKey`: Staging is not Development, so the startup validator **refuses to start**. If the API will not boot, check these two first.
- Only the credentials are left empty in the example. Fill the `Session:DefaultCredential` values from the secret store.
- The base URLs for Session and rkdb are already in the example. Keep the rkdb URL identical in `Registrierkassen:BaseUrl` and `RksvSubmission:EndpointUrl`.
- A Super Admin may have saved worker settings in FA; that overrides the file value of `FinanzOnlineOutbox:Enabled`. Check FA as well. On non-Production hosts FA can also toggle the real-TEST flags, but prefer config so the run is reproducible.

### Restart and verify (do not skip)

1. Restart the API.
2. In the startup log, find the line `FinanzOnline startup snapshot:`. It must show `SessionUseSimulation=False`, `RegistrierkassenUseSimulation=False`, `TransmissionQueryUseSimulation=False`, `RegistrierkassenEnableRealTestSubmission=True`, `TransmissionQueryEnableRealTestQuery=True`, `OutboxEnabled=True`, and a TEST mode label.
3. `GET /health/ready` returns 200.

If any of these is wrong, stop and fix the config before creating a receipt.

---

## 3. Trigger the Startbeleg and the Jahresbeleg

You need a user with `rksv.startbeleg.create` and `rksv.jahresbeleg.create`.

**In FA (preferred):** open `/rksv/sonderbelege` for the TEST register and create the **Startbeleg**. For the Jahresbeleg use `/rksv/jahresbeleg` (or the same Sonderbelege page).

**Or via API** (Bearer token of that user; Staging takes the tenant from the token):

```bash
# Startbeleg: reason max 450 chars, correlationId optional (max 100)
curl -X POST https://api.staging.regkasse.at/api/rksv/special-receipts/startbeleg \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{ "cashRegisterId": "<register guid>", "reason": "BMF TEST E2E" }'

# Jahresbeleg: current or previous year; earlyReason only if issued before year end
curl -X POST https://api.staging.regkasse.at/api/rksv/special-receipts/jahresbeleg \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{ "cashRegisterId": "<register guid>", "year": 2026, "reason": "BMF TEST E2E" }'
```

Do the Startbeleg first, check it (section 4), then the Jahresbeleg. Write down both receipt numbers.

---

## 4. Check that the outbox reached ProtocolSuccess

For **each** receipt, wait one or two poll cycles after creating it, then:

1. FA `/rksv/finanz-online-outbox`: find the newest row of type `RksvStartbelegSubmission` (or `RksvJahresbelegSubmission`). FA shows "Queued", "Processing", then **"Protocol success"** (API value `ProtocolSuccess`). `Mode` must be **TEST** and there must be no error code.
2. Open the receipt detail in FA. The FinanzOnline RKSV submission card must show **`Verified`**.
3. Optional overview: `GET /api/admin/finanzonline-outbox/health` shows the last protocol success and recent error codes (permission `finanzonline.view`).
4. The API log has `RKSV FinanzOnline belegpruefung submit receiptKind=Startbeleg mode=TEST endpointHost=finanzonline.bmf.gv.at …`.

**It counts only if** the outbox row is `ProtocolSuccess` with `Mode=TEST` **and** the receipt card says `Verified`.

**It does not count if:**

- the card says `Submitted` but not `Verified`, or the state is `ManualVerificationRequired`;
- the external reference starts with `FAKE-RKS-` (the Fake client ran; there is no BMF evidence; check `ClientKind`);
- you only see a green "test connection". That is a diagnostic, not proof.

---

## 5. If it does not work

| You see | Do |
|---------|----|
| API will not start | Check `EndpointUrl` and `ParticipantCredentialsConfigurationKey` (section 2) |
| `RKS_MODE_RESOLVE_FAILED` | Set `FinanzOnline__Mode=Test` |
| `TEST_REAL_SUBMISSION_DISABLED` | Set `EnableRealTestSubmission=true`; confirm the host is Staging, not Production |
| Credential or session errors | Check tid/benid/pin and that the user is enabled for the webservice |
| `TRANSIENT_NETWORK_FAILURE` | Check outbound HTTPS to `finanzonline.bmf.gv.at` from the host |
| Row `RetryableFailure`, `PermanentFailure` or `DeadLetter` | Fix the cause, then `POST /api/admin/finanzonline-outbox/{id}/retry` (permission `finanzonline.submit`) |

Full table and rollback: [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §6 and §7. To stop BMF traffic quickly, set `FinanzOnlineOutbox__Enabled=false` or `EnableRealTestSubmission=false`. Do **not** set `ClientKind=Fake` or `RksvSubmission:Enabled=false` on Staging; startup fails closed by design.

---

## 6. Hand off

When both receipts are `Verified`, collect the evidence list in the checklist (§7) and fill the **Ops** and **Compliance** sign-off block in §8. Only the sign-off ticks "BMF TEST E2E complete" in [`RKSV_PRODUCTION_CUTOVER_CHECKLIST.md`](RKSV_PRODUCTION_CUTOVER_CHECKLIST.md) §7.
