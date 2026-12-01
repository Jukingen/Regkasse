# BMF TEST credentials: how to request them

> **Legal notice:** Operational guidance only. It is not legal advice and does not state that the system is RKSV, BMF, or FinanzOnline compliant. Binding rules come from the BMF and from Compliance.

**Purpose:** The BMF TEST end-to-end run ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md), quick path in [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md)) cannot start until FinanzOnline webservice credentials exist. This page says who to ask, what to ask for, how to record the contacts, and how long to plan for. It covers checklist item **P1**. P2 (registering the test register and its signing unit in FinanzOnline) is a separate step.

**Form:** [`BMF_TEST_CREDENTIALS_FORM.md`](BMF_TEST_CREDENTIALS_FORM.md) is a blank template to copy **outside** the repository and fill in there.

**Status today:** `FinanzOnline:Session:DefaultCredential` holds only `__FILL_*__` placeholders, and all three contact rows in the runbook are empty. No BMF call can be made.

**Last updated:** 2026-11-30

---

## 1. Who to contact

| Role | Why | How to find them |
|------|-----|------------------|
| **FinanzOnline account administrator of the company** (the person with administrator rights on the company's FinanzOnline account) | Creates the webservice user for the Registrierkassen webservice and sees its Teilnehmer-ID (tid), user id (benid) and PIN | Ask Finance or the company's tax advisor who administers the FinanzOnline account |
| **BMF** | Only for technical questions the administrator cannot answer (for example whether TEST needs its own user) | Use the contact channels in the BMF documents linked in [`FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md`](FINANZONLINE_SOAP_IMPLEMENTATION_PLAN.md) §2 (Webservice PDF, Handbuch Registrierkassen). No hotline details are recorded in this repository. |
| **Compliance owner** (internal) | Decides the TEST scope, answers who the software manufacturer is (§2), signs off | Named in the runbook table, §4 below |
| **Backend support** and **Ops** (internal) | Apply the configuration and run the checklist | Named in the runbook table, §4 below |

The repository does not name any of these people. Someone has to look them up.

---

## 2. What to request

| Item | What it is | Who provides it | Config key (`appsettings.Staging.json` or secret store) |
|------|-----------|-----------------|------------------------------------------------------|
| **tid** | Teilnehmer-ID (Telematik-ID) of the company | FinanzOnline account administrator | `FinanzOnline:Session:DefaultCredential:TelematikId` |
| **benid** | User id of the **webservice** user | FinanzOnline account administrator | `...:Username` |
| **pin** | PIN of that webservice user | FinanzOnline account administrator | `...:Password` |
| **HerstellerId** | UID (VAT number) of the **software manufacturer** | **Us**, not BMF (see below) | `...:HerstellerId` |

**HerstellerId is not issued with the webservice user.** The code describes it as the "manufacturer / participant UID per session schema" (`FinanzOnlineContracts.cs`), and the SOAP session login fails with `SOAP_PARTICIPANT_IDS_NOT_CONFIGURED` without it. The earlier runbook text ("plus the participant/manufacturer id" from the account administrator) is therefore misleading. Compliance must decide which legal entity is the manufacturer of this software and supply its UID. Confirm the exact field definition in the BMF Webservice PDF before relying on this; the repository does not quote it.

**Questions to put to the administrator or BMF** (the repository does not settle them):

1. Does BMF issue a separate user for TEST, or is the same webservice user used with the TEST flag (`art_uebermittlung=T`)? The implementation plan assumes the same endpoint and the flag.
2. Is the webservice user enabled for the Registrierkassen webservice (`rkdb`) as well as the session service?
3. What must be registered first in FinanzOnline for the test register and its signing unit, and with which key? (Checklist P2.)

**Not part of this request:** any password for the FinanzOnline web portal, the register's AES key (part of the register registration, checklist P2), or PROD credentials. PROD is a separate gate and must not be requested or stored on a test host.

---

## 3. Request template

Send to the FinanzOnline account administrator. Use a German version if that is what the administrator prefers. No personal data belongs in this file.

```text
Subject: Webservice user for the Registrierkassen webservice (TEST)

Hello,

For the registration check of our cash register software we need a FinanzOnline
webservice user for the Registrierkassen webservice, to be used first for TEST.

Please create it and send us, through the agreed secure channel (not by email):
  - Teilnehmer-ID (tid)
  - User id of the webservice user (benid)
  - PIN

Please also confirm:
  1. whether the same user is used for TEST (art_uebermittlung=T) or a separate TEST user is needed,
  2. that the user is enabled for the Registrierkassen webservice.

We will keep the PIN in our secret store only.

Thank you,
[Name, role, company]
```

---

## 4. Fill the runbook contact table without publishing personal data

The table is in [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) §1. **This repository is public.** Do not commit personal names, phone numbers, private email addresses, or filled sign-off blocks that contain a user id.

1. Identify one person per row in your internal directory.
2. In the runbook, write the **role** and the **channel type**, for example a shared mailbox alias or an on-call rotation name. Do not write the person's name.
3. Keep the person-level details (names, phones, escalation order) in an internal location, and add one line to the runbook pointing to it.
4. Open a normal pull request for the runbook change.

| Need | Contact (fill in) | Channel (fill in) |
|------|-------------------|-------------------|
| FinanzOnline account administrator | Role title, for example "Finance, FinanzOnline administrator" | Shared mailbox alias or internal ticket queue |
| Compliance owner | Role title | Shared mailbox alias |
| Backend support on call | Rotation name | Chat channel or on-call alias |

---

## 5. Timeline

This is a planning estimate, **not a commitment from BMF or the administrator**. Plan for **1–2 weeks** from the first request to a first TEST run.

| When | Step | Owner |
|------|------|-------|
| Days 0–2 | Identify the administrator and the manufacturer entity; send the request (§3); fill the runbook table (§4) | Compliance, Ops |
| Days 2–7 | Receive tid, benid, pin; get answers to the three questions in §2 | Administrator |
| Days 5–10 | Register the test register and its signing unit in FinanzOnline (checklist P2); create the tenant, register and TSE locally | Ops, Backend support |
| Days 7–14 | Enter credentials locally, enable the FinanzOnline workers, run Part A and Part B, sign off ([`BMF_TEST_E2E_CHECKLIST.md`](BMF_TEST_E2E_CHECKLIST.md) §8) | Ops, Compliance |

The longest unknowns are the administrator's response time and the answers to the TEST questions. Ask both early.

---

## 6. When the credentials arrive

- Hand them over through a password manager or another secret channel. Never in email, chat, tickets, screenshots, or this repository. Rotate the PIN if it was exposed.
- Local rehearsal: put them into `backend/appsettings.Staging.json` (gitignored). The run script refuses to start with placeholders while the workers are enabled. Steps: [`LOCAL_STAGING_SIMULATION.md`](LOCAL_STAGING_SIMULATION.md) §4.
- Shared Staging host: use the secret store and the configuration table in [`BMF_TEST_RUNBOOK.md`](BMF_TEST_RUNBOOK.md) §2.
- Use the TEST context only. Do not put PROD credentials on either.

---

## 7. Tracking

- [ ] FinanzOnline account administrator identified
- [ ] Manufacturer entity and its UID decided by Compliance
- [ ] Request sent (§3)
- [ ] Answers to the three questions in §2 received
- [ ] tid, benid, pin received and stored in the secret store
- [ ] Runbook contact table filled with roles only (§4)
- [ ] Test register and signing unit registered in FinanzOnline (P2)
