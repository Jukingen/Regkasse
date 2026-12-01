# BMF TEST credentials form (template)

> **Legal notice:** Operational guidance only. It is not legal advice and does not state that the system is RKSV, BMF, or FinanzOnline compliant. Binding rules come from the BMF and from Compliance.

> ## Do not fill in this file in the repository
> This repository is **public**. This file is a **blank template**.
> 1. **Copy it** to an internal, access-controlled place (your internal wiki, a private ticket, or a password-manager note).
> 2. Fill in **the copy**.
> 3. Never commit a filled copy, and never write a PIN anywhere except the secret store.
>
> A filled form contains a company identifier, a webservice user id, and personal contact data. The PIN is a credential: this form records only **where it is stored**.

**Purpose:** Collect, in one place, everything the BMF TEST end-to-end run needs from outside the team. Background and the request email: [`BMF_TEST_CREDENTIALS_REQUEST.md`](BMF_TEST_CREDENTIALS_REQUEST.md). Quick run guide: [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md). Checklist item **P1**: [`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md).

**Last updated:** 2026-12-01

---

## 1. Request tracking

| Field | Value (fill in the copy) |
|-------|--------------------------|
| Date the request was sent | |
| Sent to (role, not name) | FinanzOnline account administrator of the company |
| Channel (ticket id or mailbox alias) | |
| Reply expected by | |
| Date the credentials arrived | |

---

## 2. Credentials and identifiers

The first three come from the **FinanzOnline account administrator**. `HerstellerId` comes from **us**.

| # | Field | What it is | Value (fill in the copy) | Config key | Handling |
|---|-------|-----------|--------------------------|------------|----------|
| 1 | **tid** | Teilnehmer-ID (Telematik-ID) of the company | | `FinanzOnline:Session:DefaultCredential:TelematikId` | Internal copy only. Not in git. |
| 2 | **benid** | User id of the **webservice** user (not a portal login) | | `...:Username` | Internal copy only. Not in git. |
| 3 | **pin** | PIN of that webservice user | **Do not write the PIN here.** Record only where it is stored: `<secret store, entry name>` | `...:Password` | Secret store only. Never in email, chat, tickets, screenshots or this repository. Rotate it if it was exposed. |
| 4 | **HerstellerId** | UID (VAT number) of the **software manufacturer** | | `...:HerstellerId` | Supplied by **Compliance**, not by BMF. Confirm the exact field definition in the BMF Webservice PDF ([`FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md`](FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md) §2). |

Which legal entity is "the manufacturer" is a Compliance decision. Write the decision and its date in the copy:

| Manufacturer entity (name) | Decided by (role) | Date |
|----------------------------|-------------------|------|
| | Compliance owner | |

---

## 3. Answers to the open questions

Put these to the administrator or BMF (see the request doc §2). They are not settled in this repository.

| Question | Answer (fill in the copy) | Source and date |
|----------|---------------------------|-----------------|
| Is a **separate TEST user** needed, or is the same webservice user used with the TEST flag (`art_uebermittlung=T`)? | | |
| Is the user enabled for the **Registrierkassen webservice** (`rkdb`) as well as the session service? | | |
| What must be registered first in FinanzOnline for the test register and its signing unit, and with which key? (Checklist **P2**) | | |

---

## 4. Contacts (internal copy only)

| Role | Name | Email | Notes |
|------|------|-------|-------|
| FinanzOnline account administrator | | | |
| Compliance owner | | | |
| Backend support on call | | | |
| Ops (runs the checklist) | | | |

In the **repository** runbook ([`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) §1) write only the **role and channel type**, for example a shared mailbox alias. Names and personal emails stay in the internal copy. See the request doc §4.

---

## 5. Before you enter anything into the system

- [ ] tid, benid and `HerstellerId` are filled in the copy; the PIN is in the secret store and its entry name is noted.
- [ ] You are using the **TEST** webservice context only. No PROD credentials on any host used for this run.
- [ ] Section 3 is answered, or you know which answer is still open.
- [ ] The test register and its signing unit are registered in FinanzOnline (P2), or that step is scheduled.
- [ ] You know where the values go: local rehearsal uses the gitignored `backend/appsettings.Staging.json` ([`LOCAL_STAGING_SIMULATION.md`](LOCAL_STAGING_SIMULATION.md) §4); a shared Staging host uses the secret store and the table in [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) §2.

---

## 6. After you enter them

1. Replace every `__FILL_*__` placeholder under `FinanzOnline:Session:DefaultCredential`.
2. Enable the FinanzOnline workers (`FinanzOnlineOutbox:Enabled` and `FinanzOnlineRetryJob:Enabled`) **only now**, after the credentials are real. With the placeholders still in place the local run script refuses to start with the workers enabled.
3. Local rehearsal: run `.\scripts\run-staging-local.ps1 -CheckOnly`. It reports any placeholder that is left and makes no BMF call and no database connection.
4. Start the API and confirm the `FinanzOnline startup snapshot:` line shows `Mode=Test`, `RegistrierkassenEnableRealTestSubmission=True` and `TransmissionQueryEnableRealTestQuery=True` ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) P5).
5. Run Part A (Startbeleg) and Part B (Jahresbeleg) from the checklist. Only a result of `ProtocolSuccess` with `Mode=TEST` **and** a receipt card showing `Verified` counts.

---

## 7. Sign-off (internal copy only)

| Role | Name | Date | Approval |
|------|------|------|----------|
| Ops | | | ☐ Credentials received, stored in the secret store, and entered as described above |
| Compliance | | | ☐ Manufacturer entity and UID confirmed; TEST scope accepted |

Do not commit this block filled in. The run record in the checklist ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §8) should be kept internally for the same reason.
